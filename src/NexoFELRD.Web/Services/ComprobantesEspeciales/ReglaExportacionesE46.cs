using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed class ReglaExportacionesE46 : ReglaComprobanteEspecialBase
{
    public override TipoComprobante Tipo => TipoComprobante.Exportaciones;
    public override string Declaracion => "El operador declara exportación ordinaria de bienes al exterior. No comprende servicios ni operaciones locales de zonas francas.";
    public override IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente)
    {
        foreach (var error in ValidarExtranjero(m)) yield return error;
        if (!m.ConfirmarExportacionBienes)
            yield return new(nameof(m.ConfirmarExportacionBienes), "Confirma la venta de bienes para exportación fuera del territorio nacional.");
        if (string.IsNullOrWhiteSpace(m.Direccion))
            yield return new(nameof(m.Direccion), "Indica la dirección del comprador extranjero.");
        if (string.IsNullOrWhiteSpace(m.ReferenciaSoporte))
            yield return new(nameof(m.ReferenciaSoporte), "Registra una referencia de la operación de exportación.");
    }
    public override IEnumerable<ErrorComprobante> ValidarLinea(LineaComprobanteEspecialViewModel l, Producto p)
    {
        foreach (var error in base.ValidarLinea(l, p)) yield return error;
        if (p.IndicadorBienOServicio != TipoItemDgii.Bien)
            yield return new("Detalles", "E46 en este flujo solo admite bienes; los servicios al exterior no se emiten como exportación de bienes.");
    }
    public override byte Indicador(Producto p) => 3;
}
