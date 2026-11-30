using System.Data;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;

namespace NexoFELRD.Web.Services.ComprobantesEspeciales;

public sealed record ResultadoEmisionEspecial(Factura? Factura, IReadOnlyList<ErrorComprobante> Errores);

public sealed class ServicioEmisionEspecial(
    ApplicationDbContext db, IEnumerable<IReglaComprobanteEspecial> reglas,
    ProteccionEmision proteccion, ILogger<ServicioEmisionEspecial> logger, ServicioRevisionFiscal revisiones)
{
    private const decimal MaximoMonetario = 9999999999999999.99m;

    public async Task<ResultadoEmisionEspecial> EmitirAsync(
        ComprobanteEspecialCrearViewModel m, string usuarioId, string usuarioNombre,
        CancellationToken ct = default)
    {
        var errores = ValidarComun(m);
        var regla = reglas.SingleOrDefault(x => x.Tipo == m.TipoComprobante);
        if (regla is null) errores.Add(new(nameof(m.TipoComprobante), "No existe un flujo especializado para ese tipo."));
        if (errores.Count > 0) return new(null, errores);

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            Cliente? cliente = null;
            if (m.TipoComprobante == TipoComprobante.RegimenesEspeciales && m.ClienteId.HasValue)
                cliente = await db.Clientes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == m.ClienteId, ct);
            errores.AddRange(regla!.Validar(m, cliente));
            RevisionFiscal? revision = null;
            try
            {
                revision = await revisiones.ValidarAsync(m.RevisionFiscalId, m.TratamientoParticular, m.TipoComprobante,
                    cliente?.IdentificacionFiscal ?? m.IdentificadorExtranjero ?? m.IdentificacionFiscal,
                    m.PaisCodigo, m.FechaEmision, ct);
            }
            catch (InvalidOperationException ex) { errores.Add(new(nameof(m.RevisionFiscalId), ex.Message)); }
            if (cliente is not null && (cliente.Correo?.Trim().Length > 80 || cliente.Direccion?.Trim().Length > 100))
                errores.Add(new(nameof(m.ClienteId), "El correo o la dirección del cliente excede el límite del comprobante (80/100)."));

            var ids = m.Detalles.Select(x => x.ProductoId).Distinct().OrderBy(x => x).ToArray();
            var productos = await db.Productos
                .FromSqlRaw("SELECT * FROM [Productos] WITH (UPDLOCK, HOLDLOCK)")
                .Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id).ToDictionaryAsync(x => x.Id, ct);
            foreach (var linea in m.Detalles)
            {
                if (!productos.TryGetValue(linea.ProductoId, out var p) || !p.Activo)
                {
                    errores.Add(new("Detalles", "Una línea contiene un producto inexistente o inactivo."));
                    continue;
                }
                if (!Enum.IsDefined(p.IndicadorBienOServicio) ||
                    !CatalogosDgii.EsIndicadorFacturacionValido(p.IndicadorFacturacion) ||
                    !CatalogosDgii.EsUnidadMedidaValida(p.UnidadMedidaCodigo) ||
                    (p.IndicadorBienOServicio == TipoItemDgii.Bien && p.UnidadMedidaCodigo is null) ||
                    p.TasaItbis != CatalogosDgii.ObtenerTasaItbis(p.IndicadorFacturacion) ||
                    p.Precio < 0 || p.Precio > 999999999.9999m)
                    errores.Add(new("Detalles", $"Revisa la clasificación, unidad o precio de {p.Nombre} en el catálogo."));
                errores.AddRange(regla.ValidarLinea(linea, p));
                if (linea.ConceptoRetencion == ConceptoRetencionEspecial.CasoDocumentalAprobado &&
                    (!m.TratamientoParticular || revision?.TasaIsrAprobada == null))
                    errores.Add(new(nameof(m.RevisionFiscalId), "El concepto particular necesita tratamiento marcado y una revisión aprobada con tasa explícita."));
            }

            var efecto = ReglasComprobantesEspeciales.EfectoInventario(m.TipoComprobante);
            foreach (var grupo in m.Detalles.GroupBy(x => x.ProductoId))
            {
                if (!productos.TryGetValue(grupo.Key, out var p) || p.IndicadorBienOServicio != TipoItemDgii.Bien) continue;
                var resultante = p.Existencia + efecto * grupo.Sum(x => x.Cantidad);
                if (resultante < 0)
                    errores.Add(new("Detalles", $"No hay existencia suficiente de {p.Nombre}."));
                if (resultante > MaximoMonetario)
                    errores.Add(new("Detalles", $"La existencia resultante de {p.Nombre} excede el límite."));
            }
            if (errores.Count > 0) { await tx.RollbackAsync(ct); return new(null, errores); }

            var f = new Factura
            {
                TipoComprobante = m.TipoComprobante, Estado = EstadoFactura.Confirmada,
                NumeroInterno = Prefijo(m.TipoComprobante) + "-" + Guid.NewGuid().ToString("N")[..16],
                FechaEmision = m.FechaEmision.Date, TipoPago = m.TipoPago,
                FechaLimitePago = m.TipoPago == TipoPagoDgii.Credito ? m.FechaLimitePago?.Date : null,
                TipoIngreso = m.TipoIngreso, IndicadorMontoGravado = m.IndicadorMontoGravado,
                UsuarioId = usuarioId, ClienteId = cliente?.Id,
                RazonSocialComprador = ReglasComprobantesEspeciales.Texto(
                    cliente?.Nombre ?? (m.TipoComprobante == TipoComprobante.GastosMenores ? m.ResponsableGasto : m.NombreContraparte)),
                RncComprador = ReglasComprobantesEspeciales.Identificacion(cliente?.IdentificacionFiscal ?? m.IdentificacionFiscal),
                IdentificadorExtranjero = ReglasComprobantesEspeciales.Texto(m.IdentificadorExtranjero),
                DireccionComprador = ReglasComprobantesEspeciales.Texto(cliente?.Direccion ?? m.Direccion),
                CorreoComprador = ReglasComprobantesEspeciales.Texto(cliente?.Correo ?? m.Correo),
                PaisComprador = ReglasComprobantesEspeciales.Texto(m.PaisCodigo)?.ToUpperInvariant(),
                DatosEspeciales = new()
                {
                    PaisCodigo = ReglasComprobantesEspeciales.Texto(m.PaisCodigo)?.ToUpperInvariant(),
                    MotivoOperacion = m.MotivoOperacion.Trim(),
                    ResponsableGasto = m.TipoComprobante == TipoComprobante.GastosMenores
                        ? ReglasComprobantesEspeciales.Texto(m.ResponsableGasto) : null,
                    FundamentoFiscal = m.TipoComprobante == TipoComprobante.RegimenesEspeciales
                        ? ReglasComprobantesEspeciales.Texto(m.FundamentoFiscal) : null,
                    ReferenciaSoporte = ReglasComprobantesEspeciales.Texto(m.ReferenciaSoporte),
                    FechaVencimientoSoporte = m.TipoComprobante == TipoComprobante.RegimenesEspeciales
                        ? m.FechaVencimientoSoporte?.Date : null,
                    DeclaracionOperador = regla.Declaracion,
                    RegistradoUtc = DateTime.UtcNow
                }
            };
            var numero = 1;
            foreach (var entrada in m.Detalles)
            {
                var p = productos[entrada.ProductoId];
                var indicador = regla.Indicador(p);
                var tasa = CatalogosDgii.ObtenerTasaItbis(indicador);
                var precio = ReglasComprobantesEspeciales.EsAutogenerado(m.TipoComprobante)
                    ? entrada.PrecioUnitario : p.Precio;
                var importe = ReglasComprobantesEspeciales.Dinero(precio * entrada.Cantidad);
                var baseLinea = m.IndicadorMontoGravado == 1 && tasa > 0
                    ? ReglasComprobantesEspeciales.Dinero(importe / (1 + tasa / 100m)) : importe;
                var itbis = tasa == 0 ? 0m : m.IndicadorMontoGravado == 1
                    ? importe - baseLinea : ReglasComprobantesEspeciales.Dinero(baseLinea * tasa / 100m);
                var tasaIsr = entrada.ConceptoRetencion == ConceptoRetencionEspecial.CasoDocumentalAprobado
                    ? revision?.TasaIsrAprobada ?? throw new InvalidOperationException("El concepto particular necesita tasa aprobada.")
                    : regla.TasaIsr(entrada.ConceptoRetencion, m.FechaEmision);
                var detalle = new FacturaDetalle
                {
                    ProductoId = p.Id, NumeroLinea = numero++, CodigoProducto = p.Codigo,
                    NombreItem = p.Nombre, IndicadorBienOServicio = p.IndicadorBienOServicio,
                    UnidadMedidaCodigo = p.UnidadMedidaCodigo, Cantidad = entrada.Cantidad,
                    PrecioUnitario = precio, IndicadorFacturacion = indicador, TasaItbis = tasa,
                    Subtotal = baseLinea, Itbis = itbis, ConceptoRetencion = entrada.ConceptoRetencion,
                    TasaIsrRetencion = tasaIsr,
                    MontoIsrRetenido = ReglasComprobantesEspeciales.Dinero(baseLinea * tasaIsr / 100m),
                    MontoItbisRetenido = m.TipoComprobante == TipoComprobante.Compras ? itbis : 0m
                };
                f.Detalles.Add(detalle);
                switch (indicador)
                {
                    case 1: f.MontoGravado18 += baseLinea; break;
                    case 2: f.MontoGravado16 += baseLinea; break;
                    case 3: f.MontoGravado0 += baseLinea; break;
                    case 4: f.MontoExento += baseLinea; break;
                    default: errores.Add(new("Detalles", "El flujo especializado no admite montos no facturables.")); break;
                }
                f.Itbis += itbis;
                f.DatosEspeciales.TotalIsrRetenido += detalle.MontoIsrRetenido;
                f.DatosEspeciales.TotalItbisRetenido += detalle.MontoItbisRetenido;
            }
            f.Subtotal = f.MontoGravado18 + f.MontoGravado16 + f.MontoGravado0 + f.MontoExento;
            f.Total = f.Subtotal + f.Itbis;
            f.DatosEspeciales.MontoNetoPagar = f.Total - f.DatosEspeciales.TotalIsrRetenido - f.DatosEspeciales.TotalItbisRetenido;
            if (f.Total <= 0 || f.Total > MaximoMonetario || f.DatosEspeciales.MontoNetoPagar < 0 ||
                f.Detalles.Any(x => x.Subtotal <= 0 || x.Subtotal + x.Itbis > MaximoMonetario))
                errores.Add(new("Detalles", "Los importes deben ser positivos y no exceder los límites monetarios."));
            if (errores.Count > 0) { await tx.RollbackAsync(ct); return new(null, errores); }

            try { MonedaDocumento.Aplicar(f, m.Moneda, m.TasaCambioDop); }
            catch (InvalidOperationException ex) { await tx.RollbackAsync(ct); return new(null, [new(nameof(m.TasaCambioDop), ex.Message)]); }
            ServicioRevisionFiscal.GuardarInstantanea(f, revision);
            if (m.TratamientoParticular)
                f.DatosEspeciales!.DeclaracionOperador = "Operación con tratamiento particular respaldado por revisión documental interna; sin validación automática ante DGII.";
            else if (m.TipoPago == TipoPagoDgii.Credito)
                f.DatosEspeciales!.DeclaracionOperador = regla.Declaracion.Replace("compra ordinaria pagada en la fecha de emisión", "compra ordinaria a crédito") +
                    " Las retenciones registradas son previstas; los pagos y retenciones practicadas se documentan por separado.";

            var rango = await db.RangosComprobantesElectronicos
                .FromSqlInterpolated($@"
                    SELECT * FROM [RangosComprobantesElectronicos] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [TipoComprobante] = {(int)m.TipoComprobante}
                      AND [Activo] = 1 AND [FechaAutorizacion] <= {m.FechaEmision.Date}
                      AND [FechaVencimiento] >= {m.FechaEmision.Date}
                      AND [ProximaSecuencia] <= [SecuenciaFinal]")
                .OrderBy(x => x.FechaVencimiento).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (rango is null)
            {
                await tx.RollbackAsync(ct);
                return new(null, [new(nameof(m.TipoComprobante), $"No existe un rango E{(int)m.TipoComprobante} activo, vigente y con secuencias disponibles.")]);
            }
            f.ENCF = $"E{(int)m.TipoComprobante}{rango.ProximaSecuencia:D10}";
            if (f.ENCF.Length != 13) throw new InvalidOperationException("La secuencia no tiene 13 caracteres.");
            f.RangoComprobanteElectronicoId = rango.Id;
            f.FechaVencimientoSecuencia = rango.FechaVencimiento.Date;
            rango.ProximaSecuencia++;
            if (rango.ProximaSecuencia > rango.SecuenciaFinal) rango.Activo = false;

            foreach (var grupo in m.Detalles.GroupBy(x => x.ProductoId))
            {
                var p = productos[grupo.Key];
                if (efecto == 0 || p.IndicadorBienOServicio != TipoItemDgii.Bien) continue;
                var cantidad = grupo.Sum(x => x.Cantidad);
                var anterior = p.Existencia;
                p.Existencia += efecto * cantidad;
                db.MovimientosInventario.Add(new()
                {
                    ProductoId = p.Id, Factura = f,
                    Tipo = efecto > 0 ? TipoMovimiento.Entrada : TipoMovimiento.Salida,
                    Motivo = efecto > 0 ? MotivoMovimientoInventario.Compra : MotivoMovimientoInventario.Venta,
                    Cantidad = cantidad, ExistenciaAnterior = anterior, ExistenciaResultante = p.Existencia,
                    UsuarioId = usuarioId, UsuarioNombre = usuarioNombre, Fecha = DateTime.UtcNow,
                    Observacion = $"Movimiento automático por E{(int)m.TipoComprobante} {f.NumeroInterno}."
                });
            }
            proteccion.Vincular(f);
            ServicioPagosComprobante.PrepararContado(f, db, usuarioId);
            db.Facturas.Add(f);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(f, []);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            logger.LogError(ex, "No se pudo registrar el comprobante especializado {Tipo}.", m.TipoComprobante);
            return new(null, [new("", "No fue posible registrar el comprobante. No se confirmó la operación; vuelve a intentarlo con el mismo formulario.")]);
        }
    }

    public static List<ErrorComprobante> ValidarComun(ComprobanteEspecialCrearViewModel m)
    {
        var e = new List<ErrorComprobante>();
        if (MonedaDocumento.Validar(m.Moneda, m.TasaCambioDop, m.ConfirmarMonedaManual) is { } errorMoneda)
            e.Add(new(nameof(m.TasaCambioDop), errorMoneda));
        if (m.FechaEmision.Date < new DateTime(2025, 1, 1) || m.FechaEmision.Date > ReglasComprobantesEspeciales.Hoy)
            e.Add(new(nameof(m.FechaEmision), "La fecha debe estar entre 01/01/2025 y el día comercial actual."));
        if (m.TipoPago is not TipoPagoDgii.Contado and not TipoPagoDgii.Credito)
            e.Add(new(nameof(m.TipoPago), "Este flujo solo admite contado o crédito, no entregas gratuitas."));
        if (m.TipoPago == TipoPagoDgii.Credito &&
            (!m.FechaLimitePago.HasValue || m.FechaLimitePago.Value.Date < m.FechaEmision.Date))
            e.Add(new(nameof(m.FechaLimitePago), "Indica un vencimiento igual o posterior a la emisión."));
        if (!Enum.IsDefined(m.TipoIngreso))
            e.Add(new(nameof(m.TipoIngreso), "El tipo de ingreso no es válido."));
        if (m.IndicadorMontoGravado > 1 ||
            (m.TipoComprobante != TipoComprobante.Compras && m.IndicadorMontoGravado != 0))
            e.Add(new(nameof(m.IndicadorMontoGravado), "Solo E41 admite en este flujo precios con ITBIS incluido."));
        if (string.IsNullOrWhiteSpace(m.MotivoOperacion))
            e.Add(new(nameof(m.MotivoOperacion), "Describe la operación que respalda el comprobante."));
        if (m.Detalles is null || m.Detalles.Count is < 1 or > 100)
            e.Add(new("Detalles", "Agrega entre 1 y 100 líneas."));
        else foreach (var l in m.Detalles)
        {
            if (l.ProductoId <= 0 || l.Cantidad < 0.01m || l.Cantidad > 999999.99m ||
                l.Cantidad != decimal.Round(l.Cantidad, 2) ||
                l.PrecioUnitario < 0 || l.PrecioUnitario > 999999999.9999m ||
                l.PrecioUnitario != decimal.Round(l.PrecioUnitario, 4))
                e.Add(new("Detalles", "Revisa producto, cantidad (2 decimales) y precio (4 decimales) de cada línea."));
            if (ReglasComprobantesEspeciales.EsAutogenerado(m.TipoComprobante) && l.PrecioUnitario <= 0)
                e.Add(new("Detalles", "Registra el costo o importe real de cada compra o gasto; no se usa el precio de venta."));
        }
        return e;
    }

    private static string Prefijo(TipoComprobante tipo) => tipo switch
    {
        TipoComprobante.Compras => "COM", TipoComprobante.GastosMenores => "GME",
        TipoComprobante.RegimenesEspeciales => "REG", TipoComprobante.Exportaciones => "EXP", _ => "PEX"
    };
}
