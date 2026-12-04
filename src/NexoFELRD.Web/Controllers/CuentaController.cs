using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;

namespace NexoFELRD.Web.Controllers;

[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CuentaController(ServicioUsuarios servicio, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) : Controller
{
    private string UsuarioId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet] public async Task<IActionResult> CambiarClave()
    {
        var d = await servicio.DetalleAsync(UsuarioId, HttpContext.RequestAborted);
        return d == null ? NotFound() : View(new CambiarClaveViewModel { Obligatorio = d.Usuario.DebeCambiarClave });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarClave(CambiarClaveViewModel m)
    {
        var d = await servicio.DetalleAsync(UsuarioId, HttpContext.RequestAborted);
        if (d == null) return NotFound();
        m.Obligatorio = d.Usuario.DebeCambiarClave;
        if (ModelState.IsValid)
        {
            var r = await servicio.CambiarClaveAsync(m, UsuarioId, HttpContext.RequestAborted);
            if (r.Correcto)
            {
                var u = (await users.FindByIdAsync(UsuarioId))!;
                await signIn.RefreshSignInAsync(u);
                TempData["ExitoCuenta"] = "Contraseña actualizada. Las demás sesiones quedaron invalidadas.";
                return RedirectToAction("Index", "Home");
            }
            foreach (var error in r.Errores) ModelState.AddModelError("", error);
        }
        // No se devuelve una contraseña en HTML ni en campos ModelState.
        m.ClaveActual = ""; m.ClaveNueva = ""; m.ConfirmarClave = "";
        foreach (var key in new[] { "ClaveActual", "ClaveNueva", "ConfirmarClave" })
            if (ModelState.TryGetValue(key, out var campo)) { campo.RawValue = null; campo.AttemptedValue = null; }
        return View(m);
    }
}
