using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.Documentos;
using NexoFELRD.Web.Services.Reportes;
using UglyToad.PdfPig;

namespace NexoFELRD.UnitTests;

public class MonedaPagosRevisionTests
{
    [Theory]
    [InlineData("DOP", "1", false, true)]
    [InlineData("USD", "59", true, true)]
    [InlineData("USD", "60", true, true)]
    [InlineData("EUR", "65.123456", true, true)]
    [InlineData("USD", "0", true, false)]
    [InlineData("USD", "-1", true, false)]
    [InlineData("USD", "1000001", true, false)]
    [InlineData("USD", "60.1234567", true, false)]
    [InlineData("DOP", "60", true, false)]
    [InlineData("GBP", "60", true, false)]
    [InlineData("USD", "60", false, false)]
    public void ValidaMonedaTasaYConfirmacion(string moneda, string tasa, bool confirmacion, bool valida) =>
        Assert.Equal(valida, MonedaDocumento.Validar(moneda, D(tasa), confirmacion) == null);

    private static decimal D(string v) => decimal.Parse(v, CultureInfo.InvariantCulture);
    private static Factura Ejemplo() => new()
    {
        Id = 7, NumeroInterno = "QA-MONEDA", ENCF = "E470000000001", Estado = EstadoFactura.Confirmada,
        TipoComprobante = TipoComprobante.PagosExterior, FechaEmision = new(2026, 11, 29),
        RazonSocialComprador = "Beneficiario de prueba", IdentificadorExtranjero = "QA-EX-01",
        MontoExento = 100, Subtotal = 100, Total = 100,
        DatosEspeciales = new() { MotivoOperacion = "Servicio simulado", DeclaracionOperador = "Datos de prueba, no verificación oficial", TotalIsrRetenido = 27, MontoNetoPagar = 73 },
        Detalles = [new() { NumeroLinea = 1, NombreItem = "Servicio de prueba", CodigoProducto = "QA-SRV", IndicadorBienOServicio = TipoItemDgii.Servicio,
            IndicadorFacturacion = 4, Cantidad = 1, PrecioUnitario = 100, Subtotal = 100, MontoIsrRetenido = 27, TasaIsrRetencion = 27 }]
    };

    [Theory]
    [InlineData("USD", "59", "5900", "1593", "4307")]
    [InlineData("USD", "60", "6000", "1620", "4380")]
    [InlineData("EUR", "65.25", "6525", "1761.75", "4763.25")]
    public void ConvierteSinAlterarMonedaOriginalNiPorcentaje(string moneda, string tasa, string total, string isr, string neto)
    {
        var f = Ejemplo(); MonedaDocumento.Aplicar(f, moneda, D(tasa));
        Assert.Equal(100m, f.TotalMoneda); Assert.Equal(moneda, f.Moneda); Assert.Equal(D(tasa), f.TasaCambioDop);
        Assert.Equal(D(total), f.Total); Assert.Equal(D(isr), f.DatosEspeciales!.TotalIsrRetenido);
        Assert.Equal(100m, f.Detalles.Single().PrecioUnitarioMoneda); Assert.Equal(100m, f.Detalles.Single().SubtotalMoneda);
        Assert.Equal(D(neto), f.DatosEspeciales.MontoNetoPagar); Assert.Equal(27m, f.Detalles.Single().TasaIsrRetencion);
        Assert.Equal(f.Subtotal + f.Itbis, f.Total); Assert.Equal(f.Total, f.Detalles.Sum(d => d.Subtotal + d.Itbis));
    }

    [Fact]
    public void DopConservaExactamenteLosImportesHistoricos()
    {
        var f = Ejemplo(); f.Subtotal = f.Total = f.MontoExento = 100.01m; f.Detalles.Single().Subtotal = 100.01m;
        MonedaDocumento.Aplicar(f, "DOP", 1); Assert.Equal(100.01m, f.Total); Assert.Equal(100.01m, f.TotalMoneda);
    }

    [Fact]
    public void ConversionQueExcedePrecisionOSeRedondeaACeroSeRechaza()
    {
        var f = Ejemplo(); f.Detalles.Single().Subtotal = 9999999999999999.99m;
        Assert.Throws<InvalidOperationException>(() => MonedaDocumento.Aplicar(f, "USD", 1000000));
        Assert.Throws<InvalidOperationException>(() => MonedaDocumento.Aplicar(Ejemplo(), "USD", 0.000001m));
    }

    [Fact]
    public void NotasConservanTasaYAbsorbenCentavosEnMonedaOriginal()
    {
        var original = Ejemplo(); original.Moneda = "USD"; original.TasaCambioDop = 59;
        original.Subtotal = original.Total = 59; original.SubtotalMoneda = original.TotalMoneda = 1; original.ItbisMoneda = 0;
        var notas = new List<Factura>();
        foreach(var monto in new[] {19.67m, 19.67m, 19.66m})
        {
            var n = new Factura { TipoComprobante = TipoComprobante.NotaCredito, Estado = EstadoFactura.Confirmada, Subtotal = monto, Total = monto };
            MonedaDocumento.HeredarNota(n, original, notas); notas.Add(n);
            Assert.Equal("USD", n.Moneda); Assert.Equal(59m, n.TasaCambioDop);
        }
        Assert.Equal(1m, notas.Sum(n => n.TotalMoneda)); Assert.Equal(59m, notas.Sum(n => n.Total));
    }

    [Fact]
    public void RetencionesParcialesConservanElResiduoFinal()
    {
        decimal aplicado = 0, retenido = 0;
        foreach(var pago in new[] {33.33m, 33.33m, 33.34m})
        { aplicado += pago; retenido += ServicioPagosComprobante.Cuota(27.01m, 100, aplicado, retenido); }
        Assert.Equal(27.01m, retenido);
    }

    [Fact]
    public void CambiarMonedaTasaOCasoCambiaLaHuellaDeEmision()
    {
        var m = new ComprobanteEspecialCrearViewModel { TipoComprobante = TipoComprobante.PagosExterior, FechaEmision = new(2026, 11, 29) };
        var inicial = ProteccionEmision.Huella(m); m.Moneda = "USD"; m.TasaCambioDop = 59; m.ConfirmarMonedaManual = true;
        var usd = ProteccionEmision.Huella(m); Assert.NotEqual(inicial, usd);
        m.TasaCambioDop = 60; Assert.NotEqual(usd, ProteccionEmision.Huella(m));
        var anterior = ProteccionEmision.Huella(m); m.RevisionFiscalId = 1; m.TratamientoParticular = true;
        Assert.NotEqual(anterior, ProteccionEmision.Huella(m));
    }

    [Fact]
    public void PdfContieneOrigenTasaManualEquivalenteYNuncaDiceConsultaOficial()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        var f = Ejemplo(); MonedaDocumento.Aplicar(f, "USD", 60);
        f.Detalles.Single().ConceptoRetencion = ConceptoRetencionEspecial.ServiciosGeneralesExterior;
        var servicio = new ServicioComprobantePdf(Options.Create(new DocumentoPdfOpciones { NombreEmisor = "NexoFEL RD - QA", UrlBaseConsulta = "https://localhost:7184/" }));
        var bytes = servicio.Generar(f);
        using var pdf = PdfDocument.Open(bytes); var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        foreach(var s in new[] { "USD", "100.00", "6,000.00", "Tasa manual", "60", "no consultada", "DOP", "1,620.00", "4,380.00" }) Assert.Contains(s, texto);
        Assert.Equal(1, pdf.NumberOfPages);
        Assert.Equal(6000m, f.Total); Assert.Equal(100m, f.TotalMoneda);
        var salida = Environment.GetEnvironmentVariable("NEXOFEL_FINANZAS_EVIDENCIAS");
        if (!string.IsNullOrEmpty(salida)) { Directory.CreateDirectory(salida); File.WriteAllBytes(Path.Combine(salida, "ejemplo-usd-60.pdf"), bytes); }
    }

    [Fact]
    public void ExcelConservaTotalesDopYAgregaMonedaTasaNumericaYTotalOriginal()
    {
        var m = new ReporteIndexViewModel { Desde = new(2026, 11, 1), Hasta = new(2026, 11, 29) };
        m.Documentos.Add(new() { Id = 7, NumeroInterno = "QA-USD", TipoComprobante = TipoComprobante.PagosExterior,
            MonedaOriginal = "USD", TasaCambioDop = 59.123456m, TotalMonedaOriginal = 100, Total = 5912.35m, Subtotal = 5912.35m, FechaEmision = m.Hasta });
        var bytes = ServicioExportacionReportes.Excel(m);
        using var zip = new ZipArchive(new MemoryStream(bytes));
        using var s = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(); var xml = XDocument.Load(s);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XElement C(string r) => xml.Descendants(ns + "c").Single(c => (string?)c.Attribute("r") == r);
        Assert.Equal("USD", C("U3").Value); Assert.Equal("59.123456", C("V3").Value); Assert.Equal("n", (string?)C("V3").Attribute("t"));
        Assert.Equal("100", C("W3").Value); Assert.Equal("5912.35", C("I3").Value);
        var salida = Environment.GetEnvironmentVariable("NEXOFEL_FINANZAS_EVIDENCIAS");
        if (!string.IsNullOrEmpty(salida)) { Directory.CreateDirectory(salida); File.WriteAllBytes(Path.Combine(salida, "ejemplo-reporte-multimoneda.xlsx"), bytes); }
    }
}
