using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Models;

namespace NexoFELRD.IntegrationTests.Infraestructura;

public abstract class PruebaComprobanteEspecial : PruebaConSqlServer
{
    protected new static DateTime Hoy => NexoFELRD.Web.Services.ComprobantesEspeciales.ReglasComprobantesEspeciales.Hoy;
    protected new Task<AngleSharp.Dom.IDocument> ReporteAsync(DateTime? desde = null, DateTime? hasta = null) =>
        base.ReporteAsync(desde ?? Hoy, hasta ?? Hoy);
    protected async Task<Dictionary<string, string>> DatosEspecialAsync(TipoComprobante tipo, bool servicio = false)
    {
        var clienteId = 0;
        await ConDbAsync(async db =>
        {
            var p = await db.Productos.SingleAsync(x => x.Id == ProductoId);
            if (servicio) p.IndicadorBienOServicio = TipoItemDgii.Servicio;
            var usuario = await db.Users.FirstAsync();
            if (!await db.RangosComprobantesElectronicos.AnyAsync(x => x.TipoComprobante == tipo))
                db.RangosComprobantesElectronicos.Add(new()
                {
                    TipoComprobante = tipo, SecuenciaInicial = 1, SecuenciaFinal = 1000, ProximaSecuencia = 1,
                    FechaAutorizacion = Hoy.AddYears(-1), FechaVencimiento = Hoy.AddYears(1), Activo = true,
                    UsuarioId = usuario.Id, UsuarioNombre = usuario.UserName!
                });
            if (tipo == TipoComprobante.RegimenesEspeciales)
            {
                var cliente = new Cliente
                {
                    Nombre = "Entidad simulada para pruebas", IdentificacionFiscal = "400000005", Activo = true,
                    Direccion = "Dirección simulada", Correo = "prueba@example.test"
                };
                db.Clientes.Add(cliente); await db.SaveChangesAsync(); clienteId = cliente.Id;
            }
            await db.SaveChangesAsync();
        });
        var datos = new Dictionary<string, string>
        {
            ["TipoComprobante"] = ((int)tipo).ToString(CultureInfo.InvariantCulture),
            ["FechaEmision"] = Hoy.ToString("yyyy-MM-dd"), ["TipoPago"] = "1", ["TipoIngreso"] = "1",
            ["IndicadorMontoGravado"] = "0", ["MotivoOperacion"] = "Operación sintética; sin valor fiscal.",
            ["Detalles[0].ProductoId"] = ProductoId.ToString(CultureInfo.InvariantCulture),
            ["Detalles[0].Cantidad"] = "2", ["Detalles[0].PrecioUnitario"] = "100"
        };
        switch (tipo)
        {
            case TipoComprobante.Compras:
                datos["NombreContraparte"] = "Proveedor no registrado simulado";
                datos["IdentificacionFiscal"] = "400000005";
                datos["ConfirmarProveedorNoRegistrado"] = "true";
                datos["ConfirmarEmisorJuridico"] = "true";
                datos["Detalles[0].ConceptoRetencion"] = servicio ? "2" : "1";
                break;
            case TipoComprobante.GastosMenores:
                datos["ResponsableGasto"] = "Personal simulado"; datos["ConfirmarGastoLaboral"] = "true"; break;
            case TipoComprobante.RegimenesEspeciales:
                datos["ClienteId"] = clienteId.ToString(CultureInfo.InvariantCulture);
                datos["FundamentoFiscal"] = "Fundamento de demostración, no autorización real";
                datos["ReferenciaSoporte"] = "DEMO-E44"; datos["FechaVencimientoSoporte"] = Hoy.AddYears(1).ToString("yyyy-MM-dd");
                datos["ConfirmarRegimenEspecial"] = "true"; break;
            case TipoComprobante.Exportaciones:
            case TipoComprobante.PagosExterior:
                datos["NombreContraparte"] = "Entidad extranjera simulada"; datos["IdentificadorExtranjero"] = "DEMO-EXTERIOR";
                datos["PaisCodigo"] = "US"; datos["Direccion"] = "Dirección extranjera simulada";
                if (tipo == TipoComprobante.Exportaciones)
                {
                    datos["ReferenciaSoporte"] = "DEMO-EXPORTACION"; datos["ConfirmarExportacionBienes"] = "true";
                }
                else
                {
                    datos["ConfirmarNoResidente"] = "true"; datos["ConfirmarRentaFuenteDominicana"] = "true";
                    datos["ConfirmarSinConvenio"] = "true"; datos["Detalles[0].ConceptoRetencion"] = "5";
                }
                break;
        }
        return datos;
    }
    protected Task<HttpResponseMessage> EmitirEspecialAsync(TipoComprobante tipo, Dictionary<string, string> datos, HttpClient? cliente = null) =>
        EnviarFormularioAsync(cliente ?? Administrador, $"/Comprobantes/E{(int)tipo}", $"/Comprobantes/E{(int)tipo}", datos);
    protected Task<Factura> DocumentoEspecialAsync(TipoComprobante tipo) => LeerDbAsync(db =>
        db.Facturas.AsNoTracking().Include(x => x.Detalles).Where(x => x.TipoComprobante == tipo).OrderByDescending(x => x.Id).FirstAsync());
    protected async Task SinEmisionAsync(TipoComprobante tipo, long proxima = 1)
    {
        Assert.Equal(0, await LeerDbAsync(db => db.Facturas.CountAsync()));
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
        Assert.Equal(20m, await LeerDbAsync(db => db.Productos.Where(x => x.Id == ProductoId).Select(x => x.Existencia).SingleAsync()));
        Assert.Equal(proxima, await LeerDbAsync(db => db.RangosComprobantesElectronicos.Where(x => x.TipoComprobante == tipo)
            .Select(x => x.ProximaSecuencia).SingleAsync()));
    }
    protected static void Correcta(HttpResponseMessage r) => Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
}
