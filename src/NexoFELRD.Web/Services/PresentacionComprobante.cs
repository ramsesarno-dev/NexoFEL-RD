using NexoFELRD.Web.Models;

namespace NexoFELRD.Web.Services;

// Solo presentación: conserva la clasificación y los importes históricos.
public static class PresentacionComprobante
{
    public static string Pais(string codigo) =>
        ComprobantesEspeciales.ReglasComprobantesEspeciales.Paises.TryGetValue(codigo, out var nombre)
            ? $"{nombre} ({codigo})" : codigo;

    public static string ClasificacionLinea(TipoComprobante tipoOriginal, byte indicador) => tipoOriginal switch
    {
        TipoComprobante.GastosMenores => "Gasto sin transparentar ITBIS",
        TipoComprobante.PagosExterior => "Sin ITBIS en este flujo",
        _ => CatalogosDgii.IndicadoresFacturacion.TryGetValue(indicador, out var nombre)
            ? nombre : "Clasificación no registrada"
    };

    public static string Concepto(ConceptoRetencionEspecial? concepto) => concepto switch
    {
        ConceptoRetencionEspecial.BienesOrdinarios => "Bienes ordinarios",
        ConceptoRetencionEspecial.ServiciosProfesionales => "Servicios profesionales",
        ConceptoRetencionEspecial.ServiciosTecnicos => "Servicios técnicos",
        ConceptoRetencionEspecial.Alquileres => "Alquileres",
        ConceptoRetencionEspecial.ServiciosGeneralesExterior => "Servicios generales al exterior",
        ConceptoRetencionEspecial.ServiciosDigitalesExterior => "Servicios digitales al exterior",
        _ => "Sin retención"
    };
}
