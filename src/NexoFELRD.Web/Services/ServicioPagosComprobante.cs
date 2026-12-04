using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

namespace NexoFELRD.Web.Services;

public sealed class ServicioPagosComprobante(ApplicationDbContext db, ProteccionEmision proteccion)
{
    public const string Flujo = "PagoComprobante";
    public static bool Admite(Factura f) => f.TipoComprobante is TipoComprobante.Compras
        or TipoComprobante.GastosMenores or TipoComprobante.PagosExterior;

    public async Task<CuentaComprobanteViewModel?> CuentaAsync(int id, CancellationToken ct = default)
    {
        var f = await db.Facturas.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (f == null || !Admite(f)) return null;
        var notas = await db.Facturas.AsNoTracking().Where(x => x.FacturaAfectadaId == id && x.Estado != EstadoFactura.Anulada).ToListAsync(ct);
        decimal Signo(Factura n) => n.TipoComprobante == TipoComprobante.NotaCredito ? -1m : n.TipoComprobante == TipoComprobante.NotaDebito ? 1m : 0m;
        var valido = f.Estado != EstadoFactura.Anulada || notas.Any(n => n.TipoComprobante == TipoComprobante.NotaCredito);
        return new()
        {
            Factura = f,
            Pagos = await db.PagosComprobantes.AsNoTracking().Where(x => x.FacturaId == id).OrderBy(x => x.FechaPago).ThenBy(x => x.Id).ToListAsync(ct),
            BrutoAjustado = valido ? Math.Max(0, f.Total + notas.Sum(n => Signo(n) * n.Total)) : 0,
            ItbisPrevisto = valido ? Math.Max(0, (f.DatosEspeciales?.TotalItbisRetenido ?? 0) + notas.Sum(n => Signo(n) * (n.DatosEspeciales?.TotalItbisRetenido ?? 0))) : 0,
            IsrPrevisto = valido ? Math.Max(0, (f.DatosEspeciales?.TotalIsrRetenido ?? 0) + notas.Sum(n => Signo(n) * (n.DatosEspeciales?.TotalIsrRetenido ?? 0))) : 0
        };
    }

    public static decimal Cuota(decimal objetivo, decimal brutoTotal, decimal acumulado, decimal retenido)
    {
        if (brutoTotal <= 0) return 0;
        return Math.Max(0, decimal.Round(objetivo * Math.Min(brutoTotal, acumulado) / brutoTotal, 2, MidpointRounding.AwayFromZero) - retenido);
    }

    public static void PrepararContado(Factura f, ApplicationDbContext db, string usuario)
    {
        if (!Admite(f)) return;
        f.GestionPagos = true;
        // E43 acredita lo pagado por el personal, no inventa el reembolso de la empresa.
        if (f.TipoPago != TipoPagoDgii.Contado || f.TipoComprobante == TipoComprobante.GastosMenores) return;
        db.PagosComprobantes.Add(new()
        {
            Factura = f, ClaveOperacion = Guid.NewGuid(), Huella = new string('0', 64), FechaPago = f.FechaEmision,
            BrutoDop = f.Total, ItbisRetenidoDop = f.DatosEspeciales?.TotalItbisRetenido ?? 0,
            IsrRetenidoDop = f.DatosEspeciales?.TotalIsrRetenido ?? 0,
            NetoDop = f.DatosEspeciales?.MontoNetoPagar ?? f.Total,
            Referencia = "Contado registrado al emitir", UsuarioId = usuario
        });
    }

    public async Task<(long? Id, string? Error)> RegistrarAsync(PagoCrearViewModel m, string usuario, CancellationToken ct)
    {
        if (!proteccion.ValidarToken(m.TokenOperacion, usuario, Flujo, m.FacturaId, out var clave)) return (null, "El formulario de pago no es válido para esta sesión y comprobante.");
        var huella = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{m.FacturaId}|{m.FechaPago:yyyy-MM-dd}|{m.BrutoDop.ToString("G29", CultureInfo.InvariantCulture)}|{m.Referencia.Trim()}")));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var f = await db.Facturas.FromSqlInterpolated($"SELECT * FROM [Facturas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {m.FacturaId}").SingleOrDefaultAsync(ct);
        if (f is null || !Admite(f)) return (null, "El comprobante no admite pagos de este módulo.");
        var repetido = await db.PagosComprobantes.SingleOrDefaultAsync(x => x.ClaveOperacion == clave, ct);
        if (repetido != null)
            return repetido.FacturaId == f.Id && repetido.UsuarioId == usuario && repetido.Huella == huella
                ? (repetido.Id, null) : (null, "La misma operación se reenvió con datos diferentes.");
        var cuenta = (await CuentaAsync(f.Id, ct))!;
        if (m.BrutoDop <= 0 || decimal.Round(m.BrutoDop, 2) != m.BrutoDop || m.BrutoDop > cuenta.Saldo)
            return (null, "El importe bruto debe tener hasta 2 decimales, ser positivo y no superar el saldo pendiente.");
        if (m.FechaPago.Date < f.FechaEmision.Date || m.FechaPago.Date > ReglasComprobantesEspeciales.Hoy ||
            cuenta.Pagos.Any(p => p.AnuladoUtc == null && p.FechaPago.Date > m.FechaPago.Date))
            return (null, "La fecha no puede ser anterior a la emisión ni al último pago activo, ni futura.");
        if (string.IsNullOrWhiteSpace(m.Referencia) || m.Referencia.Trim().Length is < 3 or > 120)
            return (null, "Identifica el pago mediante una referencia de 3 a 120 caracteres.");
        if (f.FechaEmision.Date < ReglasComprobantesEspeciales.CambioRetenciones && m.FechaPago.Date >= ReglasComprobantesEspeciales.CambioRetenciones &&
            await db.FacturaDetalles.AnyAsync(d => d.FacturaId == f.Id &&
                ((f.TipoComprobante == TipoComprobante.Compras && (d.ConceptoRetencion == ConceptoRetencionEspecial.ServiciosProfesionales ||
                    d.ConceptoRetencion == ConceptoRetencionEspecial.ServiciosTecnicos || d.ConceptoRetencion == ConceptoRetencionEspecial.Alquileres)) ||
                 (f.TipoComprobante == TipoComprobante.PagosExterior && d.ConceptoRetencion == ConceptoRetencionEspecial.ServiciosDigitalesExterior)), ct))
            return (null, "El pago cruza el cambio de reglas del 01/07/2026. Se requiere una conciliación fiscal documentada; no se practicará automáticamente una tasa histórica potencialmente inaplicable.");
        if (cuenta.RetencionesAConciliar)
            return (null, "Las notas redujeron retenciones ya practicadas: concilia el caso antes de registrar otro pago. No se reescribe el historial.");
        var ri = Cuota(cuenta.ItbisPrevisto, cuenta.BrutoAjustado, cuenta.BrutoAplicado + m.BrutoDop, cuenta.ItbisPracticado);
        var rs = Cuota(cuenta.IsrPrevisto, cuenta.BrutoAjustado, cuenta.BrutoAplicado + m.BrutoDop, cuenta.IsrPracticado);
        if (ri + rs > m.BrutoDop) return (null, "El pago no cubre las retenciones pendientes; aumenta el importe o revisa la conciliación.");
        var p = new PagoComprobante
        {
            FacturaId = f.Id, ClaveOperacion = clave, Huella = huella, FechaPago = m.FechaPago.Date,
            BrutoDop = m.BrutoDop, ItbisRetenidoDop = ri, IsrRetenidoDop = rs,
            NetoDop = m.BrutoDop - ri - rs, Referencia = m.Referencia.Trim(), UsuarioId = usuario
        };
        f.GestionPagos = true; db.PagosComprobantes.Add(p);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (p.Id, null);
    }

    public async Task<string?> AnularAsync(long id, string usuario, string motivo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length is < 10 or > 250) return "Explica la corrección con un motivo de 10 a 250 caracteres.";
        var dato = await db.PagosComprobantes.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (dato == null) return "No existe el pago.";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await db.Facturas.FromSqlInterpolated($"SELECT * FROM [Facturas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {dato.FacturaId}").SingleAsync(ct);
        var p = await db.PagosComprobantes.SingleAsync(x => x.Id == id, ct);
        if (p.AnuladoUtc != null) return null;
        p.AnuladoUtc = DateTime.UtcNow; p.UsuarioAnulacion = usuario; p.MotivoAnulacion = motivo.Trim();
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return null;
    }
}
