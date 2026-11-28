using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.ComprobantesEspeciales;
using NexoFELRD.Web.Services.Reportes;
using UglyToad.PdfPig;

namespace NexoFELRD.UnitTests;

public class ExportacionReportesTests
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static ExportacionReportesTests()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
    }

    private static ReporteIndexViewModel Ejemplo(int cantidad = 1)
    {
        var m = new ReporteIndexViewModel
        {
            Desde = new(2026, 11, 1), Hasta = new(2026, 11, 27), VentasNetas = 150.50m,
            CantidadDocumentos = cantidad, CantidadDocumentosVenta = cantidad
        };
        m.Documentos = Enumerable.Range(1, cantidad).Select(i => new ReporteDocumentoViewModel
        {
            Id = i, NumeroInterno = $"DOC-{i:D5}", ENCF = $"E440000{i:D6}",
            FechaEmision = new(2026, 11, 23), TipoComprobante = TipoComprobante.RegimenesEspeciales,
            Comprador = "Entidad histórica de prueba", Estado = EstadoFactura.Confirmada,
            TieneEfectoFiscal = true, Subtotal = 150.50m, Total = 150.50m
        }).ToList();
        return m;
    }
    private static XDocument Parte(ZipArchive zip, string nombre)
    {
        using var s = zip.GetEntry(nombre)!.Open(); return XDocument.Load(s);
    }
    private static XElement Celda(XDocument hoja, string referencia) =>
        hoja.Descendants(Ns + "c").Single(c => (string?)c.Attribute("r") == referencia);

    [Fact]
    public void ExcelEsUnPaqueteRealConSeisHojasEstilosYRelacionesInternas()
    {
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(Ejemplo())));
        Assert.Equal(23, zip.Entries.Count);
        foreach (var parte in zip.Entries)
        {
            using var s = parte.Open(); _ = XDocument.Load(s);
        }
        var libro = Parte(zip, "xl/workbook.xml");
        Assert.Equal(new[] { "Documentos", "Resumen", "Retenciones", "Diario", "Tipos", "Productos" },
            libro.Descendants(Ns + "sheet").Select(s => (string)s.Attribute("name")!));
        var tipos = Parte(zip, "[Content_Types].xml");
        Assert.Equal(14, tipos.Root!.Elements().Count(e => e.Name.LocalName == "Override"));
        Assert.All(tipos.Root.Elements(), e => Assert.Equal(tipos.Root.Name.Namespace, e.Name.Namespace));
        var relaciones = Parte(zip, "xl/_rels/workbook.xml.rels");
        Assert.Equal(7, relaciones.Root!.Elements().Count());
        Assert.All(relaciones.Root.Elements(), e => Assert.Equal(relaciones.Root.Name.Namespace, e.Name.Namespace));
        Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("vba", StringComparison.OrdinalIgnoreCase));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal("frozen", (string?)hoja.Descendants(Ns + "pane").Single().Attribute("state"));
        Assert.Equal("3", (string?)hoja.Descendants(Ns + "pane").Single().Attribute("xSplit"));
        Assert.Equal("2", (string?)hoja.Descendants(Ns + "pane").Single().Attribute("ySplit"));
        Assert.Equal("D3", (string?)hoja.Descendants(Ns + "pane").Single().Attribute("topLeftCell"));
        Assert.Equal("A2:T3", (string?)Parte(zip, "xl/tables/table1.xml").Descendants(Ns + "autoFilter").Single().Attribute("ref"));
        Assert.Contains("Documentos emitidos", Celda(hoja, "A1").Value);
        Assert.Equal(new[] { "A1:K1", "L1:T1" }, hoja.Descendants(Ns + "mergeCell").Select(c => (string?)c.Attribute("ref")));
    }

    [Fact]
    public void FechasYDineroSonNumericosYElEncfPermaneceTexto()
    {
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(Ejemplo())));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal("inlineStr", (string?)Celda(hoja, "B3").Attribute("t"));
        Assert.Equal("E440000000001", Celda(hoja, "B3").Value);
        Assert.Equal("n", (string?)Celda(hoja, "C3").Attribute("t"));
        Assert.Equal(new DateTime(2026, 11, 23).ToOADate().ToString("R", CultureInfo.InvariantCulture), Celda(hoja, "C3").Value);
        Assert.Equal("150.50", Celda(hoja, "I3").Value);
        Assert.Equal("n", (string?)Celda(hoja, "I3").Attribute("t"));
        Assert.Equal("2", (string?)Celda(hoja, "I3").Attribute("s"));
        Assert.Equal("DOP", Celda(hoja, "E3").Value);
    }

    [Fact]
    public void TablaVaciaConservaFiltrosSinInventarUnaFilaDeComprobante()
    {
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(Ejemplo(0))));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal(2, hoja.Descendants(Ns + "row").Count());
        var tabla = Parte(zip, "xl/tables/table1.xml");
        Assert.Equal("A2:T3", (string?)tabla.Root!.Attribute("ref"));
        Assert.Equal(20, tabla.Descendants(Ns + "tableColumn").Count());
        Assert.Equal("TableStyleLight1", (string?)tabla.Descendants(Ns + "tableStyleInfo").Single().Attribute("name"));
        Assert.Equal("20", (string?)tabla.Descendants(Ns + "tableColumns").Single().Attribute("count"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReordenarVistaNoPierdeRetencionesReferenciaNiSigno(bool credito)
    {
        var m = Ejemplo(); var d = m.Documentos.Single();
        d.TipoComprobante = credito ? TipoComprobante.NotaCredito : TipoComprobante.PagosExterior;
        d.TipoComprobanteAfectado = credito ? TipoComprobante.PagosExterior : null;
        d.Total = 100.01m; d.Subtotal = 100.01m; d.IsrRetenido = 27.00m;
        d.ENCFOriginal = credito ? "E470000000001" : null; d.FacturaAfectadaId = credito ? 77 : null;
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(m)));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal(credito ? "34" : "47", Celda(hoja, "A3").Value);
        Assert.Equal("100.01", Celda(hoja, "I3").Value);
        Assert.Equal("27.00", Celda(hoja, "N3").Value);
        Assert.Equal(credito ? "-73.01" : "73.01", Celda(hoja, "O3").Value);
        Assert.Equal(credito ? "-100.01" : "100.01", Celda(hoja, "P3").Value);
        Assert.Equal(credito ? "E470000000001" : "", Celda(hoja, "R3").Value);
        Assert.Equal(credito ? "77" : "", Celda(hoja, "T3").Value);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"https://example.test\",\"x\")")]
    [InlineData("+SUM(1,2)")]
    [InlineData("-1+2")]
    [InlineData("@SUM(1,2)")]
    public void DatosDelUsuarioNoSeConviertenEnFormulas(string texto)
    {
        var m = Ejemplo(); m.Documentos[0].Comprador = texto;
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(m)));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Empty(hoja.Descendants(Ns + "f"));
        Assert.Equal("inlineStr", (string?)Celda(hoja, "D3").Attribute("t"));
        Assert.Equal(texto, Celda(hoja, "D3").Value);
        Assert.Empty(hoja.Descendants(Ns + "hyperlink"));
    }

    [Fact]
    public void TextoConControlesXmlYAcentosSeExportaSinRomperElArchivo()
    {
        var m = Ejemplo(); m.Documentos[0].Comprador = "  Café & <QA>\u0001 _x0041_ 漢字  ";
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(m)));
        var celda = Celda(Parte(zip, "xl/worksheets/sheet1.xml"), "D3");
        Assert.Equal("  Café & <QA> _x005F_x0041_ 漢字  ", celda.Value);
    }

    [Fact]
    public void UnAnuladoSinEfectoFiscalNoSePresentaComoImporteDelCalculo()
    {
        var m = Ejemplo(); m.Documentos[0].TieneEfectoFiscal = false; m.Documentos[0].Estado = EstadoFactura.Anulada;
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(m)));
        var hoja = Parte(zip, "xl/worksheets/sheet1.xml");
        Assert.Equal("150.50", Celda(hoja, "I3").Value);
        Assert.Equal("0.00", Celda(hoja, "P3").Value);
        Assert.Equal("No", Celda(hoja, "Q3").Value);
    }

    [Fact]
    public void ElCreditoDeExteriorSeRestaConSusRetencionesYNoConElBrutoSolamente()
    {
        var m = Ejemplo(); var d = m.Documentos[0];
        d.TipoComprobante = TipoComprobante.NotaCredito; d.TipoComprobanteAfectado = TipoComprobante.PagosExterior;
        d.Total = 100m; d.IsrRetenido = 27m;
        using var zip = new ZipArchive(new MemoryStream(ServicioExportacionReportes.Excel(m)));
        var hoja = Parte(zip, "xl/worksheets/sheet3.xml");
        Assert.Equal("-100", Celda(hoja, "D3").Value);
        Assert.Equal("-27", Celda(hoja, "F3").Value);
        Assert.Equal("-73", Celda(hoja, "G3").Value);
    }

    [Fact]
    public void PdfVacioEsLegibleYDeclaraElAlcanceInterno()
    {
        using var pdf = PdfDocument.Open(ServicioExportacionReportes.Pdf(Ejemplo(0)));
        var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        Assert.Contains("Reporte del período", texto);
        Assert.Contains("Sin resultados", texto);
        Assert.Contains("No acredita", texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DOP", texto);
    }

    [Fact]
    public void PdfPaginadoConservaElUltimoRegistroYRepiteElEncabezado()
    {
        var bytes = ServicioExportacionReportes.Pdf(Ejemplo(205));
        using var pdf = PdfDocument.Open(bytes);
        Assert.True(pdf.NumberOfPages > 4);
        var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        Assert.Contains("DOC-00001", texto); Assert.Contains("DOC-00205", texto);
        Assert.All(pdf.GetPages().Where(p => p.Text.Contains("DOC-")), p => Assert.Contains("Número interno", p.Text));
        Guardar("reporte-paginado.pdf", bytes);
        Guardar("reporte-ejemplo.xlsx", ServicioExportacionReportes.Excel(Ejemplo()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RechazaMasDeCincoMilSinEmitirUnArchivoParcial(bool pdf)
    {
        var m = Ejemplo(5001);
        Assert.Throws<ArgumentException>(() => pdf ? ServicioExportacionReportes.Pdf(m) : ServicioExportacionReportes.Excel(m));
    }

    [Theory]
    [InlineData("US", "Estados Unidos")]
    [InlineData("EC", "Ecuador")]
    [InlineData("EE", "Estonia")]
    [InlineData("FR", "Francia")]
    [InlineData("GH", "Ghana")]
    public void PaisesSonEspanolesYConservanCodigoIso(string codigo, string nombre)
    {
        var anterior = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var idioma in new[] { "es-DO", "en-US", "fr-FR" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(idioma);
                Assert.Equal(nombre, ReglasComprobantesEspeciales.Paises[codigo]);
            }
        }
        finally { CultureInfo.CurrentUICulture = anterior; }
        Assert.Throws<NotSupportedException>(() =>
            ((IDictionary<string, string>)ReglasComprobantesEspeciales.Paises).Add("ZZ", "País ficticio"));
        Assert.True(ReglasComprobantesEspeciales.PaisExteriorValido(codigo));
        Assert.False(ReglasComprobantesEspeciales.PaisExteriorValido("DO"));
        Assert.False(ReglasComprobantesEspeciales.PaisExteriorValido("XX"));
    }

    [Theory]
    [InlineData(TipoComprobante.GastosMenores, "Gasto sin transparentar ITBIS")]
    [InlineData(TipoComprobante.PagosExterior, "Sin ITBIS en este flujo")]
    [InlineData(TipoComprobante.RegimenesEspeciales, "Exento")]
    public void ClasificacionVisibleDistingueExencionYFlujosSinItbis(TipoComprobante tipo, string texto) =>
        Assert.Equal(texto, PresentacionComprobante.ClasificacionLinea(tipo, 4));

    private static void Guardar(string nombre, byte[] bytes)
    {
        var carpeta = Environment.GetEnvironmentVariable("NEXOFEL_CIERRE_EVIDENCIAS");
        if (string.IsNullOrWhiteSpace(carpeta)) return;
        Directory.CreateDirectory(carpeta); File.WriteAllBytes(Path.Combine(carpeta, nombre), bytes);
    }
}
