using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.IntegrationTests.Infraestructura;
using NexoFELRD.Web.Models;

namespace NexoFELRD.IntegrationTests;

public class CatalogosInventarioTests : PruebaConSqlServer
{
    [Theory]
    [InlineData("Administrador")]
    [InlineData("Facturador")]
    public async Task ClienteSeCreaEditaBuscaYDesactivaSinBorrarlo(string rol)
    {
        var clienteHttp = rol == "Administrador" ? Administrador : Facturador;
        var datos = new Dictionary<string, string> {
            ["Nombre"] = "  Cliente de QA  ", ["IdentificacionFiscal"] = "400000005",
            ["Correo"] = "qa@example.test", ["Telefono"] = "8295551234", ["Direccion"] = "Dirección simulada"
        };
        using var crear = await EnviarFormularioAsync(clienteHttp, "/Clientes/Crear", "/Clientes/Crear", datos);
        Assert.Equal(HttpStatusCode.Redirect, crear.StatusCode);
        var cliente = await LeerDbAsync(db => db.Clientes.AsNoTracking().SingleAsync());
        Assert.Equal("Cliente de QA", cliente.Nombre); Assert.Equal("829-555-1234", cliente.Telefono);
        datos["Id"] = cliente.Id.ToString(CultureInfo.InvariantCulture);
        datos["Nombre"] = "Cliente corregido QA"; datos["Activo"] = "false"; datos["FechaCreacion"] = "2000-01-01";
        using var editar = await EnviarFormularioAsync(clienteHttp, $"/Clientes/Editar/{cliente.Id}",
            $"/Clientes/Editar/{cliente.Id}", datos);
        Assert.Equal(HttpStatusCode.Redirect, editar.StatusCode);
        var actualizado = await LeerDbAsync(db => db.Clientes.AsNoTracking().SingleAsync());
        Assert.Equal("Cliente corregido QA", actualizado.Nombre);
        Assert.True(actualizado.Activo); Assert.Equal(cliente.FechaCreacion, actualizado.FechaCreacion);
        using var buscar = await clienteHttp.GetAsync("/Clientes?buscar=corregido");
        Assert.Contains("Cliente corregido QA", await buscar.Content.ReadAsStringAsync());
        using var desactivar = await EnviarFormularioAsync(clienteHttp, "/Clientes",
            $"/Clientes/CambiarEstado/{cliente.Id}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, desactivar.StatusCode);
        Assert.False(await LeerDbAsync(db => db.Clientes.Select(x => x.Activo).SingleAsync()));
        Assert.Equal(1, await LeerDbAsync(db => db.Clientes.CountAsync()));
    }

    [Fact]
    public async Task ClienteDuplicadoOInvalidoNoSeGuarda()
    {
        var datos = new Dictionary<string, string> { ["Nombre"] = "QA", ["IdentificacionFiscal"] = "400000005" };
        using var primero = await EnviarFormularioAsync(Administrador, "/Clientes/Crear", "/Clientes/Crear", datos);
        Assert.Equal(HttpStatusCode.Redirect, primero.StatusCode);
        using var duplicado = await EnviarFormularioAsync(Administrador, "/Clientes/Crear", "/Clientes/Crear", datos);
        Assert.Equal(HttpStatusCode.OK, duplicado.StatusCode);
        Assert.Contains("Ya existe", await duplicado.Content.ReadAsStringAsync());
        datos["IdentificacionFiscal"] = ""; datos["Correo"] = "no-es-correo";
        using var invalido = await EnviarFormularioAsync(Facturador, "/Clientes/Crear", "/Clientes/Crear", datos);
        Assert.Equal(HttpStatusCode.OK, invalido.StatusCode);
        Assert.Equal(1, await LeerDbAsync(db => db.Clientes.CountAsync()));
    }

    [Theory]
    [InlineData(TipoItemDgii.Bien, "5", 1)]
    [InlineData(TipoItemDgii.Servicio, "0", 0)]
    public async Task AltaDeProductoOServicioRegistraSoloElInventarioQueCorresponde(TipoItemDgii tipo, string inicial, int movimientos)
    {
        var datos = DatosProducto(); datos["IndicadorBienOServicio"] = ((int)tipo).ToString(CultureInfo.InvariantCulture);
        datos["ExistenciaInicial"] = inicial; datos["TasaItbis"] = "99"; datos["Existencia"] = "999";
        using var r = await EnviarFormularioAsync(Administrador, "/Productos/Crear", "/Productos/Crear", datos);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var producto = await LeerDbAsync(db => db.Productos.AsNoTracking().SingleAsync(x => x.Codigo == "QA-NUEVO"));
        Assert.Equal(18m, producto.TasaItbis);
        Assert.Equal(decimal.Parse(inicial, CultureInfo.InvariantCulture), producto.Existencia);
        var lista = await LeerDbAsync(db => db.MovimientosInventario.Where(x => x.ProductoId == producto.Id).ToListAsync());
        Assert.Equal(movimientos, lista.Count);
        if (movimientos > 0)
        {
            Assert.Equal(MotivoMovimientoInventario.InventarioInicial, lista[0].Motivo);
            Assert.Equal(0m, lista[0].ExistenciaAnterior); Assert.Equal(5m, lista[0].ExistenciaResultante);
        }
        datos["Id"] = producto.Id.ToString(CultureInfo.InvariantCulture);
        datos["Precio"] = "12.5000"; datos["ExistenciaActual"] = "999"; datos["ExistenciaInicial"] = "999";
        using var editar = await EnviarFormularioAsync(Administrador, $"/Productos/Editar/{producto.Id}",
            $"/Productos/Editar/{producto.Id}", datos);
        Assert.Equal(HttpStatusCode.Redirect, editar.StatusCode);
        var final = await LeerDbAsync(db => db.Productos.AsNoTracking().SingleAsync(x => x.Id == producto.Id));
        Assert.Equal(12.5m, final.Precio); Assert.Equal(producto.Existencia, final.Existencia);
        Assert.Equal(movimientos, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }

    [Fact]
    public async Task ProductoConExistenciasNoSeDesactivaNiSeConvierteEnServicio()
    {
        using var estado = await EnviarFormularioAsync(Administrador, "/Productos",
            $"/Productos/CambiarEstado/{ProductoId}", new Dictionary<string, string>());
        Assert.Equal(HttpStatusCode.Redirect, estado.StatusCode);
        Assert.True(await LeerDbAsync(db => db.Productos.Where(x => x.Id == ProductoId).Select(x => x.Activo).SingleAsync()));
        var datos = DatosProducto(); datos["Id"] = ProductoId.ToString(CultureInfo.InvariantCulture);
        datos["Codigo"] = "QA-PROD-01"; datos["IndicadorBienOServicio"] = "2";
        using var editar = await EnviarFormularioAsync(Administrador, $"/Productos/Editar/{ProductoId}",
            $"/Productos/Editar/{ProductoId}", datos);
        Assert.Equal(HttpStatusCode.OK, editar.StatusCode);
        Assert.Equal(TipoItemDgii.Bien, await LeerDbAsync(db => db.Productos.Where(x => x.Id == ProductoId)
            .Select(x => x.IndicadorBienOServicio).SingleAsync()));
        Assert.Equal(20m, await ExistenciaAsync());
    }

    [Fact]
    public async Task MovimientosManualesConservanLaCadenaDeExistenciasYNoPermitenSaldoNegativo()
    {
        foreach (var paso in new[] { (1, 2, "5", 25m), (2, 6, "2", 23m), (3, 9, "1", 24m), (4, 10, "4", 20m) })
        {
            using var r = await MovimientoAsync(paso.Item1, paso.Item2, paso.Item3);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode); Assert.Equal(paso.Item4, await ExistenciaAsync());
            var ultimo = await LeerDbAsync(db => db.MovimientosInventario.OrderByDescending(x => x.Id).FirstAsync());
            Assert.Equal(paso.Item4, ultimo.ExistenciaResultante);
            Assert.Equal("administrador@nexofel.test", ultimo.UsuarioNombre);
            Assert.Null(ultimo.FacturaId);
        }
        using var insuficiente = await MovimientoAsync(2, 6, "21");
        Assert.Equal(HttpStatusCode.OK, insuficiente.StatusCode);
        Assert.Equal(20m, await ExistenciaAsync());
        Assert.Equal(4, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }

    [Theory]
    [InlineData(1, 4, "1")]
    [InlineData(2, 2, "1")]
    [InlineData(1, 2, "-1")]
    [InlineData(1, 2, "1.001")]
    [InlineData(999, 2, "1")]
    public async Task MovimientoInvalidoNoAlteraSaldoNiAuditoria(int tipo, int motivo, string cantidad)
    {
        using var r = await MovimientoAsync(tipo, motivo, cantidad);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(20m, await ExistenciaAsync());
        Assert.Equal(0, await LeerDbAsync(db => db.MovimientosInventario.CountAsync()));
    }

    private Task<decimal> ExistenciaAsync() => LeerDbAsync(db => db.Productos.Where(x => x.Id == ProductoId)
        .Select(x => x.Existencia).SingleAsync());
    private Task<HttpResponseMessage> MovimientoAsync(int tipo, int motivo, string cantidad) =>
        EnviarFormularioAsync(Administrador, "/Inventario/Registrar", "/Inventario/Registrar", new Dictionary<string, string>
        {
            ["ProductoId"] = ProductoId.ToString(CultureInfo.InvariantCulture), ["Tipo"] = tipo.ToString(CultureInfo.InvariantCulture),
            ["Motivo"] = motivo.ToString(CultureInfo.InvariantCulture), ["Cantidad"] = cantidad, ["Observacion"] = "Movimiento sintético QA"
        });
    private static Dictionary<string, string> DatosProducto() => new()
    {
        ["Codigo"] = " qa-nuevo ", ["Nombre"] = "Producto de QA", ["Precio"] = "100", ["IndicadorFacturacion"] = "1",
        ["IndicadorBienOServicio"] = "1", ["UnidadMedidaCodigo"] = "43", ["ExistenciaInicial"] = "0"
    };
}
