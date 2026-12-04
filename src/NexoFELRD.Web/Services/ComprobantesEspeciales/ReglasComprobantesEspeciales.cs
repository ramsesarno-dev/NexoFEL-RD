using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed record ErrorComprobante(string Campo, string Mensaje);

public interface IReglaComprobanteEspecial
{
    TipoComprobante Tipo { get; }
    IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel modelo, Cliente? cliente);
    IEnumerable<ErrorComprobante> ValidarLinea(LineaComprobanteEspecialViewModel linea, Producto producto);
    byte Indicador(Producto producto);
    decimal TasaIsr(ConceptoRetencionEspecial? concepto, DateTime fecha);
    string Declaracion { get; }
}

public static class ReglasComprobantesEspeciales
{
    public static readonly DateTime CambioRetenciones = new(2026, 7, 1);
    public static bool EsEspecial(TipoComprobante tipo) => tipo is TipoComprobante.Compras
        or TipoComprobante.GastosMenores or TipoComprobante.RegimenesEspeciales
        or TipoComprobante.Exportaciones or TipoComprobante.PagosExterior;
    public static bool EsAutogenerado(TipoComprobante tipo) => tipo is TipoComprobante.Compras
        or TipoComprobante.GastosMenores or TipoComprobante.PagosExterior;
    public static bool PuedeRecibirCredito(TipoComprobante tipo) =>
        ReglasEmisionVenta.EsTipoHabilitado(tipo) || EsEspecial(tipo);
    public static bool PuedeRecibirDebito(TipoComprobante tipo) =>
        ReglasEmisionVenta.EsTipoHabilitado(tipo) ||
        tipo is TipoComprobante.RegimenesEspeciales or TipoComprobante.Exportaciones;
    public static int EfectoInventario(TipoComprobante tipo) => tipo switch
    {
        TipoComprobante.Compras => 1,
        TipoComprobante.GastosMenores or TipoComprobante.PagosExterior => 0,
        _ when ClasificadorComprobanteFiscal.EsDocumentoBaseVenta(tipo) => -1,
        _ => 0
    };
    public static DateTime Hoy => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo")).Date;
    public static decimal Dinero(decimal monto) => decimal.Round(monto, 2, MidpointRounding.AwayFromZero);
    public static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    public static string? Identificacion(string? valor) => Texto(valor)?.Replace("-", "").Replace(" ", "");
    public static bool IdentificacionValida(string? valor)
    {
        var s = Identificacion(valor);
        if (s is null || s.Any(c => c is < '0' or > '9') || s.All(c => c == '0')) return false;
        if (s.Length == 9)
        {
            int[] pesos = [7, 9, 8, 6, 5, 4, 3, 2];
            var n = 11 - Enumerable.Range(0, 8).Sum(i => (s[i] - '0') * pesos[i]) % 11;
            return (n == 10 ? 1 : n == 11 ? 2 : n) == s[8] - '0';
        }
        if (s.Length != 11) return false;
        var suma = Enumerable.Range(0, 10).Sum(i =>
        {
            var n = (s[i] - '0') * (i % 2 == 0 ? 1 : 2);
            return n > 9 ? n - 9 : n;
        });
        return (10 - suma % 10) % 10 == s[10] - '0';
    }
    public static IReadOnlyDictionary<string, string> Paises => CatalogoPaises.Todos;
    public static bool PaisExteriorValido(string? pais) => pais is { Length: 2 } &&
        !pais.Equals("DO", StringComparison.OrdinalIgnoreCase) && Paises.ContainsKey(pais);
}

public abstract class ReglaComprobanteEspecialBase : IReglaComprobanteEspecial
{
    public abstract TipoComprobante Tipo { get; }
    public abstract string Declaracion { get; }
    public abstract IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente);
    public virtual IEnumerable<ErrorComprobante> ValidarLinea(LineaComprobanteEspecialViewModel l, Producto p)
    {
        if (l.ConceptoRetencion.HasValue)
            yield return new("Detalles", "Este tipo no admite conceptos de retención.");
    }
    public abstract byte Indicador(Producto producto);
    public virtual decimal TasaIsr(ConceptoRetencionEspecial? concepto, DateTime fecha) => 0m;
    protected static IEnumerable<ErrorComprobante> Exigir(bool condicion, string campo, string mensaje)
    {
        if (!condicion) yield return new(campo, mensaje);
    }
    protected static IEnumerable<ErrorComprobante> ValidarExtranjero(ComprobanteEspecialCrearViewModel m)
    {
        if (string.IsNullOrWhiteSpace(m.NombreContraparte))
            yield return new(nameof(m.NombreContraparte), "Indica el nombre o razón social de la contraparte.");
        if (string.IsNullOrWhiteSpace(m.IdentificadorExtranjero))
            yield return new(nameof(m.IdentificadorExtranjero), "Indica la identificación extranjera.");
        if (!ReglasComprobantesEspeciales.PaisExteriorValido(m.PaisCodigo))
            yield return new(nameof(m.PaisCodigo), "Selecciona un país distinto de República Dominicana.");
        if (m.ClienteId.HasValue || !string.IsNullOrWhiteSpace(m.IdentificacionFiscal))
            yield return new(nameof(m.ClienteId), "Este flujo utiliza datos extranjeros, no un cliente o RNC local.");
    }
}
