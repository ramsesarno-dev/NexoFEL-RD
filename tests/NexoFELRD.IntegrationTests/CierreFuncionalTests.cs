using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using AngleSharp.Html.Parser;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.IntegrationTests.Infraestructura;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Services.Reportes;
using UglyToad.PdfPig;

namespace NexoFELRD.IntegrationTests;

public class CierreFuncionalTests : PruebaComprobanteEspecial
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private string Filtros => $"desde={Hoy:yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}";

    [Theory]
    [InlineData("Administrador", true)]
    [InlineData("Facturador", false)]
    public async Task InicioSoloOfreceEnlacesAdministrativosAlRolAutorizado(string rol, bool permitido)
    {
        using var r = await (rol == "Administrador" ? Administrador : Facturador).GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var pagina = await new HtmlParser().ParseDocumentAsync(await r.Content.ReadAsStringAsync());
        Assert.Equal(permitido, pagina.QuerySelectorAll("a[href='/Productos/Crear']").Length > 0);
        Assert.Equal(permitido, pagina.QuerySelectorAll("a[href='/Reportes']").Length > 0);
        Assert.Equal(permitido, pagina.QuerySelectorAll("a[href='/Inventario']").Length > 0);
        Assert.NotNull(pagina.QuerySelector("a[href='/Comprobantes']"));
    }

    [Theory]
    [InlineData("/Reportes/Excel")]
    [InlineData("/Reportes/Pdf")]
    public async Task SoloAdministradorPuedeDescargarReportes(string ruta)
    {
        using var anonimo = await Anonimo.GetAsync(ruta);
        Assert.Equal(HttpStatusCode.Redirect, anonimo.StatusCode);
        Assert.Contains("Login", anonimo.Headers.Location!.OriginalString);
        using var facturador = await Facturador.GetAsync(ruta);
        AccesoDenegado(facturador);
        Assert.Equal(0, await LeerDbAsync(db => db.Facturas.CountAsync()));
    }

    [Theory]
    [InlineData("Excel")]
    [InlineData("Pdf")]
    public async Task PeriodoVacioSeDescargaSinModificarElNegocio(string formato)
    {
        var antes = await EstadoAsync();
        using var respuesta = await Administrador.GetAsync($"/Reportes/{formato}?{Filtros}");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", respuesta.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("attachment", respuesta.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(formato == "Pdf" ? "application/pdf" : ServicioExportacionReportes.MimeExcel,
            respuesta.Content.Headers.ContentType!.MediaType);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        if (formato == "Excel")
        {
            Assert.Equal(2, Hoja(bytes, 1).Descendants(Ns + "row").Count()); // Título y encabezados.
            Assert.Equal("0", Resumen(bytes)["Documentos en la descarga"]);
        }
        else
        {
            using var pdf = PdfDocument.Open(bytes);
            Assert.Contains("Sin resultados", string.Join(" ", pdf.GetPages().Select(p => p.Text)));
        }
        Assert.Equal(antes, await EstadoAsync());
    }

    [Theory]
    [InlineData("tipoSeleccionado=999")]
    [InlineData("tipoSeleccionado=abc")]
    [InlineData("desde=fecha-invalida")]
    [InlineData("hasta=2026-02-30")]
    [InlineData("desde=2026-11-27&hasta=2026-11-01")]
    [InlineData("incluirAnuladas=no-es-booleano")]
    public async Task FiltroMalformadoNoSeTransformaEnDescargaGeneral(string filtro)
    {
        foreach (var formato in new[] { "Excel", "Pdf" })
        {
            using var r = await Administrador.GetAsync($"/Reportes/{formato}?{filtro}");
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.Null(r.Content.Headers.ContentDisposition);
        }
    }

    [Fact]
    public async Task FiltrosDeTipoFechasYAnuladosSeAplicanIgualALasDescargas()
    {
        await SembrarDocumentosAsync(3);
        await ConDbAsync(async db =>
        {
            var docs = await db.Facturas.OrderBy(x => x.Id).ToListAsync();
            docs[0].FechaEmision = Hoy.AddDays(-1);
            docs[1].Estado = EstadoFactura.Anulada;
            docs[2].TipoComprobante = TipoComprobante.Exportaciones;
            await db.SaveChangesAsync();
        });
        using var activos = await Administrador.GetAsync($"/Reportes/Excel?{Filtros}");
        var bytes = await activos.Content.ReadAsByteArrayAsync();
        Assert.Equal(3, Hoja(bytes, 1).Descendants(Ns + "row").Count());
        Assert.Equal("46", Valor(Hoja(bytes, 1), "A3"));
        using var anulados = await Administrador.GetAsync($"/Reportes/Excel?{Filtros}&incluirAnuladas=true&tipoSeleccionado=32");
        var hoja = Hoja(await anulados.Content.ReadAsByteArrayAsync(), 1);
        Assert.Equal(3, hoja.Descendants(Ns + "row").Count());
        Assert.Contains("Anulada", hoja.ToString());
        Assert.Equal("0.00", Valor(hoja, "P3"));
        using var pdfRespuesta = await Administrador.GetAsync($"/Reportes/Pdf?{Filtros}&tipoSeleccionado=46");
        using var pdf = PdfDocument.Open(await pdfRespuesta.Content.ReadAsByteArrayAsync());
        var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        Assert.Contains("QA-DOC-00003", texto);
        Assert.DoesNotContain("QA-DOC-00001", texto);
        Assert.DoesNotContain("QA-DOC-00002", texto);
    }

    [Fact]
    public async Task DescargaSuperaDoscientosSinRecortarMientrasLaPantallaPermaneceAcotada()
    {
        await SembrarDocumentosAsync(205);
        using var html = await Administrador.GetAsync($"/Reportes?{Filtros}");
        var pagina = await new HtmlParser().ParseDocumentAsync(await html.Content.ReadAsStringAsync());
        Assert.Contains("primeros 200", pagina.Body!.TextContent);
        Assert.Equal(200, pagina.QuerySelectorAll("a[href^='/Facturas/Detalle/']").Length);
        var antes = await EstadoAsync();
        using var excel = await Administrador.GetAsync($"/Reportes/Excel?{Filtros}");
        var bytes = await excel.Content.ReadAsByteArrayAsync();
        Assert.Equal(207, Hoja(bytes, 1).Descendants(Ns + "row").Count());
        Assert.Equal("205", Resumen(bytes)["Documentos en la descarga"]);
        using var pdfRespuesta = await Administrador.GetAsync($"/Reportes/Pdf?{Filtros}");
        var pdfBytes = await pdfRespuesta.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(pdfBytes);
        var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
        Assert.Contains("QA-DOC-00001", texto); Assert.Contains("QA-DOC-00205", texto);
        Assert.True(pdf.NumberOfPages > 4);
        Assert.Equal(antes, await EstadoAsync());
        Guardar("reporte-205.xlsx", bytes); Guardar("reporte-205.pdf", pdfBytes);
    }

    [Theory]
    [InlineData("Excel")]
    [InlineData("Pdf")]
    public async Task LimiteDeDescargaRechazaElPeriodoCompletoSinGenerarReporteParcial(string formato)
    {
        await SembrarDocumentosAsync(5001);
        var antes = await EstadoAsync();
        using var r = await Administrador.GetAsync($"/Reportes/{formato}?{Filtros}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("5000", await r.Content.ReadAsStringAsync());
        Assert.Null(r.Content.Headers.ContentDisposition);
        Assert.Equal(antes, await EstadoAsync());
    }

    [Fact]
    public async Task BotonesUsanLosFiltrosAplicadosYNoLosValoresPredeterminados()
    {
        using var r = await Administrador.GetAsync($"/Reportes?{Filtros}&tipoSeleccionado=47&incluirAnuladas=true");
        var pagina = await new HtmlParser().ParseDocumentAsync(await r.Content.ReadAsStringAsync());
        foreach (var formato in new[] { "Excel", "Pdf" })
        {
            var href = pagina.QuerySelector($"a[href^='/Reportes/{formato}']")!.GetAttribute("href")!;
            Assert.Contains($"desde={Hoy:yyyy-MM-dd}", href);
            Assert.Contains($"hasta={Hoy:yyyy-MM-dd}", href);
            Assert.Contains("tipoSeleccionado=47", href);
            Assert.Contains("incluirAnuladas=True", href, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(45)]
    public async Task NuevoComprobanteDirigeAlFormularioConTipoPreseleccionado(int tipo)
    {
        using var r = await Facturador.GetAsync($"/Facturas/Crear?tipoComprobante={tipo}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var pagina = await new HtmlParser().ParseDocumentAsync(await r.Content.ReadAsStringAsync());
        Assert.Equal(tipo.ToString(CultureInfo.InvariantCulture),
            pagina.QuerySelector("select[name='TipoComprobante'] option[selected]")!.GetAttribute("value"));
        Assert.Contains("Operaciones no financieras", pagina.Body!.TextContent);
    }

    [Theory]
    [InlineData("41", HttpStatusCode.NotFound)]
    [InlineData("33", HttpStatusCode.NotFound)]
    [InlineData("999", HttpStatusCode.BadRequest)] // El enlazador rechaza valores que no existen en el enum.
    [InlineData("invalido", HttpStatusCode.BadRequest)]
    public async Task SelectorNoPermiteAbrirUnTipoAjenoComoVenta(string tipo, HttpStatusCode codigo)
    {
        using var r = await Administrador.GetAsync($"/Facturas/Crear?tipoComprobante={tipo}");
        Assert.Equal(codigo, r.StatusCode);
    }

    [Fact]
    public async Task UnSoloSelectorMuestraLosOchoTiposYLasNotasConservanSuReferencia()
    {
        using var r = await Facturador.GetAsync("/Comprobantes");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var pagina = await new HtmlParser().ParseDocumentAsync(await r.Content.ReadAsStringAsync());
        Assert.Equal(8, pagina.QuerySelectorAll("a.btn-primary").Length);
        Assert.Contains("no se emiten sin referencia", pagina.Body!.TextContent);
    }

    [Fact]
    public async Task CincoOperacionesReproducenLaConciliacionDeTusCapturasIncluidoExterior()
    {
        await ConDbAsync(async db =>
        {
            var p = (await db.Productos.FindAsync(ProductoId))!;
            p.Codigo = "PROD03"; p.Nombre = "Detergente líquido"; p.Existencia = 22;
            p.Precio = 150.50m; p.IndicadorFacturacion = 1; p.TasaItbis = 18; p.UnidadMedidaCodigo = 24;
            await db.SaveChangesAsync();
        });
        foreach (var tipo in new[] { TipoComprobante.Compras, TipoComprobante.GastosMenores,
            TipoComprobante.RegimenesEspeciales, TipoComprobante.Exportaciones, TipoComprobante.PagosExterior })
        {
            var datos = await DatosEspecialAsync(tipo);
            datos["Detalles[0].Cantidad"] = "1";
            datos["Detalles[0].PrecioUnitario"] = tipo == TipoComprobante.GastosMenores ? "50" : "100";
            if (tipo == TipoComprobante.PagosExterior)
            {
                var servicioId = 0;
                await ConDbAsync(async db =>
                {
                    var servicio = new Producto { Codigo = "PROD02", Nombre = "Instalación de sistema POS",
                        Precio = 999, IndicadorFacturacion = 1, TasaItbis = 18,
                        IndicadorBienOServicio = TipoItemDgii.Servicio, UnidadMedidaCodigo = 12, Activo = true };
                    db.Productos.Add(servicio); await db.SaveChangesAsync(); servicioId = servicio.Id;
                });
                datos["Detalles[0].ProductoId"] = servicioId.ToString(CultureInfo.InvariantCulture);
            }
            using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
            var f = await DocumentoEspecialAsync(tipo);
            Assert.Equal(2L, await LeerDbAsync(db => db.RangosComprobantesElectronicos
                .Where(x => x.TipoComprobante == tipo).Select(x => x.ProximaSecuencia).SingleAsync()));
            Assert.Equal(tipo switch { TipoComprobante.Compras or TipoComprobante.GastosMenores => 23m,
                TipoComprobante.RegimenesEspeciales => 22m, _ => 21m },
                await LeerDbAsync(db => db.Productos.Where(x => x.Id == ProductoId).Select(x => x.Existencia).SingleAsync()));
            using var detalle = await Administrador.GetAsync($"/Facturas/Detalle/{f.Id}");
            var pagina = await new HtmlParser().ParseDocumentAsync(await detalle.Content.ReadAsStringAsync());
            if (tipo is TipoComprobante.Exportaciones or TipoComprobante.PagosExterior)
            {
                Assert.Equal("DEMO-EXTERIOR", pagina.QuerySelector("#identificacion-contraparte")!.TextContent.Trim());
                Assert.Contains("Estados Unidos (US)", pagina.Body!.TextContent);
            }
            if (tipo == TipoComprobante.GastosMenores) Assert.Contains("Gasto sin transparentar ITBIS", pagina.Body!.TextContent);
            if (tipo == TipoComprobante.PagosExterior)
            {
                Assert.Equal(100m, f.Total); Assert.Equal(27m, f.DatosEspeciales!.TotalIsrRetenido);
                Assert.Equal(73m, f.DatosEspeciales.MontoNetoPagar);
                Assert.Contains("Servicios generales al exterior", pagina.Body!.TextContent);
                Assert.Contains("Sin ITBIS en este flujo", pagina.Body.TextContent);
                Assert.DoesNotContain("ServiciosGeneralesExterior", pagina.Body.TextContent);
            }
        }
        Assert.Equal(3, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        var reporte = await ReporteAsync();
        Assert.Equal(301m, Dinero(reporte.QuerySelector(".report-net-card h2")));
        foreach (var par in new[] { ("bruto", 268m), ("ret-itbis", 18m), ("ret-isr", 27m), ("neto", 223m) })
            Assert.Equal(par.Item2, Dinero(reporte.QuerySelector($"#resumen-retenciones [data-monto='{par.Item1}']")));
        var antes = await EstadoAsync();
        using var excel = await Administrador.GetAsync($"/Reportes/Excel?{Filtros}");
        var bytes = await excel.Content.ReadAsByteArrayAsync();
        var resumen = Resumen(bytes);
        Assert.Equal("301.00", resumen["Facturación neta"]);
        Assert.Equal("268.00", resumen["Compras, gastos y exterior: bruto ajustado"]);
        Assert.Equal("27.00", resumen["ISR retenido ajustado"]);
        Assert.Equal("223.00", resumen["Neto a pagar / ajustar (compras, gastos y exterior)"]);
        Assert.Equal("2", resumen["Documentos de ventas con efecto fiscal"]);
        Assert.Equal("5", resumen["Documentos con efecto fiscal"]);
        Assert.Equal(5, Hoja(bytes, 3).Descendants(Ns + "row").Count());
        Assert.Equal("2.00", Valor(Hoja(bytes, 6), "C3"));
        using var pdfRespuesta = await Administrador.GetAsync($"/Reportes/Pdf?{Filtros}");
        var pdfBytes = await pdfRespuesta.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(pdfBytes);
        Assert.Contains("223.00", string.Join(" ", pdf.GetPages().Select(p => p.Text)));
        Assert.Equal(antes, await EstadoAsync());
        Guardar("reporte-conciliacion.xlsx", bytes); Guardar("reporte-conciliacion.pdf", pdfBytes);
        var exterior = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        using var credito1 = await AcreditarAsync(exterior, 0.25m, false); Correcta(credito1);
        using var credito2 = await AcreditarAsync(exterior, 0.75m, false); Correcta(credito2);
        Assert.Equal(3, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        var final = await ReporteAsync();
        Assert.Equal(168m, Dinero(final.QuerySelector("#resumen-retenciones [data-monto='bruto']")));
        Assert.Equal(0m, Dinero(final.QuerySelector("#resumen-retenciones [data-monto='ret-isr']")));
        Assert.Equal(150m, Dinero(final.QuerySelector("#resumen-retenciones [data-monto='neto']")));
        Assert.Equal(301m, Dinero(final.QuerySelector(".report-net-card h2")));
    }

    private async Task SembrarDocumentosAsync(int cantidad)
    {
        await ConDbAsync(async db =>
        {
            var usuario = await db.Users.Select(x => x.Id).FirstAsync();
            db.Facturas.AddRange(Enumerable.Range(1, cantidad).Select(i => new Factura
            {
                NumeroInterno = $"QA-DOC-{i:D5}", ENCF = $"E320000{i:D6}", FechaEmision = Hoy,
                TipoComprobante = TipoComprobante.Consumo, Estado = EstadoFactura.Confirmada,
                UsuarioId = usuario, Subtotal = 1.00m, Total = 1.00m, RazonSocialComprador = "Contraparte sintética"
            }));
            await db.SaveChangesAsync();
        });
    }
    private Task<string> EstadoAsync() => LeerDbAsync(async db => JsonSerializer.Serialize(new
    {
        Facturas = await db.Facturas.AsNoTracking().OrderBy(x => x.Id).Select(x => new { x.Id, x.ENCF, x.Total, x.Estado }).ToListAsync(),
        Rangos = await db.RangosComprobantesElectronicos.AsNoTracking().OrderBy(x => x.Id).Select(x => new { x.Id, x.ProximaSecuencia }).ToListAsync(),
        Productos = await db.Productos.AsNoTracking().OrderBy(x => x.Id).Select(x => new { x.Id, x.Existencia, x.TasaItbis, x.Precio }).ToListAsync(),
        Movimientos = await db.MovimientosInventario.CountAsync(), Detalles = await db.FacturaDetalles.CountAsync()
    }));
    private static XDocument Hoja(byte[] bytes, int numero)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes));
        using var s = zip.GetEntry($"xl/worksheets/sheet{numero}.xml")!.Open(); return XDocument.Load(s);
    }
    private static string Valor(XDocument hoja, string celda) =>
        hoja.Descendants(Ns + "c").Single(x => (string?)x.Attribute("r") == celda).Value;
    private static Dictionary<string, string> Resumen(byte[] bytes) => Hoja(bytes, 2).Descendants(Ns + "row").Skip(2)
        .ToDictionary(r => r.Elements(Ns + "c").First().Value, r => r.Elements(Ns + "c").Last().Value);
    private static void Guardar(string nombre, byte[] contenido)
    {
        var carpeta = Environment.GetEnvironmentVariable("NEXOFEL_CIERRE_EVIDENCIAS");
        if (string.IsNullOrWhiteSpace(carpeta)) return;
        Directory.CreateDirectory(carpeta); File.WriteAllBytes(Path.Combine(carpeta, nombre), contenido);
    }
}
