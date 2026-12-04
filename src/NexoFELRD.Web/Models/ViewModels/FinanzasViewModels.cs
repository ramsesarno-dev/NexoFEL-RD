using System.ComponentModel.DataAnnotations;

namespace NexoFELRD.Web.Models.ViewModels;

public interface IMonedaEntrada
{
    string Moneda { get; set; }
    decimal TasaCambioDop { get; set; }
    bool ConfirmarMonedaManual { get; set; }
}
public interface IRevisionEntrada
{
    bool TratamientoParticular { get; set; }
    int? RevisionFiscalId { get; set; }
    IEnumerable<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Revisiones { get; set; }
}

public sealed class PagoCrearViewModel
{
    public int FacturaId { get; set; }
    [Required, StringLength(2048)] public string TokenOperacion { get; set; } = "";
    [DataType(DataType.Date)] public DateTime FechaPago { get; set; }
    [Range(typeof(decimal), "0.01", "9999999999999999.99")] public decimal BrutoDop { get; set; }
    [Required, StringLength(120, MinimumLength = 3)] public string Referencia { get; set; } = "";
}

public sealed class CuentaComprobanteViewModel
{
    public Factura Factura { get; set; } = null!;
    public List<PagoComprobante> Pagos { get; set; } = [];
    public decimal BrutoAjustado { get; set; }
    public decimal ItbisPrevisto { get; set; }
    public decimal IsrPrevisto { get; set; }
    public decimal BrutoAplicado => Pagos.Where(p => p.AnuladoUtc == null).Sum(p => p.BrutoDop);
    public decimal ItbisPracticado => Pagos.Where(p => p.AnuladoUtc == null).Sum(p => p.ItbisRetenidoDop);
    public decimal IsrPracticado => Pagos.Where(p => p.AnuladoUtc == null).Sum(p => p.IsrRetenidoDop);
    public decimal NetoPagado => Pagos.Where(p => p.AnuladoUtc == null).Sum(p => p.NetoDop);
    public decimal Saldo => BrutoAjustado - BrutoAplicado;
    public decimal NetoPendiente => Math.Max(0, Saldo - Math.Max(0, ItbisPrevisto - ItbisPracticado) - Math.Max(0, IsrPrevisto - IsrPracticado));
    public bool RetencionesAConciliar => ItbisPracticado > ItbisPrevisto || IsrPracticado > IsrPrevisto;
    public string Estado => Saldo < 0 ? "Saldo a favor por conciliar" : Saldo == 0 ? "Saldada" : BrutoAplicado > 0 ? "Parcial" : "Pendiente";
    public PagoCrearViewModel NuevoPago { get; set; } = new();
}

public sealed class RevisionFiscalCrearViewModel
{
    public TipoComprobante TipoComprobante { get; set; }
    [Required, StringLength(20)] public string IdentificacionContraparte { get; set; } = "";
    [Required, StringLength(150)] public string NombreContraparte { get; set; } = "";
    [StringLength(2)] public string? PaisCodigo { get; set; }
    [Required, StringLength(500, MinimumLength = 20)] public string Fundamento { get; set; } = "";
    [Required, StringLength(120)] public string ReferenciaSoporte { get; set; } = "";
    [StringLength(500)] public string? UrlFuente { get; set; }
    [DataType(DataType.Date)] public DateTime VigenteDesde { get; set; }
    [DataType(DataType.Date)] public DateTime VigenteHasta { get; set; }
    [Range(typeof(decimal), "0", "100")] public decimal? TasaIsrAprobada { get; set; }
    public IFormFile? Soporte { get; set; }
}
