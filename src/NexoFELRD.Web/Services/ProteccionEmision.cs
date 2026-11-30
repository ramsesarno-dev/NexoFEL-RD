using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services;

// Una instancia por petición: nunca guarda claves en memoria entre solicitudes.
public sealed class ProteccionEmision(IDataProtectionProvider provider)
{
    public const string Venta = "Venta";
    public const string Credito = "NotaCredito";
    public const string Debito = "NotaDebito";

    public static string FlujoEspecial(TipoComprobante tipo) => "Especial:E" + (int)tipo;

    private Guid? _clave;
    private string? _huella;

    public string CrearToken(string usuarioId, string flujo, int facturaId = 0) =>
        Protector(usuarioId, flujo, facturaId).Protect(Guid.NewGuid().ToString("N"));

    public bool ValidarToken(string? token, string usuarioId, string flujo,
        int facturaId, out Guid clave)
    {
        clave = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048) return false;
        try
        {
            return Guid.TryParseExact(Protector(usuarioId, flujo, facturaId).Unprotect(token),
                "N", out clave) && clave != Guid.Empty;
        }
        catch (CryptographicException) { return false; }
        catch (FormatException) { return false; }
    }

    public void Preparar(Guid clave, string huella)
    {
        _clave = clave;
        _huella = huella;
    }

    // Se persiste junto a factura, secuencia y movimientos en la transacción existente.
    public void Vincular(Factura factura)
    {
        if (!_clave.HasValue || _huella is null)
            throw new InvalidOperationException("La emisión no tiene una solicitud validada.");
        factura.ClaveOperacion = _clave;
        factura.HuellaSolicitud = _huella;
    }

    private IDataProtector Protector(string usuarioId, string flujo, int facturaId) =>
        provider.CreateProtector("NexoFELRD.ProteccionEmision.v1", usuarioId, flujo,
            facturaId.ToString(CultureInfo.InvariantCulture));

    // Solo se consideran los datos de entrada que utiliza la operación, no importes
    // calculados en el navegador ni etiquetas informativas cargadas desde la base.
    public static string Huella(FacturaCrearViewModel modelo)
    {
        var datos = new
        {
            modelo.ClienteId, modelo.TipoComprobante, Fecha = modelo.FechaEmision.Date,
            modelo.TipoPago, Vencimiento = modelo.FechaLimitePago?.Date,
            modelo.TipoIngreso, modelo.IndicadorMontoGravado,
            Detalles = (modelo.Detalles ?? []).OrderBy(x => x.ProductoId)
                .ThenBy(x => x.Cantidad).Select(x => new { x.ProductoId, Cantidad = Numero(x.Cantidad) }).ToArray()
        };

        // Mantiene la huella exacta de E31/E32 emitidos antes de incorporar E45.
        var original = modelo.TipoComprobante == TipoComprobante.Gubernamental
            ? Calcular(new { Datos = datos, modelo.ConfirmarDestinatarioGubernamental })
            : Calcular(datos);
        return Ampliada(original, modelo.Moneda, modelo.TasaCambioDop, modelo.ConfirmarMonedaManual,
            modelo.TratamientoParticular, modelo.RevisionFiscalId);
    }

    public static string Huella(ComprobanteEspecialCrearViewModel m) => Ampliada(Calcular(new
    {
        m.TipoComprobante, Fecha = m.FechaEmision.Date, m.ClienteId,
        Nombre = m.NombreContraparte?.Trim(), Identificacion = m.IdentificacionFiscal?.Trim(),
        Extranjero = m.IdentificadorExtranjero?.Trim(), Pais = m.PaisCodigo?.Trim().ToUpperInvariant(),
        Direccion = m.Direccion?.Trim(), Correo = m.Correo?.Trim(), m.TipoPago,
        Vencimiento = m.FechaLimitePago?.Date, m.TipoIngreso, m.IndicadorMontoGravado,
        Motivo = m.MotivoOperacion?.Trim(), Responsable = m.ResponsableGasto?.Trim(),
        Fundamento = m.FundamentoFiscal?.Trim(), Referencia = m.ReferenciaSoporte?.Trim(),
        VencimientoSoporte = m.FechaVencimientoSoporte?.Date,
        m.ConfirmarProveedorNoRegistrado, m.ConfirmarEmisorJuridico, m.ConfirmarGastoLaboral,
        m.ConfirmarRegimenEspecial, m.ConfirmarExportacionBienes, m.ConfirmarNoResidente,
        m.ConfirmarRentaFuenteDominicana, m.ConfirmarSinConvenio,
        Detalles = (m.Detalles ?? []).Select(x => new
        {
            x.ProductoId, Cantidad = Numero(x.Cantidad),
            Precio = ComprobantesEspeciales.ReglasComprobantesEspeciales.EsAutogenerado(m.TipoComprobante)
                ? Numero(x.PrecioUnitario) : null, x.ConceptoRetencion
        }).ToArray()
    }), m.Moneda, m.TasaCambioDop, m.ConfirmarMonedaManual, m.TratamientoParticular, m.RevisionFiscalId);

    private static string Ampliada(string original, string moneda, decimal tasa, bool confirmacion,
        bool particular, int? revision) => moneda == "DOP" && tasa == 1m && !particular && revision == null
        ? original : Calcular(new { original, moneda, tasa = Numero(tasa), confirmacion, particular, revision });

    public static string Huella(NotaCreditoCrearViewModel modelo) => Calcular(new
    {
        modelo.FacturaAfectadaId, Fecha = modelo.FechaEmision.Date, modelo.CodigoModificacion,
        Razon = modelo.RazonModificacion?.Trim(),
        Detalles = (modelo.Detalles ?? []).OrderBy(x => x.FacturaDetalleAfectadoId)
            .ThenBy(x => x.Cantidad).ThenBy(x => x.ReintegrarInventario).Select(x => new
            {
                x.FacturaDetalleAfectadoId, Cantidad = Numero(x.Cantidad), x.ReintegrarInventario
            }).ToArray()
    });

    public static string Huella(NotaDebitoCrearViewModel modelo) => Calcular(new
    {
        modelo.FacturaAfectadaId, Fecha = modelo.FechaEmision.Date,
        Razon = modelo.RazonModificacion?.Trim(),
        Detalles = (modelo.Detalles ?? []).OrderBy(x => x.FacturaDetalleAfectadoId)
            .ThenBy(x => x.Concepto?.Trim(), StringComparer.Ordinal).ThenBy(x => x.MontoBase)
            .Select(x => new
            {
                x.FacturaDetalleAfectadoId, Concepto = x.Concepto?.Trim(), Monto = Numero(x.MontoBase)
            }).ToArray()
    });

    private static string Numero(decimal valor) => valor.ToString("G29", CultureInfo.InvariantCulture);
    private static string Calcular<T>(T datos) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(datos)));
}
