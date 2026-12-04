using System.ComponentModel.DataAnnotations;

namespace NexoFELRD.Web.Models;

// Instantánea adicional. No cambia catálogos ni reescribe comprobantes anteriores.
public sealed class DatosComprobanteEspecial
{
    public int FacturaId { get; set; }
    public Factura Factura { get; set; } = null!;
    [StringLength(2)] public string? PaisCodigo { get; set; }
    [StringLength(150)] public string? ResponsableGasto { get; set; }
    [Required, StringLength(250)] public string MotivoOperacion { get; set; } = string.Empty;
    [StringLength(150)] public string? FundamentoFiscal { get; set; }
    [StringLength(80)] public string? ReferenciaSoporte { get; set; }
    public DateTime? FechaVencimientoSoporte { get; set; }
    [Required, StringLength(500)] public string DeclaracionOperador { get; set; } = string.Empty;
    public DateTime RegistradoUtc { get; set; } = DateTime.UtcNow;
    public decimal TotalItbisRetenido { get; set; }
    public decimal TotalIsrRetenido { get; set; }
    public decimal MontoNetoPagar { get; set; }
}

// Catálogo cerrado de escenarios del prototipo; no admite porcentajes arbitrarios.
public enum ConceptoRetencionEspecial
{
    BienesOrdinarios = 1,
    ServiciosProfesionales = 2,
    ServiciosTecnicos = 3,
    Alquileres = 4,
    ServiciosGeneralesExterior = 5,
    ServiciosDigitalesExterior = 6,
    CasoDocumentalAprobado = 7
}
