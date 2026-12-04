using System.ComponentModel.DataAnnotations;

namespace NexoFELRD.Web.Models;

public enum TipoIdentificacionFiscal
{
    Rnc = 1,
    Cedula = 2,
    Extranjero = 3
}

public enum TipoItemDgii
{
    Bien = 1,
    Servicio = 2
}

public enum TipoPagoDgii
{
    Contado = 1,
    Credito = 2,
    Gratuito = 3
}

public enum TipoIngresoDgii
{
    [Display(Name = "Operaciones no financieras")] OperacionesNoFinancieras = 1,
    [Display(Name = "Ingresos financieros")] IngresosFinancieros = 2,
    [Display(Name = "Ingresos extraordinarios")] IngresosExtraordinarios = 3,
    [Display(Name = "Arrendamientos")] Arrendamientos = 4,
    [Display(Name = "Venta de activo depreciable")] VentaActivoDepreciable = 5,
    [Display(Name = "Otros ingresos")] OtrosIngresos = 6
}

public enum FormaPagoDgii
{
    Efectivo = 1,
    ChequeTransferenciaDeposito = 2,
    TarjetaDebitoCredito = 3,
    VentaCredito = 4,
    BonoOCertificadoRegalo = 5,
    Permuta = 6,
    NotaCredito = 7,
    OtrasFormas = 8
}
