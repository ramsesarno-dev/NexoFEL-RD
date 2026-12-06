using NexoFELRD.Web.Models;

namespace NexoFELRD.Web.Services;

public static class MonedaDocumento
{
    public static string? Validar(string? moneda, decimal tasa, bool confirmacion)
    {
        if (moneda is not ("DOP" or "USD" or "EUR")) return "Selecciona DOP, USD o EUR.";
        if (tasa <= 0 || tasa > 1000000m || decimal.Round(tasa, 6) != tasa)
            return "La tasa debe ser positiva, no superar 1,000,000 DOP y tener hasta 6 decimales.";
        if (moneda == "DOP" && tasa != 1m) return "Para DOP la tasa debe ser exactamente 1.";
        if (moneda != "DOP" && !confirmacion)
            return "Confirma que los importes están en la moneda seleccionada y que la tasa es manual, no verificada oficialmente.";
        return null;
    }

    private static decimal Cambio(decimal monto, decimal tasa, int decimales = 2)
    {
        var valor = decimal.Round(monto * tasa, decimales, MidpointRounding.AwayFromZero);
        var limite = decimales == 4 ? 9999999999999999.9999m : 9999999999999999.99m;
        if (Math.Abs(valor) > limite) throw new InvalidOperationException("La conversión excede la precisión monetaria admitida.");
        return valor;
    }

    // Se invoca una sola vez, antes de guardar, sobre importes de origen calculados en el servidor.
    public static void Aplicar(Factura f, string moneda, decimal tasa)
    {
        if (Validar(moneda, tasa, true) is { } error) throw new InvalidOperationException(error);
        f.Moneda = moneda; f.TasaCambioDop = tasa;
        f.SubtotalMoneda = f.Subtotal; f.ItbisMoneda = f.Itbis;
        f.TotalMoneda = f.Total; f.NoFacturableMoneda = f.MontoNoFacturable;
        if (moneda == "DOP") return;
        foreach (var d in f.Detalles)
        {
            d.PrecioUnitarioMoneda = d.PrecioUnitario; d.SubtotalMoneda = d.Subtotal; d.ItbisMoneda = d.Itbis;
            d.PrecioUnitario = Cambio(d.PrecioUnitario, tasa, 4);
            d.Subtotal = Cambio(d.Subtotal, tasa); d.Itbis = Cambio(d.Itbis, tasa);
            d.Descuento = Cambio(d.Descuento, tasa); d.Recargo = Cambio(d.Recargo, tasa);
            d.MontoIsrRetenido = Cambio(d.MontoIsrRetenido, tasa);
            d.MontoItbisRetenido = Cambio(d.MontoItbisRetenido, tasa);
        }
        f.MontoGravado18 = f.Detalles.Where(d => d.IndicadorFacturacion == 1).Sum(d => d.Subtotal);
        f.MontoGravado16 = f.Detalles.Where(d => d.IndicadorFacturacion == 2).Sum(d => d.Subtotal);
        f.MontoGravado0 = f.Detalles.Where(d => d.IndicadorFacturacion == 3).Sum(d => d.Subtotal);
        f.MontoExento = f.Detalles.Where(d => d.IndicadorFacturacion == 4).Sum(d => d.Subtotal);
        f.MontoNoFacturable = f.Detalles.Where(d => d.IndicadorFacturacion == 0).Sum(d => d.Subtotal);
        f.Subtotal = f.MontoGravado18 + f.MontoGravado16 + f.MontoGravado0 + f.MontoExento;
        f.Itbis = f.Detalles.Sum(d => d.Itbis); f.Total = f.Subtotal + f.Itbis;
        if (f.Total <= 0) throw new InvalidOperationException("La conversión debe conservar un total positivo en DOP.");
        Cambio(f.Total, 1); Cambio(f.MontoNoFacturable, 1);
        if (f.DatosEspeciales is { } e)
        {
            e.TotalIsrRetenido = f.Detalles.Sum(d => d.MontoIsrRetenido);
            e.TotalItbisRetenido = f.Detalles.Sum(d => d.MontoItbisRetenido);
            e.MontoNetoPagar = f.Total - e.TotalIsrRetenido - e.TotalItbisRetenido;
        }
    }

    public static void HeredarNota(Factura nota, Factura original, IEnumerable<Factura> anteriores)
    {
        nota.Moneda = original.Moneda; nota.TasaCambioDop = original.TasaCambioDop;
        nota.RevisionFiscalId = original.RevisionFiscalId;
        nota.RevisionFiscalHistorica = original.RevisionFiscalHistorica;
        if (original.Moneda == "DOP") return;
        var previas = anteriores.Where(n => n.TipoComprobante == TipoComprobante.NotaCredito && n.Estado != EstadoFactura.Anulada).ToList();
        decimal Origen(decimal monto, decimal baseDop, decimal? baseOrigen, Func<Factura, decimal> campo)
        {
            if (nota.TipoComprobante != TipoComprobante.NotaCredito || baseDop <= 0)
                return decimal.Round(monto / original.TasaCambioDop, 2, MidpointRounding.AwayFromZero);
            var previo = previas.Sum(campo);
            var totalOrigen = baseOrigen ?? baseDop / original.TasaCambioDop;
            return decimal.Round(totalOrigen * Math.Min(baseDop, previo + monto) / baseDop, 2, MidpointRounding.AwayFromZero)
                 - decimal.Round(totalOrigen * Math.Min(baseDop, previo) / baseDop, 2, MidpointRounding.AwayFromZero);
        }
        nota.SubtotalMoneda = Origen(nota.Subtotal, original.Subtotal, original.SubtotalMoneda, n => n.Subtotal);
        nota.ItbisMoneda = Origen(nota.Itbis, original.Itbis, original.ItbisMoneda, n => n.Itbis);
        nota.TotalMoneda = nota.SubtotalMoneda + nota.ItbisMoneda;
        nota.NoFacturableMoneda = Origen(nota.MontoNoFacturable, original.MontoNoFacturable, original.NoFacturableMoneda, n => n.MontoNoFacturable);
        foreach (var d in nota.Detalles)
        {
            var lineaOriginal = original.Detalles.FirstOrDefault(x => x.Id == d.FacturaDetalleAfectadoId);
            d.PrecioUnitarioMoneda = lineaOriginal?.PrecioUnitarioMoneda ?? decimal.Round(d.PrecioUnitario / original.TasaCambioDop, 4, MidpointRounding.AwayFromZero);
            d.SubtotalMoneda = decimal.Round(d.Subtotal / original.TasaCambioDop, 2, MidpointRounding.AwayFromZero);
            d.ItbisMoneda = decimal.Round(d.Itbis / original.TasaCambioDop, 2, MidpointRounding.AwayFromZero);
        }
        if (nota.Detalles.LastOrDefault(d => d.IndicadorFacturacion != 0) is { } ultima)
        {
            ultima.SubtotalMoneda += nota.SubtotalMoneda - nota.Detalles.Where(d => d.IndicadorFacturacion != 0).Sum(d => d.SubtotalMoneda);
            ultima.ItbisMoneda += nota.ItbisMoneda - nota.Detalles.Sum(d => d.ItbisMoneda);
        }
        if (nota.Detalles.LastOrDefault(d => d.IndicadorFacturacion == 0) is { } noFacturable)
            noFacturable.SubtotalMoneda += nota.NoFacturableMoneda - nota.Detalles.Where(d => d.IndicadorFacturacion == 0).Sum(d => d.SubtotalMoneda);
    }
}
