using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;

namespace NexoFELRD.Web.Services;

public static class InicializadorDesarrollo
{
    public static async Task InicializarAsync(IServiceProvider servicios, IConfiguration configuracion)
    {
        using var scope = servicios.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        await db.Database.MigrateAsync();

        foreach (var nombre in new[] { RolesUsuarios.Administrador, RolesUsuarios.Facturador })
            if (!await roles.RoleExistsAsync(nombre))
                Validar(await roles.CreateAsync(new IdentityRole(nombre)), "No se pudo inicializar un rol de la aplicación.");

        // El seed sirve únicamente para una base sin usuarios. No recrea un
        // correo antiguo, no restablece claves ni revierte roles/desactivaciones.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        _ = await db.Roles.FromSqlRaw("SELECT * FROM [AspNetRoles] WITH (UPDLOCK, HOLDLOCK) WHERE [NormalizedName] = N'ADMINISTRADOR'")
            .SingleAsync();
        if (await users.Users.AnyAsync()) return;

        var correo = configuracion["SeedAdmin:Email"]?.Trim();
        var clave = configuracion["SeedAdmin:Password"];
        if (!ServicioUsuarios.CorreoValido(correo) || string.IsNullOrEmpty(clave))
            throw new InvalidOperationException("Configure un SeedAdmin:Email válido y SeedAdmin:Password mediante User Secrets para el primer inicio.");

        var administrador = new IdentityUser { UserName = correo, Email = correo, EmailConfirmed = true, LockoutEnabled = true };
        Validar(await users.CreateAsync(administrador, clave), "No se pudo crear el administrador inicial; revise la política de contraseñas.");
        Validar(await users.AddToRoleAsync(administrador, RolesUsuarios.Administrador), "No se pudo asignar el rol inicial.");
        await tx.CommitAsync();
    }

    private static void Validar(IdentityResult resultado, string mensaje)
    {
        // No se incluyen contraseñas ni valores de configuración en los errores.
        if (!resultado.Succeeded) throw new InvalidOperationException(mensaje);
    }
}
