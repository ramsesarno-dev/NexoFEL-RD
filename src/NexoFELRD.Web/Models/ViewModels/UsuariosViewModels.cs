using System.ComponentModel.DataAnnotations;
using NexoFELRD.Web.Services;

namespace NexoFELRD.Web.Models.ViewModels;

public sealed class UsuarioCrearViewModel
{
    [Required(ErrorMessage = "Escribe el correo."), EmailAddress(ErrorMessage = "El correo no es válido."), StringLength(256)]
    public string Correo { get; set; } = "";
    [Required, RolUsuarioValido] public string Rol { get; set; } = RolesUsuarios.Facturador;
    [Required(ErrorMessage = "Escribe una contraseña temporal."), StringLength(128, MinimumLength = 8), DataType(DataType.Password)]
    public string ClaveTemporal { get; set; } = "";
    [Required, Compare(nameof(ClaveTemporal), ErrorMessage = "Las contraseñas no coinciden."), DataType(DataType.Password)]
    public string ConfirmarClave { get; set; } = "";
}

public sealed class UsuarioEditarViewModel
{
    [Required, StringLength(450)] public string Id { get; set; } = "";
    [Required, StringLength(100)] public string Version { get; set; } = "";
    [Required(ErrorMessage = "Escribe el correo."), EmailAddress(ErrorMessage = "El correo no es válido."), StringLength(256)]
    public string Correo { get; set; } = "";
    [Required, RolUsuarioValido] public string Rol { get; set; } = RolesUsuarios.Facturador;
}

public class UsuarioOperacionViewModel
{
    [Required, StringLength(450)] public string Id { get; set; } = "";
    [Required, StringLength(100)] public string Version { get; set; } = "";
    [Required(ErrorMessage = "Explica el motivo."), StringLength(250, MinimumLength = 10, ErrorMessage = "El motivo debe tener entre 10 y 250 caracteres.")]
    public string Motivo { get; set; } = "";
}

public sealed class UsuarioEstadoViewModel : UsuarioOperacionViewModel
{
    public bool Activar { get; set; }
}

public sealed class UsuarioClaveViewModel : UsuarioOperacionViewModel
{
    public string Correo { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8), DataType(DataType.Password)] public string ClaveTemporal { get; set; } = "";
    [Required, Compare(nameof(ClaveTemporal), ErrorMessage = "Las contraseñas no coinciden."), DataType(DataType.Password)]
    public string ConfirmarClave { get; set; } = "";
}

public sealed class CambiarClaveViewModel
{
    [Required, StringLength(128), DataType(DataType.Password)] public string ClaveActual { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8), DataType(DataType.Password)] public string ClaveNueva { get; set; } = "";
    [Required, Compare(nameof(ClaveNueva), ErrorMessage = "Las contraseñas no coinciden."), DataType(DataType.Password)]
    public string ConfirmarClave { get; set; } = "";
    public bool Obligatorio { get; set; }
}

public sealed class UsuarioFilaViewModel
{
    public string Id { get; set; } = "";
    public string Correo { get; set; } = "";
    public string Rol { get; set; } = "Sin rol";
    public bool Activo { get; set; }
    public bool DebeCambiarClave { get; set; }
    public DateTimeOffset? BloqueadoHasta { get; set; }
    public bool Bloqueado => BloqueadoHasta > DateTimeOffset.UtcNow;
}

public sealed class UsuariosIndexViewModel
{
    public string? Buscar { get; set; }
    public int Pagina { get; set; } = 1;
    public int Total { get; set; }
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / 25m));
    public List<UsuarioFilaViewModel> Usuarios { get; set; } = [];
}

public sealed class UsuarioDetalleViewModel
{
    public UsuarioFilaViewModel Usuario { get; set; } = new();
    public string Version { get; set; } = "";
    public List<AuditoriaUsuario> Historial { get; set; } = [];
}

public sealed class RolUsuarioValidoAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => value is string rol && RolesUsuarios.Valido(rol);
    public override string FormatErrorMessage(string name) => "Selecciona Administrador o Facturador.";
}
