using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NexoFELRD.Web.Models;
using NexoFELRD.IntegrationTests.Infraestructura;
using UglyToad.PdfPig;

namespace NexoFELRD.IntegrationTests;

public class EspecialesTransversalesTests : PruebaComprobanteEspecial
{
    [Fact]
    public async Task LaMigracionAditivaConservaUnaVentaAnteriorYAgregaRetencionesEnCero()
    {
        var anterior = await VentaConfirmadaAsync(2);
        await ConDbAsync(async db =>
        {
            // Solo esta base aleatoria creada por la fixture. No existen datos del módulo nuevo.
            Assert.Equal(0, await db.Set<DatosComprobanteEspecial>().CountAsync());
            Assert.All(await db.FacturaDetalles.ToListAsync(), x =>
            {
                Assert.Equal(0m, x.MontoIsrRetenido); Assert.Equal(0m, x.MontoItbisRetenido);
                Assert.Equal(0m, x.TasaIsrRetencion); Assert.Null(x.ConceptoRetencion);
            });
            db.ChangeTracker.Clear();
            var migrador = db.GetService<IMigrator>();
            await migrador.MigrateAsync("20261121212033_ProtegerEmisionIdempotente");
            // Desde el esquema anterior se aplica exclusivamente la ampliación nueva.
            await migrador.MigrateAsync();
        });
        var despues = await LeerDbAsync(db => db.Facturas.AsNoTracking().Include(x => x.Detalles).SingleAsync());
        Assert.Equal(anterior.Id, despues.Id); Assert.Equal(anterior.ENCF, despues.ENCF);
        Assert.Equal(anterior.Total, despues.Total); Assert.Equal(anterior.Itbis, despues.Itbis);
        Assert.Null(despues.DatosEspeciales); Assert.Equal(0m, despues.Detalles.Single().MontoIsrRetenido);
        Assert.Equal(18m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras, "2026-06-30", "2", "20.00")]
    [InlineData(TipoComprobante.Compras, "2026-07-01", "2", "30.00")]
    [InlineData(TipoComprobante.PagosExterior, "2026-06-30", "6", "54.00")]
    [InlineData(TipoComprobante.PagosExterior, "2026-07-01", "6", "30.00")]
    public async Task FechaDeEmisionDeterminaLaVersionDeLaRetencion(
        TipoComprobante tipo, string fecha, string concepto, string retencion)
    {
        var datos = await DatosEspecialAsync(tipo, true); datos["FechaEmision"] = fecha;
        datos["Detalles[0].ConceptoRetencion"] = concepto;
        using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        Assert.Equal(decimal.Parse(retencion, System.Globalization.CultureInfo.InvariantCulture), f.DatosEspeciales!.TotalIsrRetenido);
        using var nota = await AcreditarAsync(f, 1, false); Correcta(nota);
        Assert.Equal(f.DatosEspeciales.TotalIsrRetenido / 2m, (await UltimaNotaAsync()).DatosEspeciales!.TotalIsrRetenido);
    }

    [Fact]
    public async Task TresCreditosPequenosConservanBaseItbisYRetencionHistoricos()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Compras, true);
        datos["Detalles[0].Cantidad"] = "3"; datos["Detalles[0].PrecioUnitario"] = "0.05";
        using var r = await EmitirEspecialAsync(TipoComprobante.Compras, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(TipoComprobante.Compras);
        for (var i = 0; i < 3; i++) { using var nota = await AcreditarAsync(f, 1, false); Correcta(nota); }
        var notas = await LeerDbAsync(db => db.Facturas.AsNoTracking().Where(x => x.TipoComprobante == TipoComprobante.NotaCredito).ToListAsync());
        Assert.Equal(f.Total, notas.Sum(x => x.Total)); Assert.Equal(f.Subtotal, notas.Sum(x => x.Subtotal));
        Assert.Equal(f.Itbis, notas.Sum(x => x.DatosEspeciales!.TotalItbisRetenido));
        Assert.Equal(f.DatosEspeciales!.TotalIsrRetenido, notas.Sum(x => x.DatosEspeciales!.TotalIsrRetenido));
        Assert.All(notas, n => Assert.True(n.DatosEspeciales!.MontoNetoPagar >= 0));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task AmbosRolesPuedenEmitirConSuFormularioYLaSecuenciaEsIndependiente(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        using var r = await EmitirEspecialAsync(tipo, datos, Facturador); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        Assert.Equal($"E{(int)tipo}0000000001", f.ENCF); Assert.NotNull(f.ClaveOperacion); Assert.NotNull(f.HuellaSolicitud);
        Assert.Equal(2L, await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante == tipo).Select(x => x.ProximaSecuencia).SingleAsync()));
        Assert.All(await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante != tipo).ToListAsync()),
            x => Assert.Equal(1L, x.ProximaSecuencia));
        using var anonimo = await Anonimo.GetAsync($"/Comprobantes/E{(int)tipo}");
        Assert.Equal(HttpStatusCode.Redirect, anonimo.StatusCode);
        Assert.Contains("Login", anonimo.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task ReenvioSecuencialYAlteracionDeFormularioNoDuplican(TipoComprobante tipo)
    {
        var valores = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        var datos = await PrepararFormularioAsync(Administrador, $"/Comprobantes/E{(int)tipo}", valores);
        using var uno = await Administrador.PostAsync($"/Comprobantes/E{(int)tipo}", new FormUrlEncodedContent(datos)); Correcta(uno);
        using var dos = await Administrador.PostAsync($"/Comprobantes/E{(int)tipo}", new FormUrlEncodedContent(datos)); Correcta(dos);
        Assert.Equal(uno.Headers.Location, dos.Headers.Location);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        datos["MotivoOperacion"] = "Otra operación simulada";
        using var distinto = await Administrador.PostAsync($"/Comprobantes/E{(int)tipo}", new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.Conflict, distinto.StatusCode);
        Assert.Equal(2L, await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante == tipo).Select(x => x.ProximaSecuencia).SingleAsync()));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task SinCsrfOConTokenDeOtroUsuarioNoEmite(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        var admin = await PrepararFormularioAsync(Administrador, $"/Comprobantes/E{(int)tipo}", datos);
        var sinCsrf = new Dictionary<string, string>(admin); sinCsrf.Remove("__RequestVerificationToken");
        using var uno = await Administrador.PostAsync($"/Comprobantes/E{(int)tipo}", new FormUrlEncodedContent(sinCsrf));
        Assert.Equal(HttpStatusCode.BadRequest, uno.StatusCode);
        var otro = await PrepararFormularioAsync(Facturador, $"/Comprobantes/E{(int)tipo}", datos);
        otro["TokenOperacion"] = admin["TokenOperacion"];
        using var dos = await Facturador.PostAsync($"/Comprobantes/E{(int)tipo}", new FormUrlEncodedContent(otro));
        Assert.Equal(HttpStatusCode.BadRequest, dos.StatusCode);
        await SinEmisionAsync(tipo);
    }

    [Theory]
    [InlineData(TipoComprobante.Compras, "cantidad")]
    [InlineData(TipoComprobante.GastosMenores, "producto")]
    [InlineData(TipoComprobante.RegimenesEspeciales, "cantidad")]
    [InlineData(TipoComprobante.Exportaciones, "cantidad")]
    [InlineData(TipoComprobante.PagosExterior, "fecha")]
    public async Task DatosInvalidosNoDejanEfectosParciales(TipoComprobante tipo, string caso)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        if (caso == "cantidad") datos["Detalles[0].Cantidad"] = "-1";
        if (caso == "producto") datos["Detalles[0].ProductoId"] = "999999";
        if (caso == "fecha") datos["FechaEmision"] = Hoy.AddDays(1).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(tipo, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(tipo);
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task RangoInactivoAgotadoFuturoOVencidoNoSeSustituyePorOtroTipo(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        foreach (var caso in new[] { "inactivo", "agotado", "futuro", "vencido" })
        {
            await ConDbAsync(async db =>
            {
                var r = await db.RangosComprobantesElectronicos.SingleAsync(x => x.TipoComprobante == tipo);
                r.Activo = caso != "inactivo"; r.ProximaSecuencia = caso == "agotado" ? 1001 : 1;
                r.FechaAutorizacion = caso == "futuro" ? Hoy.AddDays(1) : Hoy.AddYears(-1);
                r.FechaVencimiento = caso == "vencido" ? Hoy.AddDays(-1) : Hoy.AddYears(1);
                await db.SaveChangesAsync();
            });
            using var respuesta = await EmitirEspecialAsync(tipo, datos);
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            await SinEmisionAsync(tipo, caso == "agotado" ? 1001 : 1);
        }
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task UltimaSecuenciaSeConsumeUnaSolaVezYAgotaElRango(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        await ConDbAsync(async db =>
        {
            var rango = await db.RangosComprobantesElectronicos.SingleAsync(x => x.TipoComprobante == tipo);
            rango.ProximaSecuencia = 1000; await db.SaveChangesAsync();
        });
        using var uno = await EmitirEspecialAsync(tipo, datos); Correcta(uno);
        Assert.Equal($"E{(int)tipo}0000001000", (await DocumentoEspecialAsync(tipo)).ENCF);
        using var dos = await EmitirEspecialAsync(tipo, datos); Assert.Equal(HttpStatusCode.OK, dos.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        var despues = await LeerDbAsync(db => db.RangosComprobantesElectronicos.SingleAsync(x => x.TipoComprobante == tipo));
        Assert.Equal(1001L, despues.ProximaSecuencia); Assert.False(despues.Activo);
    }

    [Theory]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    public async Task DebitoConservaTratamientoFiscalYNoCreaOtraSalida(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo);
        using var uno = await EmitirEspecialAsync(tipo, datos); Correcta(uno);
        var f = await DocumentoEspecialAsync(tipo);
        using var nota = await EnviarFormularioAsync(Administrador, $"/Facturas/CrearNotaDebito/{f.Id}", "/Facturas/CrearNotaDebito",
            new Dictionary<string, string>
            {
                ["FacturaAfectadaId"] = f.Id.ToString(), ["FechaEmision"] = Hoy.ToString("yyyy-MM-dd"),
                ["RazonModificacion"] = "Ajuste adicional simulado",
                ["Detalles[0].FacturaDetalleAfectadoId"] = f.Detalles.Single().Id.ToString(),
                ["Detalles[0].Concepto"] = "Cargo de demostración", ["Detalles[0].MontoBase"] = "10"
            });
        Correcta(nota);
        var nd = await DocumentoEspecialAsync(TipoComprobante.NotaDebito);
        Assert.Equal(10m, nd.Total); Assert.Equal(0m, nd.Itbis);
        Assert.Equal(f.DatosEspeciales!.ReferenciaSoporte, nd.DatosEspeciales!.ReferenciaSoporte);
        Assert.Equal(18m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        Assert.Equal(1, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        Assert.Equal(64m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task AnulacionTotalCompensaEnSuCategoriaYRevierteSoloElMovimientoOriginal(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        var mover = tipo is TipoComprobante.Compras or TipoComprobante.RegimenesEspeciales or TipoComprobante.Exportaciones;
        using var credito = await AcreditarAsync(f, 2, mover, CodigoModificacionDgii.AnulacionTotal); Correcta(credito);
        var nota = await UltimaNotaAsync();
        Assert.Equal(f.Total, nota.Total); Assert.Equal(f.DatosEspeciales!.TotalIsrRetenido, nota.DatosEspeciales!.TotalIsrRetenido);
        Assert.Equal(20m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        Assert.Equal(EstadoFactura.Anulada, await LeerDbAsync(db => db.Facturas.Where(x => x.Id == f.Id).Select(x => x.Estado).SingleAsync()));
        Assert.Equal(0m, Dinero((await ReporteAsync()).QuerySelector(".report-net-card h2")));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.GastosMenores)]
    [InlineData(TipoComprobante.RegimenesEspeciales)]
    [InlineData(TipoComprobante.Exportaciones)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task PdfUsaDatosHistoricosYNoModificaInventario(TipoComprobante tipo)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        var destino = Environment.GetEnvironmentVariable("NEXOFEL_TIPOS_EVIDENCIAS");
        if (!string.IsNullOrWhiteSpace(destino))
        {
            using var formulario = await Administrador.GetAsync($"/Comprobantes/E{(int)tipo}");
            var html = await new HtmlParser().ParseDocumentAsync(await formulario.Content.ReadAsStringAsync());
            foreach (var entrada in html.QuerySelectorAll("input[name='TokenOperacion'],input[name='__RequestVerificationToken']"))
                entrada.SetAttribute("value", "FORMULARIO-SINTETICO-SIN-TOKEN");
            Directory.CreateDirectory(destino);
            await File.WriteAllTextAsync(Path.Combine(destino, $"E{(int)tipo}_formulario_sanitizado.html"),
                html.DocumentElement.OuterHtml);
        }
        using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        var existencia = await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync());
        await ConDbAsync(async db =>
        {
            var p = await db.Productos.SingleAsync(); p.Nombre = "NOMBRE VIVO QUE NO DEBE APARECER"; p.Precio = 999;
            if (f.ClienteId.HasValue) (await db.Clientes.FindAsync(f.ClienteId))!.Nombre = "NOMBRE CLIENTE MODIFICADO";
            await db.SaveChangesAsync();
        });
        using var descarga = await Administrador.GetAsync($"/Facturas/DescargarPdf/{f.Id}");
        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode); Assert.Equal("application/pdf", descarga.Content.Headers.ContentType?.MediaType);
        var bytes = await descarga.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(bytes);
        Assert.Single(pdf.GetPages()); // Estos ejemplos sintéticos de una línea deben conservar QR y totales en una página.
        var texto = string.Join(" ", pdf.GetPages().SelectMany(x => x.GetWords()).Select(x => x.Text));
        Assert.Contains(f.ENCF!, texto); Assert.Contains("Producto simulado", texto);
        Assert.DoesNotContain("NOMBRE VIVO", texto); Assert.DoesNotContain("NOMBRE CLIENTE MODIFICADO", texto);
        Assert.Contains("no verifica ni certifica", texto);
        Assert.Equal(existencia, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        if (!string.IsNullOrWhiteSpace(destino))
        {
            Directory.CreateDirectory(destino);
            await File.WriteAllBytesAsync(Path.Combine(destino, $"E{(int)tipo}_ejemplo_sintetico.pdf"), bytes);
        }
    }

    [Fact]
    public async Task NoSePuedeCambiarLaRutaDeUnFormularioAntesNiDespuesDeEmitir()
    {
        var valores = await DatosEspecialAsync(TipoComprobante.Compras);
        var datos = await PrepararFormularioAsync(Administrador, "/Comprobantes/E41", valores);
        using var primero = await Administrador.PostAsync("/Comprobantes/E43", new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.BadRequest, primero.StatusCode); await SinEmisionAsync(TipoComprobante.Compras);
        using var correcto = await Administrador.PostAsync("/Comprobantes/E41", new FormUrlEncodedContent(datos)); Correcta(correcto);
        using var segundo = await Administrador.PostAsync("/Comprobantes/E43", new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.BadRequest, segundo.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
    }

    [Fact]
    public async Task ReenvioSimultaneoComparteUnaSolaFactura()
    {
        var valores = await DatosEspecialAsync(TipoComprobante.Compras);
        var datos = await PrepararFormularioAsync(Administrador, "/Comprobantes/E41", valores);
        var respuestas = await Task.WhenAll(
            Administrador.PostAsync("/Comprobantes/E41", new FormUrlEncodedContent(datos)),
            Administrador.PostAsync("/Comprobantes/E41", new FormUrlEncodedContent(datos)));
        try
        {
            Assert.All(respuestas, Correcta); Assert.Equal(respuestas[0].Headers.Location, respuestas[1].Headers.Location);
            Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
            Assert.Equal(22m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
        }
        finally { foreach (var r in respuestas) r.Dispose(); }
    }

    [Fact]
    public async Task DosTiposDeVentaCompartenElMismoControlDeExistencias()
    {
        var e44 = await DatosEspecialAsync(TipoComprobante.RegimenesEspeciales);
        var e46 = await DatosEspecialAsync(TipoComprobante.Exportaciones);
        e44["Detalles[0].Cantidad"] = "15"; e46["Detalles[0].Cantidad"] = "15";
        var uno = await PrepararFormularioAsync(Administrador, "/Comprobantes/E44", e44);
        var dos = await PrepararFormularioAsync(Facturador, "/Comprobantes/E46", e46);
        var respuestas = await Task.WhenAll(
            Administrador.PostAsync("/Comprobantes/E44", new FormUrlEncodedContent(uno)),
            Facturador.PostAsync("/Comprobantes/E46", new FormUrlEncodedContent(dos)));
        try
        {
            Assert.Single(respuestas, x => x.StatusCode == HttpStatusCode.Redirect);
            Assert.Single(respuestas, x => x.StatusCode == HttpStatusCode.OK);
            Assert.Equal(5m, await LeerDbAsync(db => db.Productos.Select(x => x.Existencia).SingleAsync()));
            Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        }
        finally { foreach (var r in respuestas) r.Dispose(); }
    }

    [Fact]
    public async Task FalloDuranteSaveChangesRevierteFacturaRangoInventarioYDatosEspeciales()
    {
        var datos = await DatosEspecialAsync(TipoComprobante.Exportaciones);
        await ConDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE [Facturas] ADD CONSTRAINT [CK_QA_FalloEspecial] CHECK ([TipoComprobante] <> 46)"));
        using var r = await EmitirEspecialAsync(TipoComprobante.Exportaciones, datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await SinEmisionAsync(TipoComprobante.Exportaciones);
        Assert.Equal(0, await LeerDbAsync(db => db.Set<DatosComprobanteEspecial>().CountAsync()));
    }

    [Fact]
    public async Task DashboardSumaSoloVentasYReportesSeparanComprasGastosYPagos()
    {
        foreach (var tipo in new[] { TipoComprobante.Compras, TipoComprobante.GastosMenores,
            TipoComprobante.RegimenesEspeciales, TipoComprobante.Exportaciones, TipoComprobante.PagosExterior })
        {
            var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
            using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
            if (tipo is TipoComprobante.Compras or TipoComprobante.GastosMenores or TipoComprobante.PagosExterior)
            {
                var original = await DocumentoEspecialAsync(tipo);
                using var nota = await AcreditarAsync(original, 1, false); Correcta(nota);
            }
        }
        var reporte = await ReporteAsync();
        Assert.Equal(108m, Dinero(reporte.QuerySelector(".report-net-card h2")));
        Assert.Equal(316m, Dinero(reporte.QuerySelector("#resumen-retenciones [data-monto='bruto']")));
        Assert.Equal(16m, Dinero(reporte.QuerySelector("#resumen-retenciones [data-monto='ret-itbis']")));
        Assert.Equal(27m, Dinero(reporte.QuerySelector("#resumen-retenciones [data-monto='ret-isr']")));
        Assert.Equal(273m, Dinero(reporte.QuerySelector("#resumen-retenciones [data-monto='neto']")));
        using var inicio = await Administrador.GetAsync("/");
        var pagina = await new HtmlParser().ParseDocumentAsync(await inicio.Content.ReadAsStringAsync());
        Assert.Equal(108m, Dinero(pagina.QuerySelector(".dashboard-balance-card h2")));
        Assert.Equal("2", pagina.QuerySelector(".dashboard-balance-summary strong")!.TextContent.Trim());
    }
}
