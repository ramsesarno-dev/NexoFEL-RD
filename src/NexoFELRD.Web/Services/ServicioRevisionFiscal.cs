using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;

namespace NexoFELRD.Web.Services;

public sealed class ServicioRevisionFiscal(ApplicationDbContext db)
{
    public static bool TipoAdmitido(TipoComprobante tipo) => tipo is TipoComprobante.Compras
        or TipoComprobante.RegimenesEspeciales or TipoComprobante.Gubernamental
        or TipoComprobante.Exportaciones or TipoComprobante.PagosExterior;

    public async Task<RevisionFiscal?> ValidarAsync(int? id, bool particular, TipoComprobante tipo,
        string? identificacion, string? pais, DateTime fecha, CancellationToken ct = default)
    {
        if (id == null && !particular) return null;
        if (id == null) throw new InvalidOperationException("El tratamiento particular necesita una revisión documental aprobada por un Administrador.");
        var r = await db.RevisionesFiscales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        static string Clave(string? s) => (s ?? "").Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        var exterior = tipo is TipoComprobante.Exportaciones or TipoComprobante.PagosExterior;
        if (r is null || r.Estado != EstadoRevisionFiscal.AprobadaInternamente || r.TipoComprobante != tipo ||
            r.VigenteDesde.Date > fecha.Date || r.VigenteHasta.Date < fecha.Date ||
            (exterior ? !string.Equals(r.IdentificacionContraparte.Trim(), identificacion?.Trim(), StringComparison.Ordinal)
                      : Clave(r.IdentificacionContraparte) != Clave(identificacion)) ||
            !string.Equals(r.PaisCodigo ?? "", pais?.Trim().ToUpperInvariant() ?? "", StringComparison.Ordinal) ||
            r.SoportePdf is not { Length: > 0 } || string.IsNullOrWhiteSpace(r.MotivoDecision))
            throw new InvalidOperationException("La revisión debe estar aprobada, vigente y corresponder al tipo, identificación y país de esta contraparte.");
        if (particular && tipo is TipoComprobante.Compras or TipoComprobante.PagosExterior && r.TasaIsrAprobada is null)
            throw new InvalidOperationException("El caso particular E41/E47 requiere una tasa de ISR expresamente revisada.");
        return r;
    }

    public static void GuardarInstantanea(Factura f, RevisionFiscal? r)
    {
        if (r is null) return;
        f.RevisionFiscalId = r.Id;
        f.RevisionFiscalHistorica = $"Revisión documental interna #{r.Id}; no consulta oficial. Soporte: {r.ReferenciaSoporte}. " +
            $"Vigencia: {r.VigenteDesde:dd/MM/yyyy}-{r.VigenteHasta:dd/MM/yyyy}. SHA256: {r.Sha256Soporte}. " +
            $"ISR revisado: {(r.TasaIsrAprobada.HasValue ? r.TasaIsrAprobada.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "%" : "no aplica")}. " +
            $"Decisión: {r.MotivoDecision?[..Math.Min(250, r.MotivoDecision.Length)]}";
    }

    public async Task<List<SelectListItem>> OpcionesAsync(TipoComprobante tipo) => await db.RevisionesFiscales
        .AsNoTracking().Where(x => x.TipoComprobante == tipo && x.Estado == EstadoRevisionFiscal.AprobadaInternamente)
        .OrderByDescending(x => x.Id).Take(200)
        .Select(x => new SelectListItem("#" + x.Id + " - " + x.NombreContraparte + " - " + x.ReferenciaSoporte, x.Id.ToString())).ToListAsync();
}
