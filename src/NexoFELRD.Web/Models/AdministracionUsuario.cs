using System.ComponentModel.DataAnnotations;

namespace NexoFELRD.Web.Models;

// Complementa Identity sin sustituir AspNetUsers ni cambiar identificadores históricos.
public sealed class SeguridadUsuario
{
    [Key, StringLength(450)] public string UsuarioId { get; set; } = "";
    public bool Activo { get; set; } = true;
    public bool DebeCambiarClave { get; set; }
}

public sealed class AuditoriaUsuario
{
    public long Id { get; set; }
    [Required, StringLength(450)] public string UsuarioId { get; set; } = "";
    [Required, StringLength(450)] public string OperadorId { get; set; } = "";
    [Required, StringLength(50)] public string Accion { get; set; } = "";
    [Required, StringLength(1000)] public string Detalle { get; set; } = "";
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}
