using NexoFELRD.Web.Models;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public static class AjustesComprobanteEspecial
{
    public static decimal RepartirRetencion(decimal original, decimal acreditado,
        decimal cantidad, decimal cantidadOriginal, decimal cantidadDisponible)
    {
        var disponible = Math.Max(0m, original - acreditado);
        return cantidad >= cantidadDisponible ? disponible :
            Math.Min(disponible, ReglasComprobantesEspeciales.Dinero(original * cantidad / cantidadOriginal));
    }

    public static DatosComprobanteEspecial? Copiar(
        DatosComprobanteEspecial? original, decimal bruto, IEnumerable<FacturaDetalle> lineas)
    {
        if (original is null) return null;
        var detalles = lineas.ToArray();
        var itbis = detalles.Sum(x => x.MontoItbisRetenido);
        var isr = detalles.Sum(x => x.MontoIsrRetenido);
        return new()
        {
            PaisCodigo = original.PaisCodigo, ResponsableGasto = original.ResponsableGasto,
            MotivoOperacion = original.MotivoOperacion, FundamentoFiscal = original.FundamentoFiscal,
            ReferenciaSoporte = original.ReferenciaSoporte, FechaVencimientoSoporte = original.FechaVencimientoSoporte,
            DeclaracionOperador = original.DeclaracionOperador, RegistradoUtc = DateTime.UtcNow,
            TotalItbisRetenido = itbis, TotalIsrRetenido = isr, MontoNetoPagar = bruto - itbis - isr
        };
    }
}
