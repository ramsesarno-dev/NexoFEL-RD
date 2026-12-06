using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed class ReglaGastosMenoresE43 : ReglaComprobanteEspecialBase
{
    public override TipoComprobante Tipo => TipoComprobante.GastosMenores;
    public override string Declaracion => "El operador declara desembolso realizado por personal en actividad laboral; sin adelantar ni transparentar ITBIS.";
    public override IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente)
    {
        if (string.IsNullOrWhiteSpace(m.ResponsableGasto))
            yield return new(nameof(m.ResponsableGasto), "Identifica al integrante del personal que realizó el gasto.");
        if (!m.ConfirmarGastoLaboral)
            yield return new(nameof(m.ConfirmarGastoLaboral), "Confirma que el gasto fue realizado por personal en ocasión del trabajo.");
        if (m.ClienteId.HasValue || !string.IsNullOrWhiteSpace(m.IdentificacionFiscal) ||
            !string.IsNullOrWhiteSpace(m.IdentificadorExtranjero) || !string.IsNullOrWhiteSpace(m.NombreContraparte))
            yield return new(nameof(m.ClienteId), "E43 no se emite a un cliente, proveedor o beneficiario extranjero.");
        if (m.TipoPago != TipoPagoDgii.Contado)
            yield return new(nameof(m.TipoPago), "Un gasto menor documenta un desembolso ya realizado (contado).");
    }
    public override byte Indicador(Producto p) => 4;
}
