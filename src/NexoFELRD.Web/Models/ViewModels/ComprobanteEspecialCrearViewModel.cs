using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace NexoFELRD.Web.Models.ViewModels;

public sealed class ComprobanteEspecialCrearViewModel : IMonedaEntrada, IRevisionEntrada
{
    [StringLength(3)] public string Moneda { get; set; } = "DOP";
    public decimal TasaCambioDop { get; set; } = 1m;
    public bool ConfirmarMonedaManual { get; set; }
    public bool TratamientoParticular { get; set; }
    public int? RevisionFiscalId { get; set; }
    public IEnumerable<SelectListItem> Revisiones { get; set; } = [];
    [Required, StringLength(2048)] public string TokenOperacion { get; set; } = string.Empty;
    public TipoComprobante TipoComprobante { get; set; }
    [DataType(DataType.Date)] public DateTime FechaEmision { get; set; } = DateTime.Today;
    public TipoPagoDgii TipoPago { get; set; } = TipoPagoDgii.Contado;
    [DataType(DataType.Date)] public DateTime? FechaLimitePago { get; set; }
    public TipoIngresoDgii TipoIngreso { get; set; } = TipoIngresoDgii.OperacionesNoFinancieras;
    public byte IndicadorMontoGravado { get; set; }
    public int? ClienteId { get; set; }
    [StringLength(150)] public string? NombreContraparte { get; set; }
    [StringLength(20)] public string? IdentificacionFiscal { get; set; }
    [StringLength(20)] public string? IdentificadorExtranjero { get; set; }
    [StringLength(2)] public string? PaisCodigo { get; set; }
    [StringLength(100)] public string? Direccion { get; set; }
    [EmailAddress, StringLength(80)] public string? Correo { get; set; }
    [Required, StringLength(250)] public string MotivoOperacion { get; set; } = string.Empty;
    [StringLength(150)] public string? ResponsableGasto { get; set; }
    [StringLength(150)] public string? FundamentoFiscal { get; set; }
    [StringLength(80)] public string? ReferenciaSoporte { get; set; }
    [DataType(DataType.Date)] public DateTime? FechaVencimientoSoporte { get; set; }
    public bool ConfirmarProveedorNoRegistrado { get; set; }
    public bool ConfirmarEmisorJuridico { get; set; }
    public bool ConfirmarGastoLaboral { get; set; }
    public bool ConfirmarRegimenEspecial { get; set; }
    public bool ConfirmarExportacionBienes { get; set; }
    public bool ConfirmarNoResidente { get; set; }
    public bool ConfirmarRentaFuenteDominicana { get; set; }
    public bool ConfirmarSinConvenio { get; set; }
    [MinLength(1), MaxLength(100)] public List<LineaComprobanteEspecialViewModel> Detalles { get; set; } = [];
    public IEnumerable<SelectListItem> Clientes { get; set; } = [];
    public IEnumerable<SelectListItem> Paises { get; set; } = [];
    public IEnumerable<ProductoFacturaViewModel> Productos { get; set; } = [];
}

public sealed class LineaComprobanteEspecialViewModel
{
    [Range(1, int.MaxValue)] public int ProductoId { get; set; }
    [Range(typeof(decimal), "0.01", "999999.99")] public decimal Cantidad { get; set; } = 1m;
    [Range(typeof(decimal), "0", "999999999.9999")] public decimal PrecioUnitario { get; set; }
    public ConceptoRetencionEspecial? ConceptoRetencion { get; set; }
}
