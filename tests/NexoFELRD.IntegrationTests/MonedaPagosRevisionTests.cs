using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AngleSharp.Html.Parser;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.IntegrationTests.Infraestructura;
using NexoFELRD.Web.Models;
using UglyToad.PdfPig;

namespace NexoFELRD.IntegrationTests;

public class MonedaPagosRevisionTests : PruebaComprobanteEspecial
{
    private static decimal Importe(string valor) => decimal.Parse(valor, CultureInfo.InvariantCulture);
    private Dictionary<string,string> Pago(int id, decimal bruto) => new()
    {
        ["FacturaId"] = id.ToString(), ["FechaPago"] = Hoy.ToString("yyyy-MM-dd"),
        ["BrutoDop"] = bruto.ToString(CultureInfo.InvariantCulture), ["Referencia"] = "TRANSFERENCIA-QA"
    };

    [Theory]
    [InlineData(TipoComprobante.Compras, "USD", "59")]
    [InlineData(TipoComprobante.Compras, "USD", "60")]
    [InlineData(TipoComprobante.GastosMenores, "EUR", "65.25")]
    [InlineData(TipoComprobante.RegimenesEspeciales, "USD", "60")]
    [InlineData(TipoComprobante.Exportaciones, "EUR", "65.25")]
    [InlineData(TipoComprobante.PagosExterior, "USD", "60")]
    public async Task MonedaEspecialSeGuardaImprimeYNoCambiaCatalogo(TipoComprobante tipo, string moneda, string tasa)
    {
        var datos = await DatosEspecialAsync(tipo, tipo == TipoComprobante.PagosExterior);
        datos["Moneda"] = moneda; datos["TasaCambioDop"] = tasa; datos["ConfirmarMonedaManual"] = "true";
        using var r = await EmitirEspecialAsync(tipo, datos); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        Assert.Equal(moneda, f.Moneda); Assert.Equal(Importe(tasa), f.TasaCambioDop);
        Assert.Equal(tipo is TipoComprobante.RegimenesEspeciales or TipoComprobante.Exportaciones ? 54m : tipo == TipoComprobante.Compras ? 232m : 200m, f.TotalMoneda);
        Assert.Equal(decimal.Round(f.TotalMoneda!.Value * f.TasaCambioDop, 2, MidpointRounding.AwayFromZero), f.Total);
        Assert.Equal(27m, await LeerDbAsync(db => db.Productos.Select(p => p.Precio).SingleAsync()));
        using var pagina = await Administrador.GetAsync($"/Facturas/Detalle/{f.Id}");
        Assert.Equal(HttpStatusCode.OK, pagina.StatusCode); Assert.Contains("moneda-historica", await pagina.Content.ReadAsStringAsync());
        using var pdf = await Administrador.GetAsync($"/Facturas/DescargarPdf/{f.Id}");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode); Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var bytesPdf = await pdf.Content.ReadAsByteArrayAsync();
        using var documentoPdf = PdfDocument.Open(bytesPdf);
        var textoPdf = string.Join(" ", documentoPdf.GetPages().Select(p => p.Text));
        Assert.Contains(moneda, textoPdf); Assert.Contains("Tasa manual", textoPdf);
        if (tipo == TipoComprobante.PagosExterior) Assert.Equal(1, documentoPdf.NumberOfPages);
        var evidencia = Environment.GetEnvironmentVariable("NEXOFEL_FINANZAS_EVIDENCIAS");
        if (!string.IsNullOrEmpty(evidencia))
        {
            Directory.CreateDirectory(evidencia);
            await File.WriteAllBytesAsync(Path.Combine(evidencia, $"comprobante-{(int)tipo}-{moneda}-{tasa}.pdf"), bytesPdf);
            using var formulario = await Administrador.GetAsync($"/Comprobantes/E{(int)tipo}");
            var html = await new HtmlParser().ParseDocumentAsync(await formulario.Content.ReadAsStringAsync());
            var scripts = html.QuerySelectorAll("script:not([src])");
            for (var i = 0; i < scripts.Length; i++)
                await File.WriteAllTextAsync(Path.Combine(evidencia, $"formulario-{(int)tipo}-{i}.js"), scripts[i].TextContent);
        }
        Assert.Equal(f.Total, (await DocumentoEspecialAsync(tipo)).Total);
    }

    [Theory]
    [InlineData("59", "1593")]
    [InlineData("60", "1620")]
    public async Task VentaDeConsumoConvierteEnServidorYNoAceptaTotalesDelNavegador(string tasa, string total)
    {
        var d = DatosVenta(1); d["Moneda"] = "USD"; d["TasaCambioDop"] = tasa; d["ConfirmarMonedaManual"] = "true";
        d["Total"] = "1"; d["TotalMoneda"] = "999";
        using var r = await EnviarFormularioAsync(Administrador, "/Facturas/Crear", "/Facturas/Crear", d); Correcta(r);
        var f = await LeerDbAsync(db => db.Facturas.SingleAsync());
        Assert.Equal(27m, f.TotalMoneda); Assert.Equal(Importe(total), f.Total); Assert.Equal(19m, await LeerDbAsync(db => db.Productos.Select(p => p.Existencia).SingleAsync()));
    }

    [Fact]
    public async Task ConsumoExigeIdentificacionSegunEquivalenteDop()
    {
        await ConDbAsync(async db => { (await db.Productos.SingleAsync()).Precio = 5000; await db.SaveChangesAsync(); });
        var d = DatosVenta(1); d["Moneda"] = "USD"; d["TasaCambioDop"] = "60"; d["ConfirmarMonedaManual"] = "true";
        using var r = await EnviarFormularioAsync(Administrador, "/Facturas/Crear", "/Facturas/Crear", d);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Contains("250,000", await r.Content.ReadAsStringAsync());
        Assert.Equal(0, await LeerDbAsync(db => db.Facturas.CountAsync()));
    }

    [Theory]
    [InlineData("Moneda", "GBP")]
    [InlineData("TasaCambioDop", "0")]
    [InlineData("TasaCambioDop", "-60")]
    [InlineData("TasaCambioDop", "1.0000001")]
    [InlineData("ConfirmarMonedaManual", "false")]
    public async Task ConversionInvalidaNoConsumeSecuenciaNiCreaPago(string campo, string valor)
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        d["Moneda"] = "USD"; d["TasaCambioDop"] = "60"; d["ConfirmarMonedaManual"] = "true"; d[campo] = valor;
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.PagosExterior);
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras)]
    [InlineData(TipoComprobante.PagosExterior)]
    public async Task CreditoDosAbonosSaldanSinReemitirNiMoverStock(TipoComprobante tipo)
    {
        var d = await DatosEspecialAsync(tipo, true); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(30).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(tipo, d); Correcta(r);
        var f = await DocumentoEspecialAsync(tipo);
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        foreach(var monto in new[] { f.Total / 2, f.Total / 2 })
        { using var p = await EnviarFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Registrar", Pago(f.Id, monto)); Correcta(p); }
        var pagos = await LeerDbAsync(db => db.PagosComprobantes.ToListAsync()); Assert.Equal(2, pagos.Count);
        Assert.Equal(f.Total, pagos.Sum(p => p.BrutoDop)); Assert.Equal(f.DatosEspeciales!.TotalIsrRetenido, pagos.Sum(p => p.IsrRetenidoDop));
        Assert.Equal(f.DatosEspeciales.TotalItbisRetenido, pagos.Sum(p => p.ItbisRetenidoDop));
        Assert.Equal(f.DatosEspeciales.MontoNetoPagar, pagos.Sum(p => p.NetoDop));
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync())); Assert.Equal(20m, await LeerDbAsync(db => db.Productos.Select(p => p.Existencia).SingleAsync()));
        Assert.Equal(2L, await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante == tipo).Select(x => x.ProximaSecuencia).SingleAsync()));
        using var cuenta = await Administrador.GetAsync($"/Pagos/Detalle/{f.Id}"); Assert.Contains("Saldada", await cuenta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReenvioIdempotenteDePagoNoDuplicaYNoAceptaDatosDistintos()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(10).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        var datos = await PrepararFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", Pago(f.Id, 50));
        using var uno = await Administrador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(datos)); Correcta(uno);
        using var dos = await Administrador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(datos)); Correcta(dos);
        datos["BrutoDop"] = "60";
        using var tres = await Administrador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(datos));
        Assert.Equal(1, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        Assert.Equal(50m, await LeerDbAsync(db => db.PagosComprobantes.Select(p => p.BrutoDop).SingleAsync()));
    }

    [Fact]
    public async Task PagosConcurrentesNoSuperanElSaldo()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(10).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        var otro = await CrearClienteAutenticadoAsync("Administrador");
        var uno = await PrepararFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", Pago(f.Id, 150));
        var dos = await PrepararFormularioAsync(otro, $"/Pagos/Detalle/{f.Id}", Pago(f.Id, 150));
        var respuestas = await ConcurrenciaTests.EnviarJuntosAsync(
            () => Administrador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(uno)),
            () => otro.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(dos)));
        foreach(var rr in respuestas) rr.Dispose();
        Assert.Equal(1, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        Assert.Equal(150m, await LeerDbAsync(db => db.PagosComprobantes.SumAsync(p => p.BrutoDop)));
    }

    [Theory]
    [InlineData("BrutoDop", "201")]
    [InlineData("BrutoDop", "0")]
    [InlineData("BrutoDop", "1.001")]
    [InlineData("FechaPago", "2024-01-01")]
    [InlineData("FechaPago", "2099-01-01")]
    [InlineData("Referencia", "")]
    public async Task PagoInvalidoNoAlteraComprobante(string campo, string valor)
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(10).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        var datos = Pago(f.Id, 50); datos[campo] = valor;
        using var p = await EnviarFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Registrar", datos);
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync())); Assert.Equal(200m, (await DocumentoEspecialAsync(TipoComprobante.PagosExterior)).Total);
    }

    [Fact]
    public async Task E43SeparaGastoYReembolsoYAnulacionEsAuditada()
    {
        var d = await DatosEspecialAsync(TipoComprobante.GastosMenores);
        using var r = await EmitirEspecialAsync(TipoComprobante.GastosMenores, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.GastosMenores);
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        using var p = await EnviarFormularioAsync(Facturador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Registrar", Pago(f.Id, 75)); Correcta(p);
        var registro = await LeerDbAsync(db => db.PagosComprobantes.SingleAsync()); Assert.Equal(0m, registro.IsrRetenidoDop);
        var valores = new Dictionary<string,string> { ["id"] = registro.Id.ToString(), ["motivo"] = "Registro incorrecto de prueba; no es una devolución bancaria." };
        using var prohibido = await EnviarFormularioAsync(Facturador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Anular", valores);
        Assert.Contains("AccessDenied", prohibido.Headers.Location!.ToString());
        using var anular = await EnviarFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Anular", valores); Correcta(anular);
        var despues = await LeerDbAsync(db => db.PagosComprobantes.SingleAsync()); Assert.NotNull(despues.AnuladoUtc); Assert.NotNull(despues.UsuarioAnulacion);
        Assert.Equal(75m, despues.BrutoDop); Assert.Equal(200m, (await DocumentoEspecialAsync(TipoComprobante.GastosMenores)).Total);
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }

    [Fact]
    public async Task ContadoSeRegistraUnaVezYCreditoPosteriorMuestraSaldoAFavorSinBorrarPagos()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        var datos = await PrepararFormularioAsync(Administrador, "/Comprobantes/E47", d);
        using var r = await Administrador.PostAsync("/Comprobantes/E47", new FormUrlEncodedContent(datos)); Correcta(r);
        using var repetido = await Administrador.PostAsync("/Comprobantes/E47", new FormUrlEncodedContent(datos)); Correcta(repetido);
        var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        Assert.Equal(1, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        using var credito = await AcreditarAsync(f, 1, false); Correcta(credito);
        using var cuenta = await Administrador.GetAsync($"/Pagos/Detalle/{f.Id}"); Assert.Contains("Saldo a favor", await cuenta.Content.ReadAsStringAsync());
        Assert.Equal(200m, await LeerDbAsync(db => db.PagosComprobantes.Select(p => p.BrutoDop).SingleAsync()));
    }

    [Fact]
    public async Task NotaExtranjeraHeredaLaTasaYNoConfiaEnLaEnviadaPorElNavegador()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); d["Moneda"] = "USD"; d["TasaCambioDop"] = "59"; d["ConfirmarMonedaManual"] = "true";
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        var n = DatosCredito(f, 1, false); n["Moneda"] = "EUR"; n["TasaCambioDop"] = "1";
        using var rr = await EnviarFormularioAsync(Administrador, $"/Facturas/CrearNotaCredito/{f.Id}", "/Facturas/CrearNotaCredito", n); Correcta(rr);
        var nota = await UltimaNotaAsync(); Assert.Equal("USD", nota.Moneda); Assert.Equal(59m, nota.TasaCambioDop); Assert.Equal(100m, nota.TotalMoneda); Assert.Equal(5900m, nota.Total);
    }

    [Fact]
    public async Task CasoParticularSinRevisionNoEmiteNiPermiteTasaLibre()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        d["TratamientoParticular"] = "true"; d["ConfirmarSinConvenio"] = "false"; d["Detalles[0].ConceptoRetencion"] = "7"; d["TasaIsrAprobada"] = "0";
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); await SinEmisionAsync(TipoComprobante.PagosExterior);
    }

    [Fact]
    public async Task RevisionConSoporteAprobadaAplicaSoloASuContraparteYSinValidacionOficial()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        var campos = new Dictionary<string,string>
        {
            ["TipoComprobante"] = "47", ["IdentificacionContraparte"] = "DEMO-EXTERIOR", ["NombreContraparte"] = "Entidad extranjera simulada", ["PaisCodigo"] = "US",
            ["Fundamento"] = "Caso sintético de pruebas. Esta tasa no constituye un criterio tributario real.", ["ReferenciaSoporte"] = "QA-SOPORTE-01",
            ["VigenteDesde"] = Hoy.AddDays(-1).ToString("yyyy-MM-dd"), ["VigenteHasta"] = Hoy.AddDays(10).ToString("yyyy-MM-dd"), ["TasaIsrAprobada"] = "10"
        };
        var preparado = await PrepararFormularioAsync(Administrador, "/RevisionesFiscales/Crear", campos);
        using var contenido = new MultipartFormDataContent();
        foreach(var kv in preparado) contenido.Add(new StringContent(kv.Value), kv.Key);
        var archivo = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4\n% Soporte sintético para pruebas, sin valor fiscal\n%%EOF"));
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf"); contenido.Add(archivo, "Soporte", "qa.pdf");
        using var crear = await Administrador.PostAsync("/RevisionesFiscales/Crear", contenido); Correcta(crear);
        var revision = await LeerDbAsync(db => db.RevisionesFiscales.SingleAsync()); Assert.Equal(EstadoRevisionFiscal.Pendiente, revision.Estado); Assert.Equal(64, revision.Sha256Soporte!.Length);
        d["RevisionFiscalId"] = revision.Id.ToString(); d["TratamientoParticular"] = "true"; d["ConfirmarSinConvenio"] = "false"; d["Detalles[0].ConceptoRetencion"] = "7";
        using var pendiente = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Assert.Equal(HttpStatusCode.OK, pendiente.StatusCode);
        var resolver = new Dictionary<string,string> { ["id"] = revision.Id.ToString(), ["aprobar"] = "true", ["motivo"] = "Decisión sintética de QA; no valida residencia, exención ni convenio real." };
        using var aprobar = await EnviarFormularioAsync(Administrador, $"/RevisionesFiscales/Detalle/{revision.Id}", "/RevisionesFiscales/Resolver", resolver); Correcta(aprobar);
        using var emitir = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(emitir);
        var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior); Assert.Equal(20m, f.DatosEspeciales!.TotalIsrRetenido); Assert.Equal(180m, f.DatosEspeciales.MontoNetoPagar);
        Assert.Contains("no consulta oficial", f.RevisionFiscalHistorica); Assert.Equal(revision.Id, f.RevisionFiscalId);
        d["PaisCodigo"] = "CA";
        using var otroPais = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Assert.Equal(HttpStatusCode.OK, otroPais.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Facturas.CountAsync()));
        using var modificar = await EnviarFormularioAsync(Administrador, $"/RevisionesFiscales/Detalle/{revision.Id}", "/RevisionesFiscales/Resolver", resolver);
        Assert.Equal(HttpStatusCode.Conflict, modificar.StatusCode);
    }

    [Fact]
    public async Task AccesosFiscalesYCsrfEstanProtegidos()
    {
        using var visitante = await Anonimo.GetAsync("/Pagos"); Assert.Contains("Login", visitante.Headers.Location!.ToString());
        using var facturador = await Facturador.GetAsync("/RevisionesFiscales"); Assert.Contains("AccessDenied", facturador.Headers.Location!.ToString());
        using var sinCsrf = await Administrador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(Pago(1, 1)));
        Assert.Equal(HttpStatusCode.BadRequest, sinCsrf.StatusCode);
        using var sinCsrfRevision = await Administrador.PostAsync("/RevisionesFiscales/Resolver", new FormUrlEncodedContent(new Dictionary<string,string> { ["id"] = "1", ["aprobar"] = "true" }));
        Assert.Equal(HttpStatusCode.BadRequest, sinCsrfRevision.StatusCode);
    }

    [Fact]
    public async Task ReporteDistingueMesDeEmisionYFechaDePago()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true);
        d["FechaEmision"] = Hoy.AddMonths(-1).ToString("yyyy-MM-dd"); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(20).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        using var p = await EnviarFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Registrar", Pago(f.Id, 100)); Correcta(p);
        var doc = await ReporteAsync(Hoy, Hoy);
        Assert.Equal(73m, decimal.Parse(doc.QuerySelector("#neto-pagado-periodo")!.TextContent.Replace("DOP", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture));
        Assert.Equal(0m, Dinero(doc.QuerySelector(".report-net-card h2")));
        Assert.Equal(Hoy.AddMonths(-1).Date, (await DocumentoEspecialAsync(TipoComprobante.PagosExterior)).FechaEmision);
    }

    [Fact]
    public async Task PagoConTokenDeOtroUsuarioNoSeConfirma()
    {
        var d = await DatosEspecialAsync(TipoComprobante.PagosExterior, true); d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(10).ToString("yyyy-MM-dd");
        using var r = await EmitirEspecialAsync(TipoComprobante.PagosExterior, d); Correcta(r); var f = await DocumentoEspecialAsync(TipoComprobante.PagosExterior);
        var propio = await PrepararFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", Pago(f.Id, 10));
        var ajeno = await PrepararFormularioAsync(Facturador, $"/Pagos/Detalle/{f.Id}", Pago(f.Id, 10));
        ajeno["TokenOperacion"] = propio["TokenOperacion"];
        using var rr = await Facturador.PostAsync("/Pagos/Registrar", new FormUrlEncodedContent(ajeno));
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
    }

    [Theory]
    [InlineData(TipoComprobante.Compras, "2")]
    [InlineData(TipoComprobante.PagosExterior, "6")]
    public async Task PagoQueCruzaCambioDeTasasNoUsaCiegamenteRetencionHistorica(TipoComprobante tipo, string concepto)
    {
        var d = await DatosEspecialAsync(tipo, true);
        d["FechaEmision"] = "2026-06-30"; d["TipoPago"] = "2"; d["FechaLimitePago"] = Hoy.AddDays(20).ToString("yyyy-MM-dd");
        d["Detalles[0].ConceptoRetencion"] = concepto;
        using var r = await EmitirEspecialAsync(tipo, d); Correcta(r); var f = await DocumentoEspecialAsync(tipo);
        using var p = await EnviarFormularioAsync(Administrador, $"/Pagos/Detalle/{f.Id}", "/Pagos/Registrar", Pago(f.Id, 100));
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        using var pantalla = await Administrador.GetAsync($"/Pagos/Detalle/{f.Id}");
        Assert.Contains("01/07/2026", await pantalla.Content.ReadAsStringAsync());
    }
}
