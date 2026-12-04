using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

namespace NexoFELRD.Web.Controllers;

[Authorize(Roles = "Administrador,Facturador")]
public sealed class PagosController(ApplicationDbContext db, ServicioPagosComprobante pagos, ProteccionEmision proteccion, ILogger<PagosController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index() => View(await db.Facturas.AsNoTracking()
        .Where(f => f.TipoComprobante == TipoComprobante.Compras || f.TipoComprobante == TipoComprobante.GastosMenores || f.TipoComprobante == TipoComprobante.PagosExterior)
        .OrderByDescending(f => f.Id).Take(200).ToListAsync(HttpContext.RequestAborted));

    [HttpGet]
    public async Task<IActionResult> Detalle(int id)
    {
        var c = await pagos.CuentaAsync(id, HttpContext.RequestAborted);
        if (c == null) return NotFound();
        c.NuevoPago = new() { FacturaId = id, FechaPago = ReglasComprobantesEspeciales.Hoy,
            TokenOperacion = proteccion.CrearToken(User.FindFirstValue(ClaimTypes.NameIdentifier)!, ServicioPagosComprobante.Flujo, id) };
        Response.Headers.CacheControl = "no-store";
        return View(c);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(PagoCrearViewModel modelo)
    {
        if (!ModelState.IsValid) return BadRequest("Revisa el importe, la fecha, la referencia y el formulario de pago.");
        long? id; string? error;
        try { (id, error) = await pagos.RegistrarAsync(modelo, User.FindFirstValue(ClaimTypes.NameIdentifier)!, HttpContext.RequestAborted); }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        {
            logger.LogWarning(ex, "No se confirmó el pago del comprobante {Id}.", modelo.FacturaId);
            TempData["ErrorPago"] = "No se confirmó el registro del pago. Reintenta con el mismo formulario; no se admite un pago duplicado.";
            return RedirectToAction(nameof(Detalle), new { id = modelo.FacturaId });
        }
        if (error != null)
        {
            TempData["ErrorPago"] = error;
            return RedirectToAction(nameof(Detalle), new { id = modelo.FacturaId });
        }
        TempData["ExitoPago"] = $"Pago #{id} registrado; el comprobante original no fue modificado.";
        return RedirectToAction(nameof(Detalle), new { id = modelo.FacturaId });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Anular(long id, string motivo)
    {
        var p = await db.PagosComprobantes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (p == null) return NotFound();
        var error = await pagos.AnularAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier)!, motivo, HttpContext.RequestAborted);
        TempData[error == null ? "ExitoPago" : "ErrorPago"] = error ?? "Registro de pago anulado con trazabilidad. No se elimina el historial.";
        return RedirectToAction(nameof(Detalle), new { id = p.FacturaId });
    }
}
