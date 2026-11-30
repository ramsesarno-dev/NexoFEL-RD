using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;


namespace NexoFELRD.Web.Models.ViewModels;

public class FacturaCrearViewModel : IMonedaEntrada, IRevisionEntrada
{
    [StringLength(3)] public string Moneda { get; set; } = "DOP";
    public decimal TasaCambioDop { get; set; } = 1m;
    public bool ConfirmarMonedaManual { get; set; }
    public bool TratamientoParticular { get; set; }
    public int? RevisionFiscalId { get; set; }
    public IEnumerable<SelectListItem> Revisiones { get; set; } = [];
    [Required]
    [StringLength(2048)]
    public string TokenOperacion { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Seleccione un cliente.")]
    public int? ClienteId { get; set; }

    [Required(ErrorMessage = "Seleccione el tipo de comprobante.")]
    public TipoComprobante TipoComprobante { get; set; }
        = TipoComprobante.Consumo;

    [DataType(DataType.Date)]
    public DateTime FechaEmision { get; set; }
        = DateTime.Today;

    [MinLength(1, ErrorMessage = "La factura debe contener al menos un producto.")]
    public List<FacturaDetalleInputViewModel> Detalles { get; set; }
        = new();

    public IEnumerable<SelectListItem> Clientes { get; set; }
        = Enumerable.Empty<SelectListItem>();

    public IEnumerable<ProductoFacturaViewModel> Productos { get; set; }
        = Enumerable.Empty<ProductoFacturaViewModel>();

    public TipoPagoDgii TipoPago { get; set; }
    = TipoPagoDgii.Contado;

    public DateTime? FechaLimitePago { get; set; }

    public TipoIngresoDgii TipoIngreso { get; set; }
        = TipoIngresoDgii.OperacionesNoFinancieras;

    public byte IndicadorMontoGravado { get; set; }

    // Declaración del operador, no una certificación ni consulta al padrón DGII.
    [Display(Name = "Confirmo que el comprador es una entidad gubernamental que no realiza una actividad comercial.")]
    public bool ConfirmarDestinatarioGubernamental { get; set; }
}

public class ProductoFacturaViewModel
{
    public int Id { get; set; }

    public string Codigo { get; set; } = string.Empty;

    public string Nombre { get; set; } = string.Empty;

    public decimal Precio { get; set; }

    public decimal TasaItbis { get; set; }

    public byte IndicadorFacturacion { get; set; }

    public decimal Existencia { get; set; }

    public TipoItemDgii IndicadorBienOServicio { get; set; }

    public byte? UnidadMedidaCodigo { get; set; }
}
