using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed class ReglaRegimenesEspecialesE44 : ReglaComprobanteEspecialBase
{
    public override TipoComprobante Tipo => TipoComprobante.RegimenesEspeciales;
    public override string Declaracion => "El operador declara comprador acogido a régimen especial y soporte de exención aplicable a las líneas; no se verifica autorización ante DGII.";
    public override IEnumerable<ErrorComprobante> Validar(ComprobanteEspecialCrearViewModel m, Cliente? cliente)
    {
        if (cliente is null || !cliente.Activo || string.IsNullOrWhiteSpace(cliente.Nombre) ||
            !ReglasComprobantesEspeciales.IdentificacionValida(cliente.IdentificacionFiscal))
            yield return new(nameof(m.ClienteId), "Selecciona un comprador activo, con nombre y RNC/cédula válido.");
        if (!m.ConfirmarRegimenEspecial)
            yield return new(nameof(m.ConfirmarRegimenEspecial), "Confirma la condición especial y la cobertura de la exención.");
        if (string.IsNullOrWhiteSpace(m.FundamentoFiscal))
            yield return new(nameof(m.FundamentoFiscal), "Describe la ley, convenio o fundamento de la exención.");
        if (string.IsNullOrWhiteSpace(m.ReferenciaSoporte))
            yield return new(nameof(m.ReferenciaSoporte), "Registra la referencia del soporte o autorización de exención.");
        if (!m.FechaVencimientoSoporte.HasValue || m.FechaVencimientoSoporte.Value.Date < m.FechaEmision.Date)
            yield return new(nameof(m.FechaVencimientoSoporte), "El soporte registrado debe estar vigente a la fecha de emisión.");
        if (!string.IsNullOrWhiteSpace(m.IdentificadorExtranjero) || !string.IsNullOrWhiteSpace(m.PaisCodigo))
            yield return new(nameof(m.IdentificadorExtranjero), "Este flujo E44 utiliza la identificación del cliente local.");
    }
    public override byte Indicador(Producto p) => 4;
}
