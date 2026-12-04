using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Filters;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

namespace NexoFELRD.Web.Controllers;

[Authorize(Roles = "Administrador,Facturador")]
public sealed class ComprobantesController(
    ApplicationDbContext db, ProteccionEmision proteccion, ServicioEmisionEspecial servicio, ServicioRevisionFiscal revisiones) : Controller
{
    [HttpGet] public IActionResult Index() => View();
    [HttpGet] public Task<IActionResult> E41() => Formulario(TipoComprobante.Compras);
    [HttpGet] public Task<IActionResult> E43() => Formulario(TipoComprobante.GastosMenores);
    [HttpGet] public Task<IActionResult> E44() => Formulario(TipoComprobante.RegimenesEspeciales);
    [HttpGet] public Task<IActionResult> E46() => Formulario(TipoComprobante.Exportaciones);
    [HttpGet] public Task<IActionResult> E47() => Formulario(TipoComprobante.PagosExterior);

    [HttpPost, ValidateAntiForgeryToken, ServiceFilter(typeof(EmisionIdempotenteFilter))]
    public Task<IActionResult> E41(ComprobanteEspecialCrearViewModel modelo) => Emitir(modelo, TipoComprobante.Compras);
    [HttpPost, ValidateAntiForgeryToken, ServiceFilter(typeof(EmisionIdempotenteFilter))]
    public Task<IActionResult> E43(ComprobanteEspecialCrearViewModel modelo) => Emitir(modelo, TipoComprobante.GastosMenores);
    [HttpPost, ValidateAntiForgeryToken, ServiceFilter(typeof(EmisionIdempotenteFilter))]
    public Task<IActionResult> E44(ComprobanteEspecialCrearViewModel modelo) => Emitir(modelo, TipoComprobante.RegimenesEspeciales);
    [HttpPost, ValidateAntiForgeryToken, ServiceFilter(typeof(EmisionIdempotenteFilter))]
    public Task<IActionResult> E46(ComprobanteEspecialCrearViewModel modelo) => Emitir(modelo, TipoComprobante.Exportaciones);
    [HttpPost, ValidateAntiForgeryToken, ServiceFilter(typeof(EmisionIdempotenteFilter))]
    public Task<IActionResult> E47(ComprobanteEspecialCrearViewModel modelo) => Emitir(modelo, TipoComprobante.PagosExterior);

    private async Task<IActionResult> Formulario(TipoComprobante tipo)
    {
        var m = new ComprobanteEspecialCrearViewModel
        {
            TipoComprobante = tipo, FechaEmision = ReglasComprobantesEspeciales.Hoy,
            TokenOperacion = proteccion.CrearToken(User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                ProteccionEmision.FlujoEspecial(tipo)),
            Detalles = [new()]
        };
        await Catalogos(m);
        return View("Crear", m);
    }

    private async Task<IActionResult> Emitir(ComprobanteEspecialCrearViewModel m, TipoComprobante esperado)
    {
        if (m.TipoComprobante != esperado)
            return BadRequest("El tipo enviado no corresponde al formulario especializado.");
        if (ModelState.IsValid)
        {
            var resultado = await servicio.EmitirAsync(m, User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                User.Identity?.Name ?? "Usuario", HttpContext.RequestAborted);
            if (resultado.Factura is not null)
            {
                TempData["Exito"] = $"El comprobante {resultado.Factura.ENCF} fue registrado correctamente.";
                return RedirectToAction("Detalle", "Facturas", new { id = resultado.Factura.Id });
            }
            foreach (var error in resultado.Errores) ModelState.AddModelError(error.Campo, error.Mensaje);
        }
        m.Detalles ??= [];
        await Catalogos(m);
        return View("Crear", m);
    }

    private async Task Catalogos(ComprobanteEspecialCrearViewModel m)
    {
        m.Revisiones = await revisiones.OpcionesAsync(m.TipoComprobante);
        m.Clientes = await db.Clientes.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Nombre)
            .Select(x => new SelectListItem(x.Nombre + " - " + x.IdentificacionFiscal, x.Id.ToString())).ToListAsync();
        m.Productos = await db.Productos.AsNoTracking().Where(x => x.Activo).OrderBy(x => x.Nombre)
            .Select(p => new ProductoFacturaViewModel
            {
                Id = p.Id, Codigo = p.Codigo, Nombre = p.Nombre, Precio = p.Precio,
                TasaItbis = p.TasaItbis, IndicadorFacturacion = p.IndicadorFacturacion,
                IndicadorBienOServicio = p.IndicadorBienOServicio, UnidadMedidaCodigo = p.UnidadMedidaCodigo,
                Existencia = p.Existencia
            }).ToListAsync();
        m.Paises = ReglasComprobantesEspeciales.Paises.OrderBy(x => x.Value)
            .Select(x => new SelectListItem(x.Value + " (" + x.Key + ")", x.Key)).ToList();
    }
}
