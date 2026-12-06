using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed class ReglaComprasE41 : ReglaComprobanteEspecialBase
{
    public override TipoComprobante Tipo => TipoComprobante.Compras;
    public override string Declaracion => "El operador declara proveedor no registrado, emisor persona jurídica privada, compra ordinaria pagada en la fecha de emisión y sin régimen o convenio especial.";
    public override IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente)
    {
        if (string.IsNullOrWhiteSpace(m.NombreContraparte))
            yield return new(nameof(m.NombreContraparte), "Indica el nombre del proveedor no registrado.");
        if (!ReglasComprobantesEspeciales.IdentificacionValida(m.IdentificacionFiscal))
            yield return new(nameof(m.IdentificacionFiscal), "El proveedor requiere RNC o cédula con estructura válida.");
        if (!m.ConfirmarProveedorNoRegistrado)
            yield return new(nameof(m.ConfirmarProveedorNoRegistrado), "Confirma la condición de proveedor no registrado; el sistema no consulta el padrón.");
        if (!m.ConfirmarEmisorJuridico)
            yield return new(nameof(m.ConfirmarEmisorJuridico), "Este flujo exige emisor persona jurídica privada y una operación ordinaria.");
        if (m.TipoPago is not TipoPagoDgii.Contado and not TipoPagoDgii.Credito)
            yield return new(nameof(m.TipoPago), "E41 admite contado o crédito.");
        if (m.ClienteId.HasValue || !string.IsNullOrWhiteSpace(m.IdentificadorExtranjero) ||
            !string.IsNullOrWhiteSpace(m.PaisCodigo))
            yield return new(nameof(m.ClienteId), "E41 no utiliza cliente comprador ni identificación extranjera.");
    }
    public override IEnumerable<ErrorComprobante> ValidarLinea(LineaComprobanteEspecialViewModel l, Producto p)
    {
        var valido = p.IndicadorBienOServicio == TipoItemDgii.Bien
            ? l.ConceptoRetencion == ConceptoRetencionEspecial.BienesOrdinarios
            : l.ConceptoRetencion is ConceptoRetencionEspecial.ServiciosProfesionales
                or ConceptoRetencionEspecial.ServiciosTecnicos or ConceptoRetencionEspecial.Alquileres;
        if (l.ConceptoRetencion == ConceptoRetencionEspecial.CasoDocumentalAprobado) valido = true;
        if (!valido) yield return new("Detalles", "E41 exige clasificar cada bien ordinario o servicio para determinar la retención.");
        if (p.IndicadorFacturacion == 0)
            yield return new("Detalles", "E41 no admite líneas no facturables en este prototipo.");
    }
    public override byte Indicador(Producto p) => p.IndicadorFacturacion;
    public override decimal TasaIsr(ConceptoRetencionEspecial? concepto, DateTime fecha) => concepto switch
    {
        ConceptoRetencionEspecial.ServiciosProfesionales or ConceptoRetencionEspecial.Alquileres =>
            fecha.Date >= ReglasComprobantesEspeciales.CambioRetenciones ? 15m : 10m,
        // Art. 70: 20% de renta presunta multiplicado por la tasa del art. 309.
        ConceptoRetencionEspecial.ServiciosTecnicos =>
            0.20m * (fecha.Date >= ReglasComprobantesEspeciales.CambioRetenciones ? 15m : 10m),
        _ => 0m
    };
}
