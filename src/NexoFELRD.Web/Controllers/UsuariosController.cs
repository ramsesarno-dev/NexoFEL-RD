using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;

namespace NexoFELRD.Web.Controllers;

[Authorize(Roles = RolesUsuarios.Administrador), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsuariosController(ServicioUsuarios servicio) : Controller
{
    private string Operador => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet] public async Task<IActionResult> Index(string? buscar, int pagina = 1) =>
        View(await servicio.ListarAsync(buscar, pagina, HttpContext.RequestAborted));

    [HttpGet] public IActionResult Crear() => View(new UsuarioCrearViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(UsuarioCrearViewModel m)
    {
        if (ModelState.IsValid)
        {
            var r = await servicio.CrearAsync(m, Operador, HttpContext.RequestAborted);
            if (r.Correcto) { TempData["ExitoUsuario"] = "Cuenta creada. Entrega la contraseña temporal por un canal privado; deberá cambiarla al entrar."; return RedirectToAction(nameof(Detalle), new { id = r.UsuarioId }); }
            Errores(r);
        }
        LimpiarClaves(m);
        return View(m);
    }

    [HttpGet] public async Task<IActionResult> Detalle(string id)
    {
        var m = await servicio.DetalleAsync(id, HttpContext.RequestAborted);
        return m == null ? NotFound() : View(m);
    }

    [HttpGet] public async Task<IActionResult> Editar(string id)
    {
        var d = await servicio.DetalleAsync(id, HttpContext.RequestAborted);
        if (d == null) return NotFound();
        return View(new UsuarioEditarViewModel { Id = id, Version = d.Version, Correo = d.Usuario.Correo,
            Rol = d.Usuario.Rol.Split(", ").Contains(RolesUsuarios.Administrador) ? RolesUsuarios.Administrador : RolesUsuarios.Facturador });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(UsuarioEditarViewModel m)
    {
        if (ModelState.IsValid)
        {
            var r = await servicio.EditarAsync(m, Operador, HttpContext.RequestAborted);
            if (r.Correcto)
            {
                if (m.Id == Operador) { await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme); return RedirectToPage("/Account/Login", new { area = "Identity" }); }
                TempData["ExitoUsuario"] = "Cuenta actualizada. Las sesiones anteriores ya no son válidas.";
                return RedirectToAction(nameof(Detalle), new { id = m.Id });
            }
            Errores(r);
        }
        return View(m);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Estado(UsuarioEstadoViewModel m) =>
        Volver(m.Id, ModelState.IsValid ? await servicio.EstadoAsync(m, Operador, HttpContext.RequestAborted) : ResultadoUsuario.Mal("Revisa el motivo y actualiza el formulario."));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Desbloquear(UsuarioOperacionViewModel m) =>
        Volver(m.Id, ModelState.IsValid ? await servicio.DesbloquearAsync(m, Operador, HttpContext.RequestAborted) : ResultadoUsuario.Mal("Revisa el motivo y actualiza el formulario."));

    [HttpGet] public async Task<IActionResult> RestablecerClave(string id)
    {
        var d = await servicio.DetalleAsync(id, HttpContext.RequestAborted);
        if (d == null) return NotFound();
        if (id == Operador) return RedirectToAction("CambiarClave", "Cuenta");
        return View(new UsuarioClaveViewModel { Id = id, Version = d.Version, Correo = d.Usuario.Correo });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestablecerClave(UsuarioClaveViewModel m)
    {
        var d = await servicio.DetalleAsync(m.Id, HttpContext.RequestAborted);
        if (d == null) return NotFound();
        m.Correo = d.Usuario.Correo; // No se confía en un correo/rol enviado como campo oculto.
        if (ModelState.IsValid)
        {
            var r = await servicio.RestablecerAsync(m, Operador, HttpContext.RequestAborted);
            if (r.Correcto) { TempData["ExitoUsuario"] = "Contraseña restablecida. Se cerraron las sesiones anteriores y se exigirá cambiar la temporal."; return RedirectToAction(nameof(Detalle), new { id = m.Id }); }
            Errores(r);
        }
        LimpiarClaves(m);
        return View(m);
    }

    private IActionResult Volver(string id, ResultadoUsuario r)
    {
        TempData[r.Correcto ? "ExitoUsuario" : "ErrorUsuario"] = r.Correcto ? "Operación registrada con auditoría." : string.Join(" ", r.Errores);
        return RedirectToAction(nameof(Detalle), new { id });
    }
    private void Errores(ResultadoUsuario r) { foreach (var error in r.Errores) ModelState.AddModelError("", error); }
    private void LimpiarClaves(object m)
    {
        if (m is UsuarioCrearViewModel c) { c.ClaveTemporal = ""; c.ConfirmarClave = ""; }
        if (m is UsuarioClaveViewModel r) { r.ClaveTemporal = ""; r.ConfirmarClave = ""; }
        foreach (var key in new[] { "ClaveTemporal", "ConfirmarClave" })
            if (ModelState.TryGetValue(key, out var campo)) { campo.RawValue = null; campo.AttemptedValue = null; }
    }
}
