using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using NexoFELRD.IntegrationTests.Infraestructura;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;

namespace NexoFELRD.IntegrationTests;

public sealed class UsuariosTests : PruebaConSqlServer
{
    private const string Temporal = "Temporal!2040";
    private const string Personal = "Personal!2041";
    private const string Correo = "nuevo.usuario@nexofel.test";
    private static Dictionary<string, string> Alta(string correo = Correo, string rol = "Facturador") => new()
        { ["Correo"] = correo, ["Rol"] = rol, ["ClaveTemporal"] = Temporal, ["ConfirmarClave"] = Temporal };
    private Task<IdentityUser> UsuarioAsync(string correo = Correo) => LeerDbAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Email == correo));
    private async Task<IdentityUser> CrearAsync(string correo = Correo, string rol = "Facturador")
    {
        using var r = await EnviarFormularioAsync(Administrador, "/Usuarios/Crear", "/Usuarios/Crear", Alta(correo, rol));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return await UsuarioAsync(correo);
    }
    private static Task<HttpResponseMessage> EntrarAsync(HttpClient cliente, string correo, string clave) =>
        EnviarFormularioAsync(cliente, "/Identity/Account/Login", "/Identity/Account/Login", new Dictionary<string,string>
            { ["Input.Email"] = correo, ["Input.Password"] = clave });
    private static Dictionary<string,string> Cambio(string actual = Temporal, string nueva = Personal) =>
        new() { ["ClaveActual"] = actual, ["ClaveNueva"] = nueva, ["ConfirmarClave"] = nueva };
    private static Dictionary<string,string> Operacion(IdentityUser u) => new()
        { ["Id"] = u.Id, ["Version"] = u.ConcurrencyStamp!, ["Motivo"] = "Cambio de prueba autorizado, sin datos reales." };

    [Fact]
    public async Task AltaCreaIdentidadRolEstadoYAuditoriaSinGuardarClaveEnClaro()
    {
        var u = await CrearAsync();
        Assert.NotEqual(Temporal, u.PasswordHash); Assert.True(u.LockoutEnabled);
        var s = await LeerDbAsync(db => db.SeguridadUsuarios.SingleAsync(x => x.UsuarioId == u.Id));
        Assert.True(s.Activo); Assert.True(s.DebeCambiarClave);
        var audit = await LeerDbAsync(db => db.AuditoriaUsuarios.SingleAsync());
        Assert.Equal("Alta", audit.Accion); Assert.DoesNotContain(Temporal, audit.Detalle);
        using var scope = App.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        Assert.True(await manager.IsInRoleAsync(u, "Facturador"));
        Assert.True(await manager.CheckPasswordAsync(u, Temporal));
        using var lista = await Administrador.GetAsync("/Usuarios?buscar=nuevo.usuario");
        Assert.Contains(Correo, await lista.Content.ReadAsStringAsync());
        Assert.Equal("no-store,no-cache", lista.Headers.CacheControl?.ToString().Replace(" ", ""));
    }

    [Fact]
    public async Task CuentaNuevaDebeCambiarTemporalAntesDeFacturarYConservaSuSesionActual()
    {
        await CrearAsync(); using var cliente = App.CrearCliente();
        using var login = await EntrarAsync(cliente, Correo, Temporal); Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var bloqueado = await cliente.GetAsync("/Facturas"); Assert.EndsWith("/Cuenta/CambiarClave", bloqueado.Headers.Location!.OriginalString);
        using var cambiar = await EnviarFormularioAsync(cliente, "/Cuenta/CambiarClave", "/Cuenta/CambiarClave", Cambio());
        Assert.Equal(HttpStatusCode.Redirect, cambiar.StatusCode);
        using var permitido = await cliente.GetAsync("/Facturas"); Assert.Equal(HttpStatusCode.OK, permitido.StatusCode);
        var u = await UsuarioAsync();
        Assert.False(await LeerDbAsync(db => db.SeguridadUsuarios.Where(x => x.UsuarioId == u.Id).Select(x => x.DebeCambiarClave).SingleAsync()));
        using var viejo = App.CrearCliente(); using var rechazada = await EntrarAsync(viejo, Correo, Temporal);
        Assert.Equal(HttpStatusCode.OK, rechazada.StatusCode);
    }

    [Theory]
    [InlineData("Rol", "Dueño")]
    [InlineData("Correo", "administrador@nexofel.test")]
    [InlineData("ClaveTemporal", "12345678")]
    [InlineData("ConfirmarClave", "Diferente!2042")]
    public async Task AltaInvalidaNoCreaUsuarioNiAuditoriaNiDevuelveLaClave(string campo, string valor)
    {
        var datos = Alta(); datos[campo] = valor;
        using var r = await EnviarFormularioAsync(Administrador, "/Usuarios/Crear", "/Usuarios/Crear", datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(2, await LeerDbAsync(db => db.Users.CountAsync()));
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
        var html = await r.Content.ReadAsStringAsync(); Assert.DoesNotContain(Temporal, html);
        Assert.DoesNotContain(valor == "12345678" ? valor : "Diferente!2042", html);
    }

    [Theory]
    [InlineData("/Usuarios")]
    [InlineData("/Usuarios/Crear")]
    [InlineData("/Usuarios/Editar/otra-cuenta")]
    [InlineData("/Usuarios/RestablecerClave/otra-cuenta")]
    public async Task VisitanteYFacturadorNoPuedenAbrirAdministracion(string ruta)
    {
        using var anon = await Anonimo.GetAsync(ruta); Assert.Contains("Login", anon.Headers.Location!.OriginalString);
        using var noAdmin = await Facturador.GetAsync(ruta); AccesoDenegado(noAdmin);
    }

    [Fact]
    public async Task NoAdminNoPuedeCrearConPostNiSeAdmitePostSinCsrf()
    {
        var datos = await PrepararFormularioAsync(Facturador, "/", Alta());
        using var noAdmin = await Facturador.PostAsync("/Usuarios/Crear", new FormUrlEncodedContent(datos)); AccesoDenegado(noAdmin);
        using var sinCsrf = await Administrador.PostAsync("/Usuarios/Crear", new FormUrlEncodedContent(Alta())); Assert.Equal(HttpStatusCode.BadRequest, sinCsrf.StatusCode);
        Assert.Equal(2, await LeerDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task RegistroPublicoYEliminacionPropiaNoPermitenSaltarLasReglas()
    {
        using var registro = await Anonimo.GetAsync("/Identity/Account/Register"); Assert.Equal(HttpStatusCode.NotFound, registro.StatusCode);
        var datos = await PrepararFormularioAsync(Anonimo, "/Identity/Account/Login", new Dictionary<string,string>
            { ["Input.Email"] = Correo, ["Input.Password"] = Temporal, ["Input.ConfirmPassword"] = Temporal });
        using var postRegistro = await Anonimo.PostAsync("/Identity/Account/Register", new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.NotFound, postRegistro.StatusCode);
        using var eliminar = await EnviarFormularioAsync(Administrador, "/Identity/Account/Manage/DeletePersonalData", "/Identity/Account/Manage/DeletePersonalData",
            new Dictionary<string,string> { ["Input.Password"] = "SoloPruebas!2026" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, eliminar.StatusCode);
        Assert.Equal(2, await LeerDbAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task DesactivarRevocaSesionEImpideLoginYReactivarConservaIdentificador()
    {
        var u = await UsuarioAsync("facturador@nexofel.test"); var datos = Operacion(u); datos["Activar"] = "false";
        using var desactivar = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/Estado", datos);
        Assert.Equal(HttpStatusCode.Redirect, desactivar.StatusCode);
        using var acceso = await Facturador.GetAsync("/Facturas"); Assert.Contains("Login", acceso.Headers.Location!.OriginalString);
        using var nuevo = App.CrearCliente(); using var login = await EntrarAsync(nuevo, u.Email!, "SoloPruebas!2026"); Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var actualizado = await UsuarioAsync(u.Email!); datos = Operacion(actualizado); datos["Activar"] = "true";
        using var activar = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/Estado", datos); Assert.Equal(HttpStatusCode.Redirect, activar.StatusCode);
        using var volver = await EntrarAsync(nuevo, u.Email!, "SoloPruebas!2026"); Assert.Equal(HttpStatusCode.Redirect, volver.StatusCode);
        Assert.Equal(u.Id, (await UsuarioAsync(u.Email!)).Id);
        Assert.Equal(2, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync(x => x.UsuarioId == u.Id)));
    }

    [Theory]
    [InlineData("Estado")]
    [InlineData("Editar")]
    public async Task UltimoAdministradorNoPuedeDesactivarseNiPerderRol(string accion)
    {
        var u = await UsuarioAsync("administrador@nexofel.test"); var datos = Operacion(u);
        datos["Activar"] = "false"; datos["Correo"] = u.Email!; datos["Rol"] = "Facturador";
        using var r = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", $"/Usuarios/{accion}", datos);
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
        using var acceso = await Administrador.GetAsync("/Usuarios"); Assert.Equal(HttpStatusCode.OK, acceso.StatusCode);
        var rol = await LeerDbAsync(db => (from ur in db.UserRoles join rr in db.Roles on ur.RoleId equals rr.Id where ur.UserId == u.Id select rr.Name).SingleAsync()); Assert.Equal("Administrador", rol);
    }

    [Fact]
    public async Task EdicionViejaNoSobrescribeOtroCambioYNoDuplicaAuditoria()
    {
        var u = await UsuarioAsync("facturador@nexofel.test"); var datos = Operacion(u); datos["Correo"] = "actualizado@nexofel.test"; datos["Rol"] = "Facturador";
        var formulario = await PrepararFormularioAsync(Administrador, $"/Usuarios/Editar/{u.Id}", datos);
        using var uno = await Administrador.PostAsync("/Usuarios/Editar", new FormUrlEncodedContent(formulario)); Assert.Equal(HttpStatusCode.Redirect, uno.StatusCode);
        formulario["Correo"] = "no-debe-guardarse@nexofel.test";
        using var dos = await Administrador.PostAsync("/Usuarios/Editar", new FormUrlEncodedContent(formulario)); Assert.Equal(HttpStatusCode.OK, dos.StatusCode);
        var documento = await new HtmlParser().ParseDocumentAsync(await dos.Content.ReadAsStringAsync());
        Assert.Contains("cambió", documento.Body!.TextContent);
        Assert.Equal(1, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
        Assert.Equal(u.Id, (await UsuarioAsync("actualizado@nexofel.test")).Id);
        using var anterior = await Facturador.GetAsync("/Facturas"); Assert.Contains("Login", anterior.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task RestablecerRevocaCookieExigeCambioYNoReactivaUnaCuenta()
    {
        var u = await UsuarioAsync("facturador@nexofel.test"); var datos = Operacion(u);
        datos["ClaveTemporal"] = Temporal; datos["ConfirmarClave"] = Temporal;
        using var restablecer = await EnviarFormularioAsync(Administrador, $"/Usuarios/RestablecerClave/{u.Id}", "/Usuarios/RestablecerClave", datos); Assert.Equal(HttpStatusCode.Redirect, restablecer.StatusCode);
        using var acceso = await Facturador.GetAsync("/Facturas"); Assert.Contains("Login", acceso.Headers.Location!.OriginalString);
        using var cliente = App.CrearCliente(); using var login = await EntrarAsync(cliente, u.Email!, Temporal); Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var forzado = await cliente.GetAsync("/Facturas"); Assert.EndsWith("/Cuenta/CambiarClave", forzado.Headers.Location!.OriginalString);
        var audit = await LeerDbAsync(db => db.AuditoriaUsuarios.SingleAsync()); Assert.DoesNotContain(Temporal, audit.Detalle);
        var actual = await UsuarioAsync(u.Email!); var baja = Operacion(actual); baja["Activar"] = "false";
        using var desactivar = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/Estado", baja); Assert.Equal(HttpStatusCode.Redirect, desactivar.StatusCode);
        actual = await UsuarioAsync(u.Email!); datos = Operacion(actual); datos["ClaveTemporal"] = Personal; datos["ConfirmarClave"] = Personal;
        using var resetInactivo = await EnviarFormularioAsync(Administrador, $"/Usuarios/RestablecerClave/{u.Id}", "/Usuarios/RestablecerClave", datos); Assert.Equal(HttpStatusCode.Redirect, resetInactivo.StatusCode);
        Assert.False(await LeerDbAsync(db => db.SeguridadUsuarios.Where(x => x.UsuarioId == u.Id).Select(x => x.Activo).SingleAsync()));
    }

    [Fact]
    public async Task CambiarClaveRechazaActualIncorrectaYLaMismaTemporal()
    {
        await CrearAsync(); using var cliente = App.CrearCliente(); using var login = await EntrarAsync(cliente, Correo, Temporal);
        foreach (var datos in new[] { Cambio("Erronea!2040"), Cambio(Temporal, Temporal) })
        {
            using var r = await EnviarFormularioAsync(cliente, "/Cuenta/CambiarClave", "/Cuenta/CambiarClave", datos); Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.DoesNotContain(Temporal, await r.Content.ReadAsStringAsync());
        }
        var u = await UsuarioAsync(); Assert.True(await LeerDbAsync(db => db.SeguridadUsuarios.Where(x => x.UsuarioId == u.Id).Select(x => x.DebeCambiarClave).SingleAsync()));
    }

    [Fact]
    public async Task BloqueoPorCincoIntentosPuedeDesbloquearseSinCambiarLaClave()
    {
        using var cliente = App.CrearCliente();
        for (var i = 0; i < 5; i++) { using var r = await EntrarAsync(cliente, "facturador@nexofel.test", "Incorrecta!2040"); }
        var u = await UsuarioAsync("facturador@nexofel.test"); Assert.True(u.LockoutEnd > DateTimeOffset.UtcNow);
        using var desbloquear = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/Desbloquear", Operacion(u)); Assert.Equal(HttpStatusCode.Redirect, desbloquear.StatusCode);
        using var entrar = await EntrarAsync(cliente, u.Email!, "SoloPruebas!2026"); Assert.Equal(HttpStatusCode.Redirect, entrar.StatusCode);
        var despues = await UsuarioAsync(u.Email!); Assert.Null(despues.LockoutEnd); Assert.Equal(0, despues.AccessFailedCount);
    }

    [Fact]
    public async Task AltaConcurrenteDelMismoCorreoSoloCreaUnaCuenta()
    {
        using var otro = await CrearClienteAutenticadoAsync("Administrador");
        var uno = await PrepararFormularioAsync(Administrador, "/Usuarios/Crear", Alta());
        var dos = await PrepararFormularioAsync(otro, "/Usuarios/Crear", Alta());
        var r = await ConcurrenciaTests.EnviarJuntosAsync(() => Administrador.PostAsync("/Usuarios/Crear", new FormUrlEncodedContent(uno)),
            () => otro.PostAsync("/Usuarios/Crear", new FormUrlEncodedContent(dos)));
        foreach (var respuesta in r) respuesta.Dispose();
        Assert.Equal(1, await LeerDbAsync(db => db.Users.CountAsync(x => x.Email == Correo)));
        Assert.Equal(1, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
    }

    [Fact]
    public async Task AdministradoresConcurrentesNoPuedenDejarElSistemaSinAdministrador()
    {
        using (var scope = App.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var nuevo = new IdentityUser { UserName = "segundo@nexofel.test", Email = "segundo@nexofel.test", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(nuevo, Temporal)).Succeeded); Assert.True((await users.AddToRoleAsync(nuevo, "Administrador")).Succeeded);
        }
        using var segundo = App.CrearCliente(); using var login = await EntrarAsync(segundo, "segundo@nexofel.test", Temporal); Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var a = await UsuarioAsync("administrador@nexofel.test"); var b = await UsuarioAsync("segundo@nexofel.test");
        var da = Operacion(b); da["Activar"] = "false"; var db = Operacion(a); db["Activar"] = "false";
        var uno = await PrepararFormularioAsync(Administrador, $"/Usuarios/Detalle/{b.Id}", da);
        var dos = await PrepararFormularioAsync(segundo, $"/Usuarios/Detalle/{a.Id}", db);
        var respuestas = await ConcurrenciaTests.EnviarJuntosAsync(() => Administrador.PostAsync("/Usuarios/Estado", new FormUrlEncodedContent(uno)),
            () => segundo.PostAsync("/Usuarios/Estado", new FormUrlEncodedContent(dos)));
        foreach (var r in respuestas) r.Dispose();
        Assert.Equal(1, await LeerDbAsync(db => db.SeguridadUsuarios.CountAsync(s => !s.Activo)));
        Assert.Equal(1, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
    }

    [Fact]
    public async Task MigracionDesdeElEsquemaAnteriorConservaUsuariosFacturasYPagos()
    {
        var factura = await VentaConfirmadaAsync();
        var antes = await UsuarioAsync("administrador@nexofel.test");
        await ConDbAsync(async db =>
        {
            // Se retrocede únicamente la migración nueva dentro de la base aleatoria
            // de esta prueba, todavía sin auditoría ni estados de usuarios.
            var migraciones = db.Database.GetMigrations().ToArray();
            Assert.EndsWith("_IncorporarAdministracionUsuarios", migraciones[^1]);
            await db.GetService<IMigrator>().MigrateAsync(migraciones[^2]);
            Assert.Equal(migraciones[^2], (await db.Database.GetAppliedMigrationsAsync()).Last());
            Assert.Equal(antes.PasswordHash, (await db.Users.SingleAsync(u => u.Id == antes.Id)).PasswordHash);
            Assert.Equal(factura.Total, await db.Facturas.Where(f => f.Id == factura.Id).Select(f => f.Total).SingleAsync());
            await db.Database.MigrateAsync();
            Assert.Equal(migraciones[^1], (await db.Database.GetAppliedMigrationsAsync()).Last());
        });
        Assert.Equal(0, await LeerDbAsync(db => db.SeguridadUsuarios.CountAsync()));
        using var pagina = await Administrador.GetAsync("/Usuarios"); Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
        Assert.Equal(0, await LeerDbAsync(db => db.SeguridadUsuarios.CountAsync()));
        Assert.Equal(0, await LeerDbAsync(db => db.PagosComprobantes.CountAsync()));
        Assert.Equal(antes.PasswordHash, (await UsuarioAsync(antes.Email!)).PasswordHash);
        Assert.Equal(antes.SecurityStamp, (await UsuarioAsync(antes.Email!)).SecurityStamp);
        Assert.Equal(antes.ConcurrencyStamp, (await UsuarioAsync(antes.Email!)).ConcurrencyStamp);
        Assert.Equal(factura.Total, await LeerDbAsync(db => db.Facturas.Where(f => f.Id == factura.Id).Select(f => f.Total).SingleAsync()));
    }

    [Fact]
    public async Task CambioDeRolRevocaLaSesionYSeAplicaAlVolverAEntrar()
    {
        var u = await UsuarioAsync("facturador@nexofel.test");
        var datos = Operacion(u); datos["Correo"] = u.Email!; datos["Rol"] = "Administrador";
        using var cambio = await EnviarFormularioAsync(Administrador, $"/Usuarios/Editar/{u.Id}", "/Usuarios/Editar", datos);
        Assert.Equal(HttpStatusCode.Redirect, cambio.StatusCode);
        using var sesionAnterior = await Facturador.GetAsync("/Usuarios");
        Assert.Contains("Login", sesionAnterior.Headers.Location!.OriginalString);
        using var entrar = await EntrarAsync(Facturador, u.Email!, "SoloPruebas!2026");
        Assert.Equal(HttpStatusCode.Redirect, entrar.StatusCode);
        using var autorizado = await Facturador.GetAsync("/Usuarios");
        Assert.Equal(HttpStatusCode.OK, autorizado.StatusCode);
    }

    [Fact]
    public async Task NoSeAdmiteRestablecerLaClavePropiaSinIndicarLaActual()
    {
        var u = await UsuarioAsync("administrador@nexofel.test");
        var datos = Operacion(u); datos["ClaveTemporal"] = Temporal; datos["ConfirmarClave"] = Temporal;
        using var respuesta = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/RestablecerClave", datos);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(u.PasswordHash, (await UsuarioAsync(u.Email!)).PasswordHash);
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
    }

    [Theory]
    [InlineData("/Identity/Account/Manage/Email")]
    [InlineData("/Identity/Account/Manage/ChangePassword")]
    public async Task RutasPredeterminadasNoPermitenCambiosSinAuditoria(string ruta)
    {
        var u = await UsuarioAsync("administrador@nexofel.test");
        var datos = await PrepararFormularioAsync(Administrador, "/", new Dictionary<string,string>
        {
            ["Input.NewEmail"] = "no-autorizado@nexofel.test", ["Input.OldPassword"] = "SoloPruebas!2026",
            ["Input.NewPassword"] = Temporal, ["Input.ConfirmPassword"] = Temporal
        });
        using var respuesta = await Administrador.PostAsync(ruta, new FormUrlEncodedContent(datos));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, respuesta.StatusCode);
        Assert.Equal(u.PasswordHash, (await UsuarioAsync(u.Email!)).PasswordHash);
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
    }

    [Fact]
    public async Task ServicioRevalidaAlOperadorAunqueSeIntenteEvitarElControlador()
    {
        var u = await UsuarioAsync("facturador@nexofel.test");
        using var scope = App.Services.CreateScope();
        var servicio = scope.ServiceProvider.GetRequiredService<ServicioUsuarios>();
        var r = await servicio.CrearAsync(new UsuarioCrearViewModel
            { Correo = Correo, Rol = "Administrador", ClaveTemporal = Temporal, ConfirmarClave = Temporal }, u.Id, default);
        Assert.False(r.Correcto);
        Assert.Equal(2, await LeerDbAsync(db => db.Users.CountAsync()));
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
    }

    [Fact]
    public async Task PaginacionYBusquedaNoRepitenCuentasNiExponenHashes()
    {
        await ConDbAsync(async db =>
        {
            for (var i = 0; i < 28; i++)
                db.Users.Add(new IdentityUser { Id = Guid.NewGuid().ToString(), UserName = $"pagina{i:00}@nexofel.test", Email = $"pagina{i:00}@nexofel.test" });
            await db.SaveChangesAsync();
        });
        using var scope = App.Services.CreateScope();
        var servicio = scope.ServiceProvider.GetRequiredService<ServicioUsuarios>();
        var primera = await servicio.ListarAsync(null, 1, default);
        var segunda = await servicio.ListarAsync(null, 2, default);
        Assert.Equal(30, primera.Total); Assert.Equal(25, primera.Usuarios.Count); Assert.Equal(5, segunda.Usuarios.Count);
        Assert.Empty(primera.Usuarios.Select(u => u.Id).Intersect(segunda.Usuarios.Select(u => u.Id)));
        var filtrado = await servicio.ListarAsync("pagina27", 99, default);
        Assert.Single(filtrado.Usuarios); Assert.Equal(1, filtrado.Pagina);
        using var pagina = await Administrador.GetAsync("/Usuarios");
        Assert.DoesNotContain((await UsuarioAsync("administrador@nexofel.test")).PasswordHash!, await pagina.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ReiniciarNoRecreaElCorreoAnteriorDelAdministradorNiCambiaSuClave()
    {
        var u = await UsuarioAsync("administrador@nexofel.test");
        var datos = Operacion(u); datos["Correo"] = "admin.renombrado@nexofel.test"; datos["Rol"] = "Administrador";
        using var cambio = await EnviarFormularioAsync(Administrador, $"/Usuarios/Editar/{u.Id}", "/Usuarios/Editar", datos);
        Assert.Equal(HttpStatusCode.Redirect, cambio.StatusCode);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            { ["SeedAdmin:Email"] = u.Email, ["SeedAdmin:Password"] = Temporal }).Build();
        await InicializadorDesarrollo.InicializarAsync(App.Services, config);
        Assert.Equal(2, await LeerDbAsync(db => db.Users.CountAsync()));
        Assert.False(await LeerDbAsync(db => db.Users.AnyAsync(x => x.Email == u.Email)));
        Assert.Equal(u.PasswordHash, (await UsuarioAsync("admin.renombrado@nexofel.test")).PasswordHash);
    }

    [Fact]
    public async Task ReiniciarNoReasignaRolesNiReactivaUnaCuentaExistente()
    {
        var u = await UsuarioAsync("facturador@nexofel.test");
        var datos = Operacion(u); datos["Activar"] = "false";
        using var baja = await EnviarFormularioAsync(Administrador, $"/Usuarios/Detalle/{u.Id}", "/Usuarios/Estado", datos);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            { ["SeedAdmin:Email"] = u.Email, ["SeedAdmin:Password"] = Temporal }).Build();
        await InicializadorDesarrollo.InicializarAsync(App.Services, config);
        Assert.False(await LeerDbAsync(db => db.SeguridadUsuarios.Where(x => x.UsuarioId == u.Id).Select(x => x.Activo).SingleAsync()));
        using var scope = App.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().IsInRoleAsync(await UsuarioAsync(u.Email!), "Administrador"));
        Assert.Equal(u.PasswordHash, (await UsuarioAsync(u.Email!)).PasswordHash);
    }

    [Fact]
    public async Task MotivoDeRestablecimientoNoPuedeCopiarLaClaveTemporalALaAuditoria()
    {
        var u = await UsuarioAsync("facturador@nexofel.test");
        var datos = Operacion(u); datos["ClaveTemporal"] = Temporal; datos["ConfirmarClave"] = Temporal;
        datos["Motivo"] = "Solicitud de cambio: " + Temporal;
        using var r = await EnviarFormularioAsync(Administrador, $"/Usuarios/RestablecerClave/{u.Id}", "/Usuarios/RestablecerClave", datos);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, await LeerDbAsync(db => db.AuditoriaUsuarios.CountAsync()));
        Assert.Equal(u.PasswordHash, (await UsuarioAsync(u.Email!)).PasswordHash);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PrimerInicioEnBaseTemporalVaciaCreaAdministradorAtomicamente(bool claveValida)
    {
        // Solo la base aleatoria de esta fixture: no se utiliza DefaultConnection.
        await ConDbAsync(async db =>
        {
            await db.RangosComprobantesElectronicos.ExecuteDeleteAsync();
            await db.Users.ExecuteDeleteAsync();
        });
        const string correoInicial = "inicial@nexofel.test";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            { ["SeedAdmin:Email"] = correoInicial, ["SeedAdmin:Password"] = claveValida ? Temporal : "sinpolitica" }).Build();
        if (!claveValida)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => InicializadorDesarrollo.InicializarAsync(App.Services, config));
            Assert.Equal(0, await LeerDbAsync(db => db.Users.CountAsync()));
            return;
        }
        await InicializadorDesarrollo.InicializarAsync(App.Services, config);
        var u = await UsuarioAsync(correoInicial);
        using var scope = App.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().IsInRoleAsync(u, "Administrador"));
        Assert.Equal(1, await LeerDbAsync(db => db.Users.CountAsync()));
        using var cliente = App.CrearCliente();
        using var entrar = await EntrarAsync(cliente, correoInicial, Temporal);
        Assert.Equal(HttpStatusCode.Redirect, entrar.StatusCode);
        using var pagina = await cliente.GetAsync("/Usuarios");
        Assert.Equal(HttpStatusCode.OK, pagina.StatusCode);
    }
}
