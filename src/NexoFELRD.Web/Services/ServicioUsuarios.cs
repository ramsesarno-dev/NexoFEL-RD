using System.Data;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services;

public static class RolesUsuarios
{
    public const string Administrador = "Administrador";
    public const string Facturador = "Facturador";
    public static bool Valido(string? rol) => rol is Administrador or Facturador;
}

public sealed record ResultadoUsuario(bool Correcto, string? UsuarioId, IReadOnlyList<string> Errores)
{
    public static ResultadoUsuario Bien(string id) => new(true, id, []);
    public static ResultadoUsuario Mal(params string[] errores) => new(false, null, errores);
}

public sealed class ServicioUsuarios(ApplicationDbContext db, UserManager<IdentityUser> users, ILogger<ServicioUsuarios> logger)
{
    public async Task<UsuariosIndexViewModel> ListarAsync(string? buscar, int pagina, CancellationToken ct)
    {
        buscar = buscar?.Trim();
        if (buscar?.Length > 100) buscar = buscar[..100];
        var consulta = db.Users.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(buscar)) consulta = consulta.Where(u => (u.Email ?? "").Contains(buscar) || (u.UserName ?? "").Contains(buscar));
        var total = await consulta.CountAsync(ct);
        pagina = Math.Clamp(pagina, 1, Math.Max(1, (int)Math.Ceiling(total / 25m)));
        var filas = await (from u in consulta
                           join s in db.SeguridadUsuarios on u.Id equals s.UsuarioId into estados
                           from s in estados.DefaultIfEmpty()
                           orderby u.Email, u.Id
                           select new UsuarioFilaViewModel
                           {
                               Id = u.Id, Correo = u.Email ?? u.UserName ?? "Sin correo", Activo = s == null || s.Activo,
                               DebeCambiarClave = s != null && s.DebeCambiarClave, BloqueadoHasta = u.LockoutEnd
                           }).Skip((pagina - 1) * 25).Take(25).ToListAsync(ct);
        var ids = filas.Select(f => f.Id).ToArray();
        var roles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                           where ids.Contains(ur.UserId) select new { ur.UserId, r.Name }).AsNoTracking().ToListAsync(ct);
        foreach (var f in filas) f.Rol = string.Join(", ", roles.Where(r => r.UserId == f.Id).Select(r => r.Name).OrderBy(r => r));
        foreach (var f in filas.Where(f => string.IsNullOrEmpty(f.Rol))) f.Rol = "Sin rol";
        return new() { Buscar = buscar, Pagina = pagina, Total = total, Usuarios = filas };
    }

    public async Task<UsuarioDetalleViewModel?> DetalleAsync(string id, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (u is null) return null;
        var s = await db.SeguridadUsuarios.AsNoTracking().SingleOrDefaultAsync(x => x.UsuarioId == id, ct);
        var roles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                           where ur.UserId == id orderby r.Name select r.Name).ToListAsync(ct);
        return new()
        {
            Usuario = new() { Id = id, Correo = u.Email ?? u.UserName ?? "", Rol = roles.Count == 0 ? "Sin rol" : string.Join(", ", roles),
                Activo = s?.Activo ?? true, DebeCambiarClave = s?.DebeCambiarClave ?? false, BloqueadoHasta = u.LockoutEnd },
            Version = u.ConcurrencyStamp ?? "",
            Historial = await db.AuditoriaUsuarios.AsNoTracking().Where(x => x.UsuarioId == id).OrderByDescending(x => x.Id).Take(50).ToListAsync(ct)
        };
    }

    public static bool CorreoValido(string? correo) => correo is { Length: > 0 and <= 256 } &&
        MailAddress.TryCreate(correo.Trim(), out var m) && m.Address == correo.Trim() && m.Host.Contains('.') &&
        !correo.Any(char.IsControl);

    private static bool ClaveValida(string? clave) => clave is { Length: >= 8 and <= 128 };
    private static bool MotivoValido(string? motivo) => motivo?.Trim().Length is >= 10 and <= 250;

    public Task<ResultadoUsuario> CrearAsync(UsuarioCrearViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, true, async () =>
    {
        if (!CorreoValido(m.Correo) || !RolesUsuarios.Valido(m.Rol) || !ClaveValida(m.ClaveTemporal) || m.ClaveTemporal != m.ConfirmarClave)
            return ResultadoUsuario.Mal("Revisa el correo, el rol y la confirmación de la contraseña temporal.");
        var correo = m.Correo.Trim();
        var u = new IdentityUser { UserName = correo, Email = correo, EmailConfirmed = false, LockoutEnabled = true };
        var crear = await users.CreateAsync(u, m.ClaveTemporal);
        if (!crear.Succeeded) return ErrorIdentity(crear);
        var rol = await users.AddToRoleAsync(u, m.Rol);
        if (!rol.Succeeded) return ErrorIdentity(rol);
        db.SeguridadUsuarios.Add(new() { UsuarioId = u.Id, Activo = true, DebeCambiarClave = true });
        Auditar(u.Id, actor, "Alta", $"Correo: {correo}. Rol: {m.Rol}. Cuenta activa; cambio de contraseña obligatorio.");
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    public Task<ResultadoUsuario> EditarAsync(UsuarioEditarViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, true, async () =>
    {
        if (!CorreoValido(m.Correo) || !RolesUsuarios.Valido(m.Rol)) return ResultadoUsuario.Mal("Revisa el correo y el rol permitido.");
        var u = await CargarAsync(m.Id, ct);
        if (u == null || !VersionValida(u, m.Version)) return ErrorVersion();
        var roles = await users.GetRolesAsync(u);
        var eraAdmin = roles.Contains(RolesUsuarios.Administrador);
        if (eraAdmin && m.Rol != RolesUsuarios.Administrador)
        {
            if (await EsUltimoAdministradorAsync(u.Id, ct)) return ResultadoUsuario.Mal("No puedes quitar el rol al último administrador activo.");
            if (u.Id == actor) return ResultadoUsuario.Mal("No puedes quitarte tu propio rol de Administrador. Utiliza otra cuenta administrativa.");
        }
        var anterior = u.Email;
        var correo = m.Correo.Trim();
        if (!string.Equals(correo, u.Email, StringComparison.Ordinal) || !string.Equals(correo, u.UserName, StringComparison.Ordinal))
        {
            u.Email = correo; u.UserName = correo; u.EmailConfirmed = false;
            var actualizar = await users.UpdateAsync(u);
            if (!actualizar.Succeeded) return ErrorIdentity(actualizar);
        }
        foreach (var viejo in roles.Where(r => RolesUsuarios.Valido(r) && r != m.Rol))
        {
            var quitar = await users.RemoveFromRoleAsync(u, viejo);
            if (!quitar.Succeeded) return ErrorIdentity(quitar);
        }
        if (!roles.Contains(m.Rol))
        {
            var asignar = await users.AddToRoleAsync(u, m.Rol);
            if (!asignar.Succeeded) return ErrorIdentity(asignar);
        }
        var sello = await users.UpdateSecurityStampAsync(u);
        if (!sello.Succeeded) return ErrorIdentity(sello);
        Auditar(u.Id, actor, "Edición", $"Correo: {anterior} → {correo}. Roles: {string.Join(", ", roles)} → {m.Rol}. Se revocaron las sesiones previas.");
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    public Task<ResultadoUsuario> EstadoAsync(UsuarioEstadoViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, true, async () =>
    {
        if (!MotivoValido(m.Motivo)) return ResultadoUsuario.Mal("El motivo debe tener entre 10 y 250 caracteres.");
        var u = await CargarAsync(m.Id, ct);
        if (u == null || !VersionValida(u, m.Version)) return ErrorVersion();
        var s = await EstadoAsync(u.Id, ct);
        if (s.Activo == m.Activar) return ResultadoUsuario.Mal("La cuenta ya tiene ese estado. Actualiza la pantalla.");
        if (!m.Activar)
        {
            if (await users.IsInRoleAsync(u, RolesUsuarios.Administrador) && await EsUltimoAdministradorAsync(u.Id, ct))
                return ResultadoUsuario.Mal("No puedes desactivar al último administrador activo.");
            if (u.Id == actor) return ResultadoUsuario.Mal("No puedes desactivar tu propia cuenta.");
        }
        s.Activo = m.Activar;
        var sello = await users.UpdateSecurityStampAsync(u);
        if (!sello.Succeeded) return ErrorIdentity(sello);
        Auditar(u.Id, actor, m.Activar ? "Activación" : "Desactivación", m.Motivo.Trim());
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    public Task<ResultadoUsuario> DesbloquearAsync(UsuarioOperacionViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, true, async () =>
    {
        if (!MotivoValido(m.Motivo)) return ResultadoUsuario.Mal("El motivo debe tener entre 10 y 250 caracteres.");
        var u = await CargarAsync(m.Id, ct);
        if (u == null || !VersionValida(u, m.Version)) return ErrorVersion();
        if (!(await EstadoAsync(u.Id, ct)).Activo) return ResultadoUsuario.Mal("Activa primero la cuenta; desbloquear no elimina una desactivación administrativa.");
        var intentos = await users.ResetAccessFailedCountAsync(u);
        if (!intentos.Succeeded) return ErrorIdentity(intentos);
        var desbloquear = await users.SetLockoutEndDateAsync(u, null);
        if (!desbloquear.Succeeded) return ErrorIdentity(desbloquear);
        var sello = await users.UpdateSecurityStampAsync(u);
        if (!sello.Succeeded) return ErrorIdentity(sello);
        Auditar(u.Id, actor, "Desbloqueo", m.Motivo.Trim());
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    public Task<ResultadoUsuario> RestablecerAsync(UsuarioClaveViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, true, async () =>
    {
        if (!MotivoValido(m.Motivo) || !ClaveValida(m.ClaveTemporal) || m.ClaveTemporal != m.ConfirmarClave)
            return ResultadoUsuario.Mal("Revisa el motivo y la confirmación de la contraseña temporal.");
        if (m.Motivo.Contains(m.ClaveTemporal, StringComparison.Ordinal))
            return ResultadoUsuario.Mal("No incluyas la contraseña temporal en el motivo: este texto queda en la auditoría.");
        var u = await CargarAsync(m.Id, ct);
        if (u == null || !VersionValida(u, m.Version)) return ErrorVersion();
        if (u.Id == actor) return ResultadoUsuario.Mal("Para tu propia cuenta utiliza Cambiar mi contraseña, indicando la actual.");
        if (await users.CheckPasswordAsync(u, m.ClaveTemporal)) return ResultadoUsuario.Mal("La contraseña temporal debe ser diferente de la vigente.");
        var token = await users.GeneratePasswordResetTokenAsync(u);
        var resultado = await users.ResetPasswordAsync(u, token, m.ClaveTemporal);
        if (!resultado.Succeeded) return ErrorIdentity(resultado);
        (await EstadoAsync(u.Id, ct)).DebeCambiarClave = true;
        var intentos = await users.ResetAccessFailedCountAsync(u);
        if (!intentos.Succeeded) return ErrorIdentity(intentos);
        var desbloquear = await users.SetLockoutEndDateAsync(u, null);
        if (!desbloquear.Succeeded) return ErrorIdentity(desbloquear);
        Auditar(u.Id, actor, "Restablecimiento de clave", m.Motivo.Trim());
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    public Task<ResultadoUsuario> CambiarClaveAsync(CambiarClaveViewModel m, string actor, CancellationToken ct) => EscribirAsync(actor, false, async () =>
    {
        if (!ClaveValida(m.ClaveNueva) || m.ClaveNueva != m.ConfirmarClave || string.IsNullOrEmpty(m.ClaveActual) || m.ClaveActual.Length > 128)
            return ResultadoUsuario.Mal("Revisa la contraseña actual y la confirmación de la nueva.");
        var u = (await CargarAsync(actor, ct))!;
        if (m.ClaveActual == m.ClaveNueva) return ResultadoUsuario.Mal("La contraseña nueva debe ser diferente de la actual.");
        var resultado = await users.ChangePasswordAsync(u, m.ClaveActual, m.ClaveNueva);
        if (!resultado.Succeeded) return ErrorIdentity(resultado);
        (await EstadoAsync(u.Id, ct)).DebeCambiarClave = false;
        Auditar(u.Id, actor, "Cambio de clave", "El titular cambió su contraseña. No se almacenan contraseñas en la auditoría.");
        return ResultadoUsuario.Bien(u.Id);
    }, ct);

    private async Task<ResultadoUsuario> EscribirAsync(string actor, bool requiereAdmin, Func<Task<ResultadoUsuario>> accion, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            // Un único cerrojo transaccional para altas, roles, estados y claves.
            // Evita que dos administradores se desactiven/degraden entre sí simultáneamente.
            var rol = await db.Roles.FromSqlInterpolated($"SELECT * FROM [AspNetRoles] WITH (UPDLOCK, HOLDLOCK) WHERE [NormalizedName] = N'ADMINISTRADOR'")
                .SingleOrDefaultAsync(ct);
            if (rol == null) return ResultadoUsuario.Mal("No está inicializado el rol Administrador.");
            var actual = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == actor, ct);
            var estado = await db.SeguridadUsuarios.AsNoTracking().SingleOrDefaultAsync(s => s.UsuarioId == actor, ct);
            if (actual == null || estado?.Activo == false || actual.LockoutEnd > DateTimeOffset.UtcNow ||
                (requiereAdmin && (estado?.DebeCambiarClave == true || !await db.UserRoles.AnyAsync(r => r.UserId == actor && r.RoleId == rol.Id, ct))))
                return ResultadoUsuario.Mal("Tu cuenta ya no está autorizada para esta operación. Inicia sesión nuevamente.");
            var resultado = await accion();
            if (!resultado.Correcto) { await tx.RollbackAsync(ct); db.ChangeTracker.Clear(); return resultado; }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return resultado;
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        {
            logger.LogWarning("No se confirmó una operación de usuarios. Tipo de error: {Tipo}.", ex.GetType().Name);
            db.ChangeTracker.Clear();
            return ResultadoUsuario.Mal("No se confirmó el cambio. Actualiza la pantalla antes de volver a intentarlo; no se modificó la facturación.");
        }
    }

    private async Task<IdentityUser?> CargarAsync(string id, CancellationToken ct)
    {
        var u = await users.FindByIdAsync(id);
        if (u != null) await db.Entry(u).ReloadAsync(ct); // El sello leído al validar la cookie puede haber cambiado mientras esperaba el cerrojo.
        return u;
    }

    private async Task<SeguridadUsuario> EstadoAsync(string id, CancellationToken ct)
    {
        var s = await db.SeguridadUsuarios.SingleOrDefaultAsync(x => x.UsuarioId == id, ct);
        if (s != null) { await db.Entry(s).ReloadAsync(ct); return s; }
        s = new() { UsuarioId = id }; db.SeguridadUsuarios.Add(s); return s;
    }

    private async Task<bool> EsUltimoAdministradorAsync(string id, CancellationToken ct) => !await
        (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
         join u in db.Users on ur.UserId equals u.Id
         join s in db.SeguridadUsuarios on u.Id equals s.UsuarioId into estados
         from s in estados.DefaultIfEmpty()
         where r.NormalizedName == "ADMINISTRADOR" && u.Id != id && (s == null || s.Activo)
             && (u.LockoutEnd == null || u.LockoutEnd <= DateTimeOffset.UtcNow)
         select u.Id).AnyAsync(ct);

    private static bool VersionValida(IdentityUser u, string version) => !string.IsNullOrWhiteSpace(version) && u.ConcurrencyStamp == version;
    private static ResultadoUsuario ErrorVersion() => ResultadoUsuario.Mal("La cuenta no existe o cambió desde que abriste el formulario. Actualiza la pantalla; no se sobrescribieron cambios ajenos.");

    private void Auditar(string usuario, string actor, string accion, string detalle) => db.AuditoriaUsuarios.Add(new()
        { UsuarioId = usuario, OperadorId = actor, Accion = accion, Detalle = detalle, FechaUtc = DateTime.UtcNow });

    private static ResultadoUsuario ErrorIdentity(IdentityResult r) => ResultadoUsuario.Mal(r.Errors.Select(e => e.Code switch
    {
        "DuplicateEmail" or "DuplicateUserName" => "Ya existe una cuenta con ese correo.",
        "InvalidEmail" or "InvalidUserName" => "El correo no es válido para una cuenta.",
        "PasswordTooShort" => "La contraseña debe tener al menos 8 caracteres.",
        "PasswordRequiresNonAlphanumeric" => "La contraseña debe incluir un símbolo.",
        "PasswordRequiresDigit" => "La contraseña debe incluir un número.",
        "PasswordRequiresLower" => "La contraseña debe incluir una letra minúscula.",
        "PasswordRequiresUpper" => "La contraseña debe incluir una letra mayúscula.",
        "PasswordMismatch" => "La contraseña actual no es correcta.",
        "ConcurrencyFailure" => "La cuenta cambió. Actualiza el formulario.",
        _ => "No se pudo completar la operación de Identity. Revisa los datos y actualiza la pantalla."
    }).Distinct().ToArray());
}
