using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;

namespace NexoFELRD.Web.Services;

public sealed class ControlAccesoUsuariosMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ApplicationDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var id = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var estado = await db.SeguridadUsuarios.AsNoTracking().SingleOrDefaultAsync(s => s.UsuarioId == id, context.RequestAborted);
            var bloqueado = await db.Users.AsNoTracking().AnyAsync(u => u.Id == id && u.LockoutEnd > DateTimeOffset.UtcNow, context.RequestAborted);
            if (estado?.Activo == false || bloqueado)
            {
                await context.SignOutAsync(IdentityConstants.ApplicationScheme);
                context.Response.Redirect(context.Request.PathBase + "/Identity/Account/Login");
                return;
            }
            var ruta = context.Request.Path.Value?.TrimEnd('/');
            if (estado?.DebeCambiarClave == true &&
                !string.Equals(ruta, "/Cuenta/CambiarClave", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ruta, "/Identity/Account/Logout", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Redirect(context.Request.PathBase + "/Cuenta/CambiarClave");
                return;
            }
        }
        await next(context);
    }
}
