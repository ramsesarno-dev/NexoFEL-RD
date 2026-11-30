using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.Reportes;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

namespace NexoFELRD.Web.Controllers;

[Authorize(Roles = "Administrador")]
public class ReportesController : Controller
{
    private const int LimiteDocumentosTabla = 200;
    private readonly ApplicationDbContext _context;

    public ReportesController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        DateTime? desde,
        DateTime? hasta,
        TipoComprobante? tipoSeleccionado,
        bool incluirAnuladas = false)
        => View(await ConstruirReporteAsync(desde, hasta, tipoSeleccionado, incluirAnuladas));

    [HttpGet]
    public Task<IActionResult> Excel(DateTime? desde, DateTime? hasta,
        TipoComprobante? tipoSeleccionado, bool incluirAnuladas = false) =>
        ExportarAsync(false, desde, hasta, tipoSeleccionado, incluirAnuladas);

    [HttpGet]
    public Task<IActionResult> Pdf(DateTime? desde, DateTime? hasta,
        TipoComprobante? tipoSeleccionado, bool incluirAnuladas = false) =>
        ExportarAsync(true, desde, hasta, tipoSeleccionado, incluirAnuladas);

    private async Task<IActionResult> ExportarAsync(bool pdf, DateTime? desde, DateTime? hasta,
        TipoComprobante? tipoSeleccionado, bool incluirAnuladas)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        // Una descarga nunca amplía silenciosamente un filtro mal escrito.
        if (!ModelState.IsValid || (desde.HasValue && hasta.HasValue && hasta.Value.Date < desde.Value.Date) ||
            (tipoSeleccionado.HasValue && !Enum.IsDefined(tipoSeleccionado.Value)))
            return BadRequest("Los filtros no son válidos. Revisa las fechas y el tipo de comprobante.");

        var hoy = ReglasComprobantesEspeciales.Hoy;
        var inicio = desde?.Date ?? new DateTime(hoy.Year, hoy.Month, 1);
        var fin = hasta?.Date ?? hoy;
        if (fin < inicio) return BadRequest("La fecha hasta no puede ser anterior a desde.");
        var finExclusivo = fin == DateTime.MaxValue.Date ? DateTime.MaxValue : fin.AddDays(1);
        var consulta = _context.Facturas.AsNoTracking()
            .Where(x => x.FechaEmision >= inicio && x.FechaEmision < finExclusivo);
        if (tipoSeleccionado.HasValue) consulta = consulta.Where(x => x.TipoComprobante == tipoSeleccionado.Value);
        if (await consulta.CountAsync(HttpContext.RequestAborted) > ServicioExportacionReportes.LimiteDocumentos)
            return UnprocessableEntity("El período supera 5000 documentos. Reduce el rango de fechas o filtra por tipo; no se descargó un reporte parcial.");

        var modelo = await ConstruirReporteAsync(inicio, fin, tipoSeleccionado, incluirAnuladas, completo: true);
        if (modelo.Documentos.Count > ServicioExportacionReportes.LimiteDocumentos)
            return UnprocessableEntity("El período cambió y supera 5000 documentos. Reduce los filtros y vuelve a descargar.");
        var contenido = pdf ? ServicioExportacionReportes.Pdf(modelo) : ServicioExportacionReportes.Excel(modelo);
        return File(contenido, pdf ? "application/pdf" : ServicioExportacionReportes.MimeExcel,
            $"nexofel-reporte-{inicio:yyyyMMdd}-{fin:yyyyMMdd}.{(pdf ? "pdf" : "xlsx")}");
    }

    private async Task<ReporteIndexViewModel> ConstruirReporteAsync(
        DateTime? desde, DateTime? hasta, TipoComprobante? tipoSeleccionado,
        bool incluirAnuladas, bool completo = false)
    {
        var zonaDominicana =
            TimeZoneInfo.FindSystemTimeZoneById("America/Santo_Domingo");

        var hoy = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow, zonaDominicana).Date;

        var inicio = desde?.Date ?? new DateTime(hoy.Year, hoy.Month, 1);
        var fin = hasta?.Date ?? hoy;

        if (fin < inicio)
        {
            (inicio, fin) = (fin, inicio);

            ModelState.AddModelError(
                string.Empty,
                "Las fechas estaban invertidas y fueron ordenadas automáticamente.");
        }

        if (tipoSeleccionado.HasValue &&
            !Enum.IsDefined(typeof(TipoComprobante), tipoSeleccionado.Value))
        {
            ModelState.AddModelError(
                nameof(tipoSeleccionado),
                "El tipo de comprobante seleccionado no es válido.");

            tipoSeleccionado = null;
        }

        var finExclusivo = fin == DateTime.MaxValue.Date
            ? DateTime.MaxValue
            : fin.AddDays(1);

        var consulta = _context.Facturas
            .AsNoTracking()
            .Where(factura =>
                factura.FechaEmision >= inicio &&
                factura.FechaEmision < finExclusivo);

        if (tipoSeleccionado.HasValue)
        {
            consulta = consulta.Where(factura =>
                factura.TipoComprobante == tipoSeleccionado.Value);
        }

        // La nota de anulación se busca en todo el historial.
        // La factura conserva su fecha comercial original.
        var idsConEfectoFiscal = consulta
            .ConEfectoFiscal()
            .Select(factura => factura.Id);

        var documentos = await consulta
            .OrderByDescending(factura => factura.FechaEmision)
            .ThenByDescending(factura => factura.Id)
            .Select(factura => new ReporteDocumentoViewModel
            {
                Id = factura.Id,
                MonedaOriginal = factura.Moneda,
                TasaCambioDop = factura.TasaCambioDop,
                TotalMonedaOriginal = factura.TotalMoneda,
                NumeroInterno = factura.NumeroInterno,
                ENCF = factura.ENCF,
                FechaEmision = factura.FechaEmision,

                Comprador =
                    factura.RazonSocialComprador ??
                    (factura.Cliente != null
                        ? factura.Cliente.Nombre
                        : null) ??
                    "Consumidor final",

                TipoComprobante = factura.TipoComprobante,

                TipoComprobanteAfectado =
                    factura.FacturaAfectada != null
                        ? factura.FacturaAfectada.TipoComprobante
                        : (TipoComprobante?)null,

                FacturaAfectadaId = factura.FacturaAfectadaId,

                ENCFOriginal =
                    factura.FacturaAfectada != null
                        ? factura.FacturaAfectada.ENCF
                        : null,

                Estado = factura.Estado,

                TieneEfectoFiscal =
                    idsConEfectoFiscal.Contains(factura.Id),

                Subtotal = factura.Subtotal,
                Itbis = factura.Itbis,
                MontoNoFacturable = factura.MontoNoFacturable,
                Total = factura.Total,
                ItbisRetenido = factura.DatosEspeciales != null ? factura.DatosEspeciales.TotalItbisRetenido : 0m,
                IsrRetenido = factura.DatosEspeciales != null ? factura.DatosEspeciales.TotalIsrRetenido : 0m
            })
            .ToListAsync();

        foreach (var documento in documentos)
        {
            documento.MontoFirmado =
                documento.Total *
                ClasificadorComprobanteFiscal.ObtenerSigno(
                    documento.TipoComprobante);
        }

        var documentosDelCalculo = documentos
            .Where(documento => documento.TieneEfectoFiscal)
            .ToList();
        // Las cantidades usan el mismo conjunto ya leído, no comprobantes que
        // aparezcan entre la consulta de importes y la de movimientos.
        var idsDelCalculo = documentosDelCalculo.Select(x => x.Id).ToArray();

        var ventas = documentosDelCalculo
            .Where(documento =>
                ClasificadorComprobanteFiscal.ObtenerCategoria(
                    documento.TipoComprobante,
                    documento.TipoComprobanteAfectado) ==
                CategoriaReporteFiscal.Venta)
            .ToList();

        var resumenDiario = ventas
            .GroupBy(documento => documento.FechaEmision.Date)
            .OrderBy(grupo => grupo.Key)
            .Select(grupo => new ReporteDiarioViewModel
            {
                Fecha = grupo.Key,

                FacturacionBruta = grupo
                    .Where(documento =>
                        ClasificadorComprobanteFiscal.EsDocumentoBaseVenta(
                            documento.TipoComprobante))
                    .Sum(documento => documento.Total),

                NotasDebito = grupo
                    .Where(documento =>
                        documento.TipoComprobante ==
                        TipoComprobante.NotaDebito)
                    .Sum(documento => documento.Total),

                NotasCredito = grupo
                    .Where(documento =>
                        documento.TipoComprobante ==
                        TipoComprobante.NotaCredito)
                    .Sum(documento => documento.Total),

                VentasNetas = grupo.Sum(documento =>
                    documento.MontoFirmado)
            })
            .ToList();

        var resumenPorTipo = documentosDelCalculo
            .GroupBy(documento => new
            {
                documento.TipoComprobante,

                Categoria =
                    ClasificadorComprobanteFiscal.ObtenerCategoria(
                        documento.TipoComprobante,
                        documento.TipoComprobanteAfectado)
            })
            .OrderBy(grupo => (int)grupo.Key.TipoComprobante)
            .Select(grupo => new ReporteTipoComprobanteViewModel
            {
                TipoComprobante = grupo.Key.TipoComprobante,

                Codigo =
                    ClasificadorComprobanteFiscal.ObtenerCodigo(
                        grupo.Key.TipoComprobante),

                Nombre =
                    ClasificadorComprobanteFiscal.ObtenerNombre(
                        grupo.Key.TipoComprobante),

                Categoria =
                    ClasificadorComprobanteFiscal.ObtenerNombreCategoria(
                        grupo.Key.Categoria),

                Cantidad = grupo.Count(),

                Monto = grupo.Sum(documento =>
                    documento.MontoFirmado)
            })
            .ToList();

        var tiposBaseVenta = Enum.GetValues<TipoComprobante>()
            .Where(ClasificadorComprobanteFiscal.EsDocumentoBaseVenta)
            .ToArray();

        var cantidadesFacturadas = await _context.FacturaDetalles
            .AsNoTracking()
            .Where(detalle =>
                idsDelCalculo.Contains(detalle.FacturaId) &&
                tiposBaseVenta.Contains(
                    detalle.Factura.TipoComprobante))
            .Select(detalle => new ReporteProductoViewModel
            {
                ProductoId = detalle.ProductoId,
                Codigo = detalle.CodigoProducto,
                Nombre = detalle.NombreItem,
                CantidadFacturada = detalle.Cantidad
            })
            .ToListAsync();

        // Solo cuentan reintegros registrados en inventario.
        // Las correcciones de texto no generan cantidades devueltas.
        var cantidadesReintegradas = await _context.MovimientosInventario
            .AsNoTracking()
            .ReintegrosDeNotasCredito()
            .Where(movimiento =>
                movimiento.FacturaId.HasValue &&
                idsDelCalculo.Contains(
                    movimiento.FacturaId.Value) &&
                (
                    movimiento.Factura!.FacturaAfectada == null ||
                    tiposBaseVenta.Contains(
                        movimiento.Factura.FacturaAfectada.TipoComprobante)
                ))
            .Select(movimiento => new ReporteProductoViewModel
            {
                ProductoId = movimiento.ProductoId,
                Codigo = movimiento.Producto.Codigo,
                Nombre = movimiento.Producto.Nombre,
                CantidadDevuelta = movimiento.Cantidad
            })
            .ToListAsync();

        var productos = cantidadesFacturadas
            .Concat(cantidadesReintegradas)
            .GroupBy(producto => producto.ProductoId)
            .Select(grupo => new ReporteProductoViewModel
            {
                ProductoId = grupo.Key,
                Codigo = grupo.First().Codigo,
                Nombre = grupo.First().Nombre,

                CantidadFacturada = grupo.Sum(producto =>
                    producto.CantidadFacturada),

                CantidadDevuelta = grupo.Sum(producto =>
                    producto.CantidadDevuelta),

                CantidadNeta = grupo.Sum(producto =>
                    producto.CantidadFacturada -
                    producto.CantidadDevuelta)
            })
            .OrderByDescending(producto =>
                producto.CantidadFacturada +
                producto.CantidadDevuelta)
            .ThenBy(producto => producto.Codigo)
            .ToList();

        var documentosParaTabla = documentos
            .Where(documento =>
                incluirAnuladas ||
                documento.Estado != EstadoFactura.Anulada ||
                documento.RevertidaPorNotaCredito)
            .ToList();

        var comprasYGastos = documentosDelCalculo.Where(documento =>
            ClasificadorComprobanteFiscal.ObtenerCategoria(documento.TipoComprobante, documento.TipoComprobanteAfectado)
                is CategoriaReporteFiscal.Compra or CategoriaReporteFiscal.Gasto or CategoriaReporteFiscal.PagoExterior).ToList();
        var pagosPeriodoConsulta = _context.PagosComprobantes.AsNoTracking()
            .Where(p => p.AnuladoUtc == null && p.FechaPago >= inicio && p.FechaPago < finExclusivo);
        if (tipoSeleccionado.HasValue) pagosPeriodoConsulta = pagosPeriodoConsulta.Where(p => p.Factura.TipoComprobante == tipoSeleccionado.Value);
        var pagosPeriodo = await pagosPeriodoConsulta.Select(p => new { p.BrutoDop, p.NetoDop, p.ItbisRetenidoDop, p.IsrRetenidoDop }).ToListAsync();
        var modelo = new ReporteIndexViewModel
        {
            BrutoPagadoPeriodo = pagosPeriodo.Sum(p => p.BrutoDop),
            NetoPagadoPeriodo = pagosPeriodo.Sum(p => p.NetoDop),
            ItbisPracticadoPeriodo = pagosPeriodo.Sum(p => p.ItbisRetenidoDop),
            IsrPracticadoPeriodo = pagosPeriodo.Sum(p => p.IsrRetenidoDop),
            Desde = inicio,
            Hasta = fin,
            TipoSeleccionado = tipoSeleccionado,
            IncluirAnuladas = incluirAnuladas,

            FacturacionBruta = ventas
                .Where(documento =>
                    ClasificadorComprobanteFiscal.EsDocumentoBaseVenta(
                        documento.TipoComprobante))
                .Sum(documento => documento.Total),

            NotasDebito = ventas
                .Where(documento =>
                    documento.TipoComprobante ==
                    TipoComprobante.NotaDebito)
                .Sum(documento => documento.Total),

            NotasCredito = ventas
                .Where(documento =>
                    documento.TipoComprobante ==
                    TipoComprobante.NotaCredito)
                .Sum(documento => documento.Total),

            VentasNetas = ventas.Sum(documento =>
                documento.MontoFirmado),

            ItbisNeto = ventas.Sum(documento =>
                documento.Itbis *
                ClasificadorComprobanteFiscal.ObtenerSigno(
                    documento.TipoComprobante)),

            MontoNoFacturableNeto = ventas.Sum(documento =>
                documento.MontoNoFacturable *
                ClasificadorComprobanteFiscal.ObtenerSigno(
                    documento.TipoComprobante)),

            ComprasYGastosNetos = documentosDelCalculo
                .Where(documento =>
                    ClasificadorComprobanteFiscal.ObtenerCategoria(
                        documento.TipoComprobante,
                        documento.TipoComprobanteAfectado) is
                    CategoriaReporteFiscal.Compra or
                    CategoriaReporteFiscal.Gasto or
                    CategoriaReporteFiscal.PagoExterior)
                .Sum(documento => documento.MontoFirmado),

            ItbisRetenidoNeto = comprasYGastos.Sum(x => x.ItbisRetenido * ClasificadorComprobanteFiscal.ObtenerSigno(x.TipoComprobante)),
            IsrRetenidoNeto = comprasYGastos.Sum(x => x.IsrRetenido * ClasificadorComprobanteFiscal.ObtenerSigno(x.TipoComprobante)),
            NetoPagarComprasYGastos = comprasYGastos.Sum(x => (x.Total - x.ItbisRetenido - x.IsrRetenido) *
                ClasificadorComprobanteFiscal.ObtenerSigno(x.TipoComprobante)),

            CantidadDocumentos = documentosDelCalculo.Count,
            CantidadDocumentosVenta = ventas.Count,

            CantidadAnulados = documentos.Count(documento =>
                documento.Estado == EstadoFactura.Anulada),

            CantidadRevertidos = documentos.Count(documento =>
                documento.RevertidaPorNotaCredito),

            CantidadBorradores = documentos.Count(documento =>
                documento.Estado == EstadoFactura.Borrador),

            TotalResultados = documentosParaTabla.Count,

            ResultadosLimitados =
                documentosParaTabla.Count > LimiteDocumentosTabla,

            Documentos = documentosParaTabla
                .Take(completo ? int.MaxValue : LimiteDocumentosTabla)
                .ToList(),

            ResumenPorTipo = resumenPorTipo,
            ResumenDiario = resumenDiario,
            Productos = completo ? productos : productos.Take(5).ToList()
        };

        return modelo;
    }
}
