using NexoFELRD.IntegrationTests.Infraestructura;
using NexoFELRD.Web.Models;

namespace NexoFELRD.IntegrationTests;

public class FechasComprobantesEspecialesTests : PruebaComprobanteEspecial
{
    // El instante se mantiene en el pasado para cumplir las validaciones reales
    // sin cambiar el reloj del proceso, del sistema operativo ni de la aplicación.
    private DateTime _instanteUtc = DateTime.UtcNow.Date.AddDays(-2).AddHours(12);

    protected override DateTime Hoy => TimeZoneInfo.ConvertTimeFromUtc(
        _instanteUtc,
        TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo")).Date;

    [Theory]
    [InlineData(TipoComprobante.RegimenesEspeciales, 2, -1)]
    [InlineData(TipoComprobante.Exportaciones, 2, -1)]
    [InlineData(TipoComprobante.RegimenesEspeciales, 12, 0)]
    [InlineData(TipoComprobante.Exportaciones, 12, 0)]
    public async Task NotaYReporteUsanFechaDelEscenarioAunqueUtcTengaOtroDia(
        TipoComprobante tipo, int horaUtc, int desplazamientoDia)
    {
        _instanteUtc = DateTime.UtcNow.Date.AddDays(-2).AddHours(horaUtc);
        var fechaEsperada = _instanteUtc.Date.AddDays(desplazamientoDia);
        Assert.Equal(fechaEsperada, Hoy);

        var datos = await DatosEspecialAsync(tipo);
        using var emision = await EmitirEspecialAsync(tipo, datos);
        Correcta(emision);
        var original = await DocumentoEspecialAsync(tipo);
        Assert.Equal(fechaEsperada, original.FechaEmision);
        Assert.Equal(54m, original.Total);

        // Comprueba el ayudante compartido, no una fecha escrita por el test
        // en el formulario: la fecha automática debe respetar el escenario.
        var formulario = DatosCredito(original, 1, true);
        Assert.Equal(fechaEsperada.ToString("yyyy-MM-dd"), formulario["FechaEmision"]);
        using var credito = await AcreditarAsync(original, 1, true);
        Correcta(credito);
        var nota = await UltimaNotaAsync();
        Assert.Equal(fechaEsperada, nota.FechaEmision);
        Assert.Equal(27m, nota.Total);

        // El reporte sin fechas explícitas también utiliza el mismo Hoy virtual.
        var reporte = await ReporteAsync();
        Assert.Equal(27m, Dinero(reporte.QuerySelector(".report-net-card h2")));
    }

    [Fact]
    public async Task FechaExplicitaDeNotaSeConservaYSeReportaEnSuPropioPeriodo()
    {
        _instanteUtc = DateTime.UtcNow.Date.AddDays(-3).AddHours(2);
        var fechaOriginal = Hoy;
        var fechaExplicita = fechaOriginal.AddDays(1);
        var datos = await DatosEspecialAsync(TipoComprobante.Exportaciones);
        using var emision = await EmitirEspecialAsync(TipoComprobante.Exportaciones, datos);
        Correcta(emision);
        var original = await DocumentoEspecialAsync(TipoComprobante.Exportaciones);

        var formulario = DatosCredito(original, 1, true, fecha: fechaExplicita);
        Assert.Equal(fechaExplicita.ToString("yyyy-MM-dd"), formulario["FechaEmision"]);
        using var credito = await AcreditarAsync(original, 1, true, fecha: fechaExplicita);
        Correcta(credito);
        Assert.Equal(fechaExplicita, (await UltimaNotaAsync()).FechaEmision);

        var reporteOriginal = await ReporteAsync(fechaOriginal, fechaOriginal);
        var reporteNota = await ReporteAsync(fechaExplicita, fechaExplicita);
        Assert.Equal(54m, Dinero(reporteOriginal.QuerySelector(".report-net-card h2")));
        Assert.Equal(-27m, Dinero(reporteNota.QuerySelector(".report-net-card h2")));
    }
}
