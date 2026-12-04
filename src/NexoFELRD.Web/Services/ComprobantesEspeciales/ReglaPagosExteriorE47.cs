using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed class ReglaPagosExteriorE47 : ReglaComprobanteEspecialBase
{
    public override TipoComprobante Tipo => TipoComprobante.PagosExterior;
    public override string Declaracion => "El operador declara beneficiario no residente, renta gravada de fuente dominicana, sin convenio ni excepción y dentro del concepto de retención seleccionado.";
    public override IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente)
    {
        foreach (var error in ValidarExtranjero(m)) yield return error;
        if (!m.ConfirmarNoResidente)
            yield return new(nameof(m.ConfirmarNoResidente), "Confirma que el beneficiario no es residente fiscal dominicano.");
        if (!m.ConfirmarRentaFuenteDominicana)
            yield return new(nameof(m.ConfirmarRentaFuenteDominicana), "E47 requiere una renta gravada de fuente dominicana sujeta a retención.");
        if (!m.ConfirmarSinConvenio && !m.TratamientoParticular)
            yield return new(nameof(m.ConfirmarSinConvenio), "Este prototipo no resuelve convenios, intereses ni exenciones especiales; confirma que no aplican.");
        if (m.TipoPago is not TipoPagoDgii.Contado and not TipoPagoDgii.Credito)
            yield return new(nameof(m.TipoPago), "E47 admite contado o crédito, separando la emisión y sus pagos.");
    }
    public override IEnumerable<ErrorComprobante> ValidarLinea(LineaComprobanteEspecialViewModel l, Producto p)
    {
        if (p.IndicadorBienOServicio != TipoItemDgii.Servicio)
            yield return new("Detalles", "E47 no es una importación de mercancías: utiliza un concepto de servicio o derecho gravado.");
        if (l.ConceptoRetencion is not ConceptoRetencionEspecial.ServiciosGeneralesExterior
            and not ConceptoRetencionEspecial.ServiciosDigitalesExterior &&
            l.ConceptoRetencion != ConceptoRetencionEspecial.CasoDocumentalAprobado)
            yield return new("Detalles", "Selecciona un concepto E47 admitido; no se aceptan tasas enviadas por el navegador.");
    }
    public override byte Indicador(Producto p) => 4;
    public override decimal TasaIsr(ConceptoRetencionEspecial? concepto, DateTime fecha) =>
        concepto == ConceptoRetencionEspecial.ServiciosDigitalesExterior &&
        fecha.Date >= ReglasComprobantesEspeciales.CambioRetenciones ? 15m : 27m;
}
