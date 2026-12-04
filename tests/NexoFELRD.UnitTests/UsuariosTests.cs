using System.ComponentModel.DataAnnotations;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;

namespace NexoFELRD.UnitTests;

public class UsuariosTests
{
    [Theory]
    [InlineData("persona@example.com", true)]
    [InlineData("nombre.apellido+qa@example.test", true)]
    [InlineData(" PERSONA@example.com ", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("sin-arroba", false)]
    [InlineData("Nombre <persona@example.com>", false)]
    [InlineData("persona@localhost", false)]
    [InlineData("persona@example.com\r\n", false)]
    public void CorreoDebeSerUnaDireccionSinNombreVisibleNiControles(string? correo, bool valido) =>
        Assert.Equal(valido, ServicioUsuarios.CorreoValido(correo));

    [Theory]
    [InlineData("Administrador", true)]
    [InlineData("Facturador", true)]
    [InlineData("administrador", false)]
    [InlineData("SuperAdministrador", false)]
    [InlineData("Administrador,Facturador", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void RolesSeValidanConListaCerrada(string? rol, bool valido)
    {
        Assert.Equal(valido, RolesUsuarios.Valido(rol));
        Assert.Equal(valido, new RolUsuarioValidoAttribute().IsValid(rol));
    }

    [Fact]
    public void CrearExigeConfirmacionYNoAdmiteUnRolArbitrario()
    {
        var m = new UsuarioCrearViewModel { Correo = "qa@example.test", Rol = "Dueño", ClaveTemporal = "Temporal!2040", ConfirmarClave = "Otra!2040" };
        var errores = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(m, new ValidationContext(m), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(m.Rol)));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(m.ConfirmarClave)));
    }

    [Fact]
    public void EditarExigeVersionParaEvitarSobrescribirCambios()
    {
        var m = new UsuarioEditarViewModel { Id = "qa", Correo = "qa@example.test", Rol = RolesUsuarios.Facturador };
        var errores = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(m, new ValidationContext(m), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(m.Version)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(25, 1)]
    [InlineData(26, 2)]
    [InlineData(51, 3)]
    public void ListaSePaginaSinOcultarTotal(int total, int paginas) => Assert.Equal(paginas, new UsuariosIndexViewModel { Total = total }.Paginas);
}
