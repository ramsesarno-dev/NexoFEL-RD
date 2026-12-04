using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.ComprobantesEspeciales;
using Microsoft.AspNetCore.DataProtection;

namespace NexoFELRD.UnitTests;

public class ComprasE41ReglasTests
{
    [Theory]
    [InlineData(ConceptoRetencionEspecial.BienesOrdinarios, "2026-06-30", 0)]
    [InlineData(ConceptoRetencionEspecial.ServiciosProfesionales, "2026-06-30", 10)]
    [InlineData(ConceptoRetencionEspecial.ServiciosProfesionales, "2026-07-01", 15)]
    [InlineData(ConceptoRetencionEspecial.ServiciosTecnicos, "2026-06-30", 2)]
    [InlineData(ConceptoRetencionEspecial.ServiciosTecnicos, "2026-07-01", 3)]
    [InlineData(ConceptoRetencionEspecial.Alquileres, "2026-07-01", 15)]
    public void RetencionSeDeterminaPorConceptoYFecha(ConceptoRetencionEspecial concepto, string fecha, decimal tasa)
        => Assert.Equal(tasa, new ReglaComprasE41().TasaIsr(concepto, DateTime.Parse(fecha)));

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("400000005", false, true)]
    [InlineData("400000005", true, false)]
    [InlineData("A400000005", true, true)]
    public void RechazaProveedorSinIdentificacionODeclaraciones(string? id, bool noRegistrado, bool juridico)
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.Compras);
        m.IdentificacionFiscal = id; m.ConfirmarProveedorNoRegistrado = noRegistrado; m.ConfirmarEmisorJuridico = juridico;
        Assert.NotEmpty(new ReglaComprasE41().Validar(m, null));
    }

    [Theory]
    [InlineData(TipoItemDgii.Bien, ConceptoRetencionEspecial.ServiciosProfesionales)]
    [InlineData(TipoItemDgii.Servicio, ConceptoRetencionEspecial.BienesOrdinarios)]
    [InlineData(TipoItemDgii.Servicio, ConceptoRetencionEspecial.ServiciosDigitalesExterior)]
    public void RechazaConceptoQueNoCorresponde(TipoItemDgii tipo, ConceptoRetencionEspecial concepto) =>
        Assert.NotEmpty(new ReglaComprasE41().ValidarLinea(
            new() { ConceptoRetencion = concepto }, new() { IndicadorBienOServicio = tipo }));
}

public class GastosMenoresE43ReglasTests
{
    [Fact]
    public void ExigePersonalYDesembolsoLaboral()
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.GastosMenores);
        var regla = new ReglaGastosMenoresE43();
        Assert.Empty(regla.Validar(m, null));
        m.ConfirmarGastoLaboral = false;
        Assert.NotEmpty(regla.Validar(m, null));
        m.ConfirmarGastoLaboral = true; m.ResponsableGasto = " ";
        Assert.NotEmpty(regla.Validar(m, null));
    }
    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    [InlineData((byte)3)]
    [InlineData((byte)4)]
    public void NoTransparentaItbisAunqueElCatalogoTengaTasa(byte indicador)
    {
        Assert.Equal((byte)4, new ReglaGastosMenoresE43().Indicador(new() { IndicadorFacturacion = indicador }));
        Assert.Equal(0, ReglasComprobantesEspeciales.EfectoInventario(TipoComprobante.GastosMenores));
    }
}

public class RegimenesE44ReglasTests
{
    [Theory]
    [InlineData("cliente")]
    [InlineData("declaracion")]
    [InlineData("fundamento")]
    [InlineData("soporte")]
    [InlineData("vencimiento")]
    public void ExigeCompradorYRespaldoVigente(string campo)
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.RegimenesEspeciales);
        var cliente = new Cliente { Activo = true, Nombre = "Entidad simulada", IdentificacionFiscal = "400000005" };
        Assert.Empty(new ReglaRegimenesEspecialesE44().Validar(m, cliente));
        switch (campo)
        {
            case "cliente": cliente.Activo = false; break;
            case "declaracion": m.ConfirmarRegimenEspecial = false; break;
            case "fundamento": m.FundamentoFiscal = ""; break;
            case "soporte": m.ReferenciaSoporte = ""; break;
            default: m.FechaVencimientoSoporte = m.FechaEmision.AddDays(-1); break;
        }
        Assert.NotEmpty(new ReglaRegimenesEspecialesE44().Validar(m, cliente));
    }
    [Fact]
    public void ExencionEsDeLaOperacionYNoModificaCatalogo()
    {
        var p = new Producto { IndicadorFacturacion = 1, TasaItbis = 18 };
        Assert.Equal((byte)4, new ReglaRegimenesEspecialesE44().Indicador(p));
        Assert.Equal((byte)1, p.IndicadorFacturacion); Assert.Equal(18, p.TasaItbis);
    }
}

public class ExportacionesE46ReglasTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("DO")]
    [InlineData("ZZ")]
    public void RechazaPaisAusenteLocalOInexistente(string? pais)
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.Exportaciones); m.PaisCodigo = pais;
        Assert.NotEmpty(new ReglaExportacionesE46().Validar(m, null));
    }
    [Fact]
    public void ExportacionDeBienesEsTasaCeroNoExencionNiServicio()
    {
        var regla = new ReglaExportacionesE46();
        Assert.Equal((byte)3, regla.Indicador(new()));
        Assert.NotEmpty(regla.ValidarLinea(new(), new() { IndicadorBienOServicio = TipoItemDgii.Servicio }));
        Assert.Empty(regla.Validar(DatosEspecialesUnitarios.Modelo(TipoComprobante.Exportaciones), null));
    }
}

public class PagosExteriorE47ReglasTests
{
    [Theory]
    [InlineData(ConceptoRetencionEspecial.ServiciosGeneralesExterior, "2026-06-30", 27)]
    [InlineData(ConceptoRetencionEspecial.ServiciosGeneralesExterior, "2026-07-01", 27)]
    [InlineData(ConceptoRetencionEspecial.ServiciosDigitalesExterior, "2026-06-30", 27)]
    [InlineData(ConceptoRetencionEspecial.ServiciosDigitalesExterior, "2026-07-01", 15)]
    public void NoUsaUnaTasaUnicaParaTodoPagoExterior(ConceptoRetencionEspecial concepto, string fecha, decimal tasa) =>
        Assert.Equal(tasa, new ReglaPagosExteriorE47().TasaIsr(concepto, DateTime.Parse(fecha)));
    [Theory]
    [InlineData("residente")]
    [InlineData("fuente")]
    [InlineData("convenio")]
    public void RequiereCondicionesFiscalesDeclaradas(string condicion)
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.PagosExterior);
        Assert.Empty(new ReglaPagosExteriorE47().Validar(m, null));
        if (condicion == "residente") m.ConfirmarNoResidente = false;
        if (condicion == "fuente") m.ConfirmarRentaFuenteDominicana = false;
        if (condicion == "convenio") m.ConfirmarSinConvenio = false;
        Assert.NotEmpty(new ReglaPagosExteriorE47().Validar(m, null));
    }
}

public class EspecialesCompartidasTests
{
    [Theory]
    [InlineData(TipoComprobante.Compras, 1, CategoriaReporteFiscal.Compra)]
    [InlineData(TipoComprobante.GastosMenores, 0, CategoriaReporteFiscal.Gasto)]
    [InlineData(TipoComprobante.RegimenesEspeciales, -1, CategoriaReporteFiscal.Venta)]
    [InlineData(TipoComprobante.Exportaciones, -1, CategoriaReporteFiscal.Venta)]
    [InlineData(TipoComprobante.PagosExterior, 0, CategoriaReporteFiscal.PagoExterior)]
    public void CategoriaEInventarioSonIndependientes(TipoComprobante tipo, int efecto, CategoriaReporteFiscal categoria)
    {
        Assert.Equal(efecto, ReglasComprobantesEspeciales.EfectoInventario(tipo));
        Assert.Equal(categoria, ClasificadorComprobanteFiscal.ObtenerCategoria(tipo));
        Assert.Equal(categoria, ClasificadorComprobanteFiscal.ObtenerCategoria(TipoComprobante.NotaCredito, tipo));
        Assert.True(ReglasComprobantesEspeciales.PuedeRecibirCredito(tipo));
        Assert.Equal(categoria == CategoriaReporteFiscal.Venta, ReglasComprobantesEspeciales.PuedeRecibirDebito(tipo));
        Assert.False(ReglasEmisionVenta.EsTipoHabilitado(tipo)); // No se abre el endpoint genérico.
    }
    [Theory]
    [InlineData("400000005", true)]
    [InlineData("400-00000-5", true)]
    [InlineData("A400000005", false)]
    [InlineData("00000000000", false)]
    [InlineData("４０００００００５", false)]
    public void IdentificacionNoAceptaLetrasNiDigitosUnicode(string id, bool valido) =>
        Assert.Equal(valido, ReglasComprobantesEspeciales.IdentificacionValida(id));
    [Fact]
    public void LosTokensNoSeReutilizanEntreTipos()
    {
        var proteccion = new ProteccionEmision(new EphemeralDataProtectionProvider());
        var token = proteccion.CrearToken("operador", ProteccionEmision.FlujoEspecial(TipoComprobante.Compras));
        Assert.True(proteccion.ValidarToken(token, "operador", ProteccionEmision.FlujoEspecial(TipoComprobante.Compras), 0, out _));
        Assert.False(proteccion.ValidarToken(token, "operador", ProteccionEmision.FlujoEspecial(TipoComprobante.GastosMenores), 0, out _));
    }
    [Fact]
    public void CambiarSoporteRetencionODeclaracionCambiaHuella()
    {
        var m = DatosEspecialesUnitarios.Modelo(TipoComprobante.Compras);
        var original = ProteccionEmision.Huella(m);
        m.ConfirmarProveedorNoRegistrado = false; Assert.NotEqual(original, ProteccionEmision.Huella(m));
        m.ConfirmarProveedorNoRegistrado = true; m.ReferenciaSoporte = "OTRO";
        Assert.NotEqual(original, ProteccionEmision.Huella(m));
        m.ReferenciaSoporte = "DEMO"; m.Detalles[0].ConceptoRetencion = ConceptoRetencionEspecial.ServiciosTecnicos;
        Assert.NotEqual(original, ProteccionEmision.Huella(m));
    }
    [Fact]
    public void ElUltimoAjusteConservaCentavosHistoricosDeRetencion()
    {
        var uno = AjustesComprobanteEspecial.RepartirRetencion(.02m, 0m, .05m, .15m, .15m);
        var dos = AjustesComprobanteEspecial.RepartirRetencion(.02m, uno, .05m, .15m, .10m);
        var tres = AjustesComprobanteEspecial.RepartirRetencion(.02m, uno + dos, .05m, .15m, .05m);
        Assert.Equal(.02m, uno + dos + tres);
    }
}

internal static class DatosEspecialesUnitarios
{
    public static ComprobanteEspecialCrearViewModel Modelo(TipoComprobante tipo) => new()
    {
        TipoComprobante = tipo, FechaEmision = new(2026, 11, 23), MotivoOperacion = "Operación simulada",
        NombreContraparte = tipo == TipoComprobante.GastosMenores ? null : "Contraparte simulada",
        IdentificacionFiscal = tipo == TipoComprobante.Compras ? "400000005" : null,
        IdentificadorExtranjero = tipo is TipoComprobante.Exportaciones or TipoComprobante.PagosExterior ? "DEMO-001" : null,
        PaisCodigo = tipo is TipoComprobante.Exportaciones or TipoComprobante.PagosExterior ? "US" : null,
        ResponsableGasto = "Personal simulado", Direccion = "Dirección de prueba",
        ConfirmarProveedorNoRegistrado = true, ConfirmarEmisorJuridico = true, ConfirmarGastoLaboral = true,
        ConfirmarRegimenEspecial = true, ConfirmarExportacionBienes = true,
        ConfirmarNoResidente = true, ConfirmarRentaFuenteDominicana = true, ConfirmarSinConvenio = true,
        FundamentoFiscal = "Fundamento de demostración", ReferenciaSoporte = "DEMO",
        FechaVencimientoSoporte = new(2027, 1, 1),
        Detalles = [new() { ProductoId = 1, Cantidad = 2, PrecioUnitario = 100, ConceptoRetencion = ConceptoRetencionEspecial.BienesOrdinarios }]
    };
}
