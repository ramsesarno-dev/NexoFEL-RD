using System.ComponentModel.DataAnnotations;

namespace NexoFELRD.Web.Models;

public sealed class PagoComprobante
{
    public long Id { get; set; }
    public int FacturaId { get; set; }
    public Factura Factura { get; set; } = null!;
    public Guid ClaveOperacion { get; set; }
    [Required, StringLength(64)] public string Huella { get; set; } = "";
    public DateTime FechaPago { get; set; }
    public decimal BrutoDop { get; set; }
    public decimal ItbisRetenidoDop { get; set; }
    public decimal IsrRetenidoDop { get; set; }
    public decimal NetoDop { get; set; }
    [Required, StringLength(120)] public string Referencia { get; set; } = "";
    [Required, StringLength(450)] public string UsuarioId { get; set; } = "";
    public DateTime RegistradoUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AnuladoUtc { get; set; }
    [StringLength(450)] public string? UsuarioAnulacion { get; set; }
    [StringLength(250)] public string? MotivoAnulacion { get; set; }
}

public sealed class RevisionFiscal
{
    public int Id { get; set; }
    public TipoComprobante TipoComprobante { get; set; }
    [Required, StringLength(20)] public string IdentificacionContraparte { get; set; } = "";
    [Required, StringLength(150)] public string NombreContraparte { get; set; } = "";
    [StringLength(2)] public string? PaisCodigo { get; set; }
    [Required, StringLength(500)] public string Fundamento { get; set; } = "";
    [Required, StringLength(120)] public string ReferenciaSoporte { get; set; } = "";
    [StringLength(500)] public string? UrlFuente { get; set; }
    public DateTime VigenteDesde { get; set; }
    public DateTime VigenteHasta { get; set; }
    // Solo parametriza ISR para E41/E47. No es un motor tributario universal.
    public decimal? TasaIsrAprobada { get; set; }
    public EstadoRevisionFiscal Estado { get; set; } = EstadoRevisionFiscal.Pendiente;
    public byte[]? SoportePdf { get; set; }
    [StringLength(100)] public string? NombreSoporte { get; set; }
    [StringLength(64)] public string? Sha256Soporte { get; set; }
    [Required, StringLength(450)] public string UsuarioSolicitante { get; set; } = "";
    public DateTime RegistradoUtc { get; set; } = DateTime.UtcNow;
    [StringLength(450)] public string? UsuarioRevisor { get; set; }
    public DateTime? RevisadoUtc { get; set; }
    [StringLength(500)] public string? MotivoDecision { get; set; }
}

public enum EstadoRevisionFiscal { Pendiente = 1, AprobadaInternamente = 2, Rechazada = 3 }
