using System.Net;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Models;
using NexoFELRD.IntegrationTests.Infraestructura;

namespace NexoFELRD.IntegrationTests;

public class ComprasE41Tests : PruebaComprobanteEspecial
{
    [Theory]
    [InlineData(false, "1", "200.00", "32.00", "0.00", "200.00")]
    [InlineData(true, "2", "200.00", "32.00", "30.00", "170.00")]
    [InlineData(true, "3", "200.00", "32.00", "6.00", "194.00")]
    public async Task RegistraCostoRetencionesYMovimientoSegunTipo(bool servicio, string concepto,
        string esperadoBase, string esperadoItbis, string esperadoIsr, string esperadoNeto)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras, servicio);
        datos["Detalles[0].ConceptoRetencion"] = concepto;
        datos["Detalles[0].TasaIsrRetencion"] = "0"; datos["Total"] = "1"; // Manipulación ignorada.
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.Compras);
        Assert.Equal(Importe(esperadoBase), f.Subtotal); Assert.Equal(Importe(esperadoItbis), f.Itbis);
        Assert.Equal(f.Itbis, f.DatosEspeciales!.TotalItbisRetenido);
        Assert.Equal(Importe(esperadoIsr), f.DatosEspeciales.TotalIsrRetenido);
        Assert.Equal(Importe(esperadoNeto), f.DatosEspeciales.MontoNetoPagar);
        Assert.Equal(servicio ? 20m : 22m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        var movimientos = await LeerDbAsync(db => db.MovimientosInventario.ToListAsync());
        Assert.Equal(servicio ? 0 : 1, movimientos.Count);
        if (!servicio) { Assert.Equal(TipoMovimiento.Entrada, movimientos.Single().Tipo); Assert.Equal(MotivoMovimientoInventario.Compra, movimientos.Single().Motivo); }
    }
    [Fact]
    public async Task PrecioConItbisIncluidoConservaBrutoYRetencionCompleta()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras); datos["IndicadorMontoGravado"] = "1";
        datos["Detalles[0].PrecioUnitario"] = "116";
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.Compras);
        Assert.Equal(232m, f.Total); Assert.Equal(200m, f.Subtotal); Assert.Equal(32m, f.DatosEspeciales!.TotalItbisRetenido);
        Assert.Equal(200m, f.DatosEspeciales.MontoNetoPagar);
    }
    [Theory]
    [InlineData("ConfirmarProveedorNoRegistrado", "false")]
    [InlineData("ConfirmarEmisorJuridico", "false")]
    [InlineData("IdentificacionFiscal", "A400000005")]
    [InlineData("Detalles[0].ConceptoRetencion", "2")]
    [InlineData("TipoPago", "2")]
    public async Task RechazoNoConsumeSecuenciaNiCreaExistencia(string campo, string valor)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras); datos[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.Compras);
    }
    [Fact]
    public async Task CreditoParcialDevuelveAlProveedorConSalidaNoConEntrada()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras);
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos); Correcta(r);
        var original = await DocumentoEspecialAsync(TipoComprobante.Compras);
        using var credito = await AcreditarAsync(original, 1, true); Correcta(credito);
        var nota = await UltimaNotaAsync();
        Assert.Equal(116m, nota.Total); Assert.Equal(16m, nota.DatosEspeciales!.TotalItbisRetenido);
        Assert.Equal(100m, nota.DatosEspeciales.MontoNetoPagar);
        Assert.Equal(21m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        var movimiento = await LeerDbAsync(db => db.MovimientosInventario.SingleAsync(x => x.FacturaId == nota.Id));
        Assert.Equal(TipoMovimiento.Salida, movimiento.Tipo); Assert.Equal(MotivoMovimientoInventario.DevolucionProveedor, movimiento.Motivo);
        Assert.Equal(0m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
    }
    [Fact]
    public async Task DevolucionSinExistenciaNoRegistraNotaNiConsumeE34()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras);
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.Compras);
        await ConDbAsync(async db => { (await db.Productos.FindAsync(ProductoId))!.Existencia = 0; await db.SaveChangesAsync(); });
        using var credito = await AcreditarAsync(f, 1, true);
        Assert.Equal(HttpStatusCode.OK, credito.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        Assert.Equal(1L, await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante == TipoComprobante.NotaCredito).Select(x => x.ProximaSecuencia).SingleAsync()));
    }
    private static decimal Importe(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}

public class GastosMenoresE43Tests : PruebaComprobanteEspecial
{
    [Fact]
    public async Task DesembolsoNoEsVentaNoSeparaItbisNiAumentaExistencias()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.GastosMenores);
        using var r = await EmitirEspecialAsync(TipoComprobante.GastosMenores, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.GastosMenores);
        Assert.Equal(200m, f.Total); Assert.Equal(0m, f.Itbis);
        Assert.Equal((byte)4, f.Detalles.Single().IndicadorFacturacion);
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        Assert.Equal(20m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        Assert.Equal(0m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
        using var credito = await AcreditarAsync(f, 1, false); Correcta(credito);
        Assert.Equal(100m, (await UltimaNotaAsync()).Total);
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }
    [Theory]
    [InlineData("ResponsableGasto", "")]
    [InlineData("ConfirmarGastoLaboral", "false")]
    [InlineData("TipoPago", "2")]
    [InlineData("Detalles[0].ConceptoRetencion", "1")]
    public async Task RechazaUsoComoFacturaGenerica(string campo, string valor)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.GastosMenores); datos[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.GastosMenores, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.GastosMenores);
    }
    [Fact]
    public async Task CreditoNoPuedeInventarUnaEntradaDeBienes()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.GastosMenores);
        using var r = await EmitirEspecialAsync(TipoComprobante.GastosMenores, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.GastosMenores);
        using var credito = await AcreditarAsync(f, 1, true);
        Assert.Equal(HttpStatusCode.OK, credito.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }
}

public class RegimenesE44Tests : PruebaComprobanteEspecial
{
    [Fact]
    public async Task EmiteExentoSinAlterarTasaNiPrecioDelCatalogoYAdmiteCredito()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.RegimenesEspeciales);
        datos["Detalles[0].PrecioUnitario"] = "0.01"; datos["Detalles[0].IndicadorFacturacion"] = "1";
        using var r = await EmitirEspecialAsync(TipoComprobante.RegimenesEspeciales, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.RegimenesEspeciales);
        Assert.Equal(54m, f.Total); Assert.Equal(54m, f.MontoExento); Assert.Equal(0m, f.Itbis);
        Assert.Equal((byte)4, f.Detalles.Single().IndicadorFacturacion);
        var p = await LeerDbAsync(db => db.Productos.SingleAsync());
        Assert.Equal(16m, p.TasaItbis); Assert.Equal(27m, p.Precio); Assert.Equal(18m, p.Existencia);
        using var credito = await AcreditarAsync(f, 1, true); Correcta(credito);
        var nota = await UltimaNotaAsync(); Assert.Equal(27m, nota.Total);
        Assert.Equal(f.DatosEspeciales!.ReferenciaSoporte, nota.DatosEspeciales!.ReferenciaSoporte);
        Assert.Equal(27m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
    }
    [Theory]
    [InlineData("ClienteId", "")]
    [InlineData("ConfirmarRegimenEspecial", "false")]
    [InlineData("FundamentoFiscal", "")]
    [InlineData("ReferenciaSoporte", "")]
    [InlineData("FechaVencimientoSoporte", "2025-01-01")]
    public async Task RequiereRespaldoYCompradorAntesDeConsumirE44(string campo, string valor)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.RegimenesEspeciales); datos[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.RegimenesEspeciales, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.RegimenesEspeciales);
    }
}

public class ExportacionesE46Tests : PruebaComprobanteEspecial
{
    [Fact]
    public async Task ExportacionTasaCeroDescuentaBienesYConservaDatosExtranjeros()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Exportaciones);
        using var r = await EmitirEspecialAsync(TipoComprobante.Exportaciones, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.Exportaciones);
        Assert.Equal(54m, f.MontoGravado0); Assert.Equal(0m, f.MontoExento); Assert.Equal(0m, f.Itbis);
        Assert.Equal("US", f.PaisComprador); Assert.Equal("DEMO-EXTERIOR", f.IdentificadorExtranjero); Assert.Null(f.RncComprador);
        using var credito = await AcreditarAsync(f, 1, true); Correcta(credito);
        Assert.Equal(19m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        Assert.Equal(27m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
    }
    [Theory]
    [InlineData("PaisCodigo", "DO")]
    [InlineData("IdentificadorExtranjero", "")]
    [InlineData("Direccion", "")]
    [InlineData("ConfirmarExportacionBienes", "false")]
    [InlineData("ReferenciaSoporte", "")]
    public async Task RechazaExportacionSinCondiciones(string campo, string valor)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Exportaciones); datos[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.Exportaciones, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.Exportaciones);
    }
    [Fact]
    public async Task UnServicioNoSeConvierteEnExportacionDeBienes()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Exportaciones, true);
        using var r = await EmitirEspecialAsync(TipoComprobante.Exportaciones, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.Exportaciones);
    }
}

public class PagosExteriorE47Tests : PruebaComprobanteEspecial
{
    [Theory]
    [InlineData("5", "54.00", "146.00")]
    [InlineData("6", "30.00", "170.00")]
    public async Task CalculaIsrSinItbisSinStockYSinSumarloAVentas(string concepto, string retencion, string neto)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        datos["Detalles[0].ConceptoRetencion"] = concepto;
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        Assert.Equal(200m, f.Total); Assert.Equal(0m, f.Itbis);
        Assert.Equal(Importe(retencion), f.DatosEspeciales!.TotalIsrRetenido);
        Assert.Equal(Importe(neto), f.DatosEspeciales.MontoNetoPagar);
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        Assert.Equal(0m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
        using var credito = await AcreditarAsync(f, 1, false); Correcta(credito);
        var nota = await UltimaNotaAsync(); Assert.Equal(100m, nota.Total);
        Assert.Equal(Importe(retencion) / 2, nota.DatosEspeciales!.TotalIsrRetenido);
        using var debito = await Administrador.GetAsync($"/Facturas/CrearNotaDebito/{f.Id}");
        Assert.Equal(HttpStatusCode.NotFound, debito.StatusCode);
    }
    [Theory]
    [InlineData("ConfirmarNoResidente", "false")]
    [InlineData("ConfirmarRentaFuenteDominicana", "false")]
    [InlineData("ConfirmarSinConvenio", "false")]
    [InlineData("PaisCodigo", "DO")]
    [InlineData("Detalles[0].ConceptoRetencion", "1")]
    public async Task RechazaSinCondicionesFiscalesDeclaradas(string campo, string valor)
    {
        var datos = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); datos[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.PagosExterior);
    }
    private static decimal Importe(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}
