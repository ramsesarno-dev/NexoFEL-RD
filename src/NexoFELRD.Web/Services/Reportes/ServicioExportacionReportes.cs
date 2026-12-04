using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NexoFELRD.Web.Services.Reportes;

/// <summary>Exporta una proyección de lectura, sin acceder a la base ni recalcular comprobantes.</summary>
public static class ServicioExportacionReportes
{
    public const int LimiteDocumentos = 5000;
    public const string MimeExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relaciones = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-DO");
    private sealed record Campo(string Nombre, double Ancho = 22, int Estilo = 0);
    private sealed record Tabla(string Nombre, Campo[] Campos, List<object?[]> Filas);

    public static byte[] Excel(ReporteIndexViewModel modelo)
    {
        Validar(modelo);
        var tablas = TablasExcel(modelo);
        using var salida = new MemoryStream();
        using (var zip = new ZipArchive(salida, ZipArchiveMode.Create, true))
        {
            Xml(zip, "[Content_Types].xml", x =>
            {
                x.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                Vacio(x, "Default", ("Extension", "rels"), ("ContentType", "application/vnd.openxmlformats-package.relationships+xml"));
                Vacio(x, "Default", ("Extension", "xml"), ("ContentType", "application/xml"));
                Vacio(x, "Override", ("PartName", "/xl/workbook.xml"), ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"));
                Vacio(x, "Override", ("PartName", "/xl/styles.xml"), ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"));
                for (var i = 0; i < tablas.Length; i++)
                {
                    Vacio(x, "Override", ("PartName", $"/xl/worksheets/sheet{i + 1}.xml"),
                        ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"));
                    Vacio(x, "Override", ("PartName", $"/xl/tables/table{i + 1}.xml"),
                        ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml"));
                }
                x.WriteEndElement();
            });
            Xml(zip, "_rels/.rels", x =>
            {
                x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                Vacio(x, "Relationship", ("Id", "rId1"), ("Type", Relaciones + "/officeDocument"), ("Target", "xl/workbook.xml"));
                x.WriteEndElement();
            });
            Xml(zip, "xl/workbook.xml", x =>
            {
                x.WriteStartElement("workbook", Ns);
                x.WriteAttributeString("xmlns", "r", null, Relaciones);
                x.WriteStartElement("bookViews", Ns);
                Vacio(x, "workbookView", ("activeTab", "0"));
                x.WriteEndElement();
                x.WriteStartElement("sheets", Ns);
                for (var i = 0; i < tablas.Length; i++)
                {
                    x.WriteStartElement("sheet", Ns);
                    x.WriteAttributeString("name", tablas[i].Nombre);
                    x.WriteAttributeString("sheetId", (i + 1).ToString(Inv));
                    x.WriteAttributeString("r", "id", Relaciones, $"rId{i + 1}");
                    x.WriteEndElement();
                }
                x.WriteEndElement(); x.WriteEndElement();
            });
            Xml(zip, "xl/_rels/workbook.xml.rels", x =>
            {
                x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                for (var i = 0; i < tablas.Length; i++)
                    Vacio(x, "Relationship", ("Id", $"rId{i + 1}"), ("Type", Relaciones + "/worksheet"),
                        ("Target", $"worksheets/sheet{i + 1}.xml"));
                Vacio(x, "Relationship", ("Id", "estilos"), ("Type", Relaciones + "/styles"), ("Target", "styles.xml"));
                x.WriteEndElement();
            });
            Xml(zip, "xl/styles.xml", Estilos);
            for (var i = 0; i < tablas.Length; i++)
            {
                var tabla = tablas[i];
                var numero = i + 1;
                Xml(zip, $"xl/worksheets/sheet{numero}.xml", x => Hoja(x, tabla, modelo, numero));
                Xml(zip, $"xl/worksheets/_rels/sheet{numero}.xml.rels", x =>
                {
                    x.WriteStartElement("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships");
                    Vacio(x, "Relationship", ("Id", "tabla"), ("Type", Relaciones + "/table"),
                        ("Target", $"../tables/table{numero}.xml"));
                    x.WriteEndElement();
                });
                Xml(zip, $"xl/tables/table{numero}.xml", x => TablaNativa(x, tabla, numero));
            }
        }
        return salida.ToArray();
    }

    public static byte[] Pdf(ReporteIndexViewModel modelo)
    {
        Validar(modelo);
        var tablas = Tablas(modelo);
        // El detalle monetario y las retenciones se separan para conservar legibilidad.
        var documentos = tablas[1];
        int[] columnas = [1, 2, 3, 4, 6, 7, 12, 13];
        var tablasPdf = tablas.ToList();
        tablasPdf[1] = new("Documentos", columnas.Select(i => documentos.Campos[i]).ToArray(),
            documentos.Filas.Select(f => columnas.Select(i => f[i]).ToArray()).ToList());
        return Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(PageSizes.A4.Landscape());
            pagina.Margin(28);
            pagina.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(8).FontColor("#173349"));
            pagina.Header().BorderBottom(2).BorderColor("#14567C").PaddingBottom(9).Row(fila =>
            {
                fila.RelativeItem().Column(c =>
                {
                    c.Item().Text("NexoFEL RD | Reporte del período").FontSize(18).Bold().FontColor("#14567C");
                    c.Item().Text($"{modelo.Desde:dd/MM/yyyy} al {modelo.Hasta:dd/MM/yyyy} | {FiltroTipo(modelo)}");
                });
                fila.ConstantItem(155).AlignRight().Text("Moneda: DOP\nConsulta interna del prototipo").FontSize(8);
            });
            pagina.Content().PaddingTop(12).Column(c =>
            {
                c.Spacing(12);
                c.Item().Text("No equivale a cobros, utilidad, pagos realizados ni declaración tributaria. No acredita envío o aceptación ante DGII.")
                    .FontSize(8).FontColor("#607284");
                foreach (var tabla in tablasPdf)
                {
                    c.Item().EnsureSpace(70).Column(seccion =>
                    {
                        seccion.Item().PaddingBottom(5).Text(tabla.Nombre).FontSize(12).Bold().FontColor("#14567C");
                        seccion.Item().Table(t =>
                        {
                            t.ColumnsDefinition(cols =>
                            {
                                foreach (var campo in tabla.Campos) cols.RelativeColumn((float)Math.Clamp(campo.Ancho / 20, 0.65, 2));
                            });
                            t.Header(h =>
                            {
                                foreach (var campo in tabla.Campos)
                                    h.Cell().Background("#14567C").Padding(5).Text(campo.Nombre).FontColor("#FFFFFF").Bold();
                            });
                            if (tabla.Filas.Count == 0)
                                t.Cell().ColumnSpan((uint)tabla.Campos.Length).Padding(8).Text("Sin resultados para los filtros aplicados.");
                            for (var r = 0; r < tabla.Filas.Count; r++)
                                for (var j = 0; j < tabla.Campos.Length; j++)
                                {
                                    var valor = tabla.Filas[r][j];
                                    var celda = t.Cell().Background(r % 2 == 0 ? "#F0F5F8" : "#FFFFFF")
                                        .BorderBottom(0.5f).BorderColor("#D9E4EC").Padding(5);
                                    if (valor is decimal or int) celda = celda.AlignRight();
                                    celda.Text(TextoPdf(valor)).FontSize(8);
                                }
                        });
                    });
                }
            });
            pagina.Footer().PaddingTop(8).BorderTop(1).BorderColor("#D9E4EC").PaddingTop(5).Row(fila =>
            {
                fila.RelativeItem().Text("Reporte interno. Los anulados sin efecto fiscal no intervienen en los indicadores. Importes en DOP.").FontSize(7);
                fila.ConstantItem(90).AlignRight().Text(t =>
                {
                    t.Span("Página "); t.CurrentPageNumber(); t.Span(" de "); t.TotalPages();
                });
            });
        })).WithMetadata(new DocumentMetadata
        {
            Title = $"NexoFEL RD - Reporte {modelo.Desde:yyyy-MM-dd} a {modelo.Hasta:yyyy-MM-dd}",
            Author = "NexoFEL RD", Subject = "Reporte interno; no es una declaración tributaria"
        }).GeneratePdf();
    }

    private static void Validar(ReporteIndexViewModel modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        if (modelo.Documentos.Count > LimiteDocumentos)
            throw new ArgumentException("El reporte supera 5000 documentos.", nameof(modelo));
    }

    private static string FiltroTipo(ReporteIndexViewModel m) => m.TipoSeleccionado.HasValue
        ? ClasificadorComprobanteFiscal.ObtenerNombre(m.TipoSeleccionado.Value) : "Todos los comprobantes";
    private static string Estado(ReporteDocumentoViewModel d) => d.RevertidaPorNotaCredito
        ? "Revertida mediante nota" : d.Estado.ToString();
    private static bool EsCompra(ReporteDocumentoViewModel d) =>
        ClasificadorComprobanteFiscal.ObtenerCategoria(d.TipoComprobante, d.TipoComprobanteAfectado)
            is CategoriaReporteFiscal.Compra or CategoriaReporteFiscal.Gasto or CategoriaReporteFiscal.PagoExterior;
    private static decimal Signo(ReporteDocumentoViewModel d) => d.TieneEfectoFiscal
        ? ClasificadorComprobanteFiscal.ObtenerSigno(d.TipoComprobante) : 0;

    private static Tabla[] TablasExcel(ReporteIndexViewModel m)
    {
        var originales = Tablas(m);
        // Vista operativa: identificación, importes y estado antes de los datos técnicos.
        // No cambia las proyecciones del PDF ni los importes guardados.
        var documentos = new Tabla("Documentos",
        [
            new("Tipo", 8), new("e-NCF", 20), new("Fecha", 13, 4), new("Nombre", 34), new("Moneda", 10),
            new("Subtotal", 14, 2), new("ITBIS", 13, 2), new("No facturable", 16, 2), new("Total", 14, 2),
            new("Estado", 23), new("Número interno", 27), new("Operación", 23),
            new("ITBIS retenido", 16, 2), new("ISR retenido", 15, 2), new("Neto a pagar / ajustar", 21, 2),
            new("Importe ajustado", 19, 2), new("En el cálculo", 16), new("e-NCF afectado", 20),
            new("ID", 9), new("ID afectado", 13), new("Moneda original", 18),
            new("Tasa manual DOP", 20, 7), new("Total moneda original", 25, 2)
        ], m.Documentos.Select(d => new object?[]
        {
            (int)d.TipoComprobante, d.ENCF, d.FechaEmision, d.Comprador, "DOP",
            d.Subtotal, d.Itbis, d.MontoNoFacturable, d.Total, Estado(d), d.NumeroInterno,
            ClasificadorComprobanteFiscal.ObtenerNombreCategoria(ClasificadorComprobanteFiscal.ObtenerCategoria(d.TipoComprobante, d.TipoComprobanteAfectado)),
            d.ItbisRetenido, d.IsrRetenido,
            EsCompra(d) ? (d.Total - d.ItbisRetenido - d.IsrRetenido) * Signo(d) : null,
            d.Total * Signo(d), d.TieneEfectoFiscal ? "Sí" : "No", d.ENCFOriginal, d.Id, d.FacturaAfectadaId,
            d.MonedaOriginal, d.TasaCambioDop, d.TotalMonedaOriginal ?? d.Total
        }).ToList());
        return [documentos, originales[0], originales[2], originales[3], originales[4], originales[5]];
    }

    private static Tabla[] Tablas(ReporteIndexViewModel m)
    {
        var resumen = new Tabla("Resumen", [new("Indicador", 57), new("Valor", 65)],
        [
            ["Sistema", "NexoFEL RD | Reporte interno"], ["Desde", m.Desde], ["Hasta", m.Hasta],
            ["Tipo seleccionado", FiltroTipo(m)], ["Mostrar anulados sin efecto fiscal", m.IncluirAnuladas ? "Sí" : "No"],
            ["Moneda", "Peso dominicano (DOP)"], ["Facturación bruta", m.FacturacionBruta],
            ["Notas de débito (ventas)", m.NotasDebito], ["Notas de crédito (ventas)", m.NotasCredito],
            ["Facturación neta", m.VentasNetas], ["ITBIS neto de ventas", m.ItbisNeto],
            ["Monto no facturable neto", m.MontoNoFacturableNeto],
            ["Compras, gastos y exterior: bruto ajustado", m.ComprasYGastosNetos],
            ["ITBIS retenido ajustado", m.ItbisRetenidoNeto], ["ISR retenido ajustado", m.IsrRetenidoNeto],
            ["Neto a pagar / ajustar (compras, gastos y exterior)", m.NetoPagarComprasYGastos],
            ["Documentos con efecto fiscal", m.CantidadDocumentos],
            ["Documentos de ventas con efecto fiscal", m.CantidadDocumentosVenta],
            ["Anulados", m.CantidadAnulados], ["Revertidos mediante nota", m.CantidadRevertidos],
            ["Borradores", m.CantidadBorradores], ["Documentos en la descarga", m.Documentos.Count],
            ["Alcance", "Consulta interna; no acredita cobros, utilidad, pagos realizados, envío ni aceptación de DGII."],
            ["Criterio", "Los indicadores usan documentos con efecto fiscal. Las notas de crédito restan; las de débito suman."],
            ["Productos", "Cantidades facturadas de ventas y reintegros de inventario. E41, E43 y E47 no son ventas."],
            ["Bruto aplicado a pagos/reembolsos del período (DOP)", m.BrutoPagadoPeriodo],
            ["Neto pagado/reembolsado del período (DOP)", m.NetoPagadoPeriodo],
            ["ITBIS practicado en pagos del período (DOP)", m.ItbisPracticadoPeriodo],
            ["ISR practicado en pagos del período (DOP)", m.IsrPracticadoPeriodo],
            ["Criterio de pagos", "Solo registros activos por fecha de pago. Las retenciones de documentos son previstas; no se confunden con las practicadas al pagar. Sin declaraciones tributarias."]
        ]);
        var documentos = new Tabla("Documentos",
        [
            new("ID", 10), new("Número interno", 31), new("e-NCF", 21), new("Fecha", 14, 4),
            new("Tipo", 29), new("Categoría", 24), new("Contraparte", 45), new("Estado", 25),
            new("Efecto fiscal", 18), new("Subtotal", 19, 2), new("ITBIS", 19, 2),
            new("No facturable", 19, 2), new("Total bruto", 19, 2), new("Importe del cálculo", 21, 2),
            new("ITBIS retenido", 19, 2), new("ISR retenido", 19, 2), new("Neto a pagar / ajustar", 23, 2),
            new("ID afectado", 14), new("e-NCF afectado", 21)
        ], m.Documentos.Select(d => new object?[]
        {
            d.Id, d.NumeroInterno, d.ENCF, d.FechaEmision,
            ClasificadorComprobanteFiscal.ObtenerCodigo(d.TipoComprobante) + " - " + ClasificadorComprobanteFiscal.ObtenerNombre(d.TipoComprobante),
            ClasificadorComprobanteFiscal.ObtenerNombreCategoria(ClasificadorComprobanteFiscal.ObtenerCategoria(d.TipoComprobante, d.TipoComprobanteAfectado)),
            d.Comprador, Estado(d), d.TieneEfectoFiscal ? "Sí" : "No", d.Subtotal, d.Itbis, d.MontoNoFacturable,
            d.Total, d.Total * Signo(d), d.ItbisRetenido, d.IsrRetenido,
            EsCompra(d) ? (d.Total - d.ItbisRetenido - d.IsrRetenido) * Signo(d) : null,
            d.FacturaAfectadaId, d.ENCFOriginal
        }).ToList());
        var retenciones = new Tabla("Retenciones",
            [new("Número interno", 31), new("e-NCF", 21), new("Efecto fiscal", 16), new("Bruto ajustado", 20, 2),
             new("ITBIS retenido ajustado", 23, 2), new("ISR retenido ajustado", 23, 2), new("Neto a pagar / ajustar", 23, 2)],
            m.Documentos.Where(EsCompra).Select(d => new object?[]
            {
                d.NumeroInterno, d.ENCF, d.TieneEfectoFiscal ? "Sí" : "No", d.Total * Signo(d),
                d.ItbisRetenido * Signo(d), d.IsrRetenido * Signo(d),
                (d.Total - d.ItbisRetenido - d.IsrRetenido) * Signo(d)
            }).ToList());
        return
        [
            resumen, documentos, retenciones,
            new("Diario", [new("Fecha", 15, 4), new("Facturación bruta", 23, 2), new("Notas de débito", 23, 2),
                new("Notas de crédito", 23, 2), new("Facturación neta", 23, 2)],
                m.ResumenDiario.Select(d => new object?[] { d.Fecha, d.FacturacionBruta, d.NotasDebito, d.NotasCredito, d.VentasNetas }).ToList()),
            new("Tipos", [new("Código", 13), new("Tipo", 32), new("Categoría", 25), new("Cantidad", 15), new("Importe ajustado", 24, 2)],
                m.ResumenPorTipo.Select(d => new object?[] { d.Codigo, d.Nombre, d.Categoria, d.Cantidad, d.Monto }).ToList()),
            new("Productos", [new("Código", 20), new("Producto / servicio", 45), new("Cantidad facturada", 23, 3),
                new("Cantidad reintegrada", 23, 3), new("Cantidad neta", 23, 3)],
                m.Productos.Select(d => new object?[] { d.Codigo, d.Nombre, d.CantidadFacturada, d.CantidadDevuelta, d.CantidadNeta }).ToList())
        ];
    }

    private static void Xml(ZipArchive zip, string nombre, Action<XmlWriter> escribir)
    {
        using var stream = zip.CreateEntry(nombre, CompressionLevel.Optimal).Open();
        using var x = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false });
        x.WriteStartDocument(); escribir(x); x.WriteEndDocument();
    }
    private static void Vacio(XmlWriter x, string nombre, params (string Nombre, string Valor)[] atributos)
    {
        x.WriteStartElement(nombre, x.LookupPrefix(Ns) is not null ? Ns : null);
        foreach (var (n, v) in atributos) x.WriteAttributeString(n, v);
        x.WriteEndElement();
    }
    private static void Estilos(XmlWriter x)
    {
        x.WriteStartElement("styleSheet", Ns);
        x.WriteStartElement("numFmts", Ns); x.WriteAttributeString("count", "4");
        Vacio(x, "numFmt", ("numFmtId", "164"), ("formatCode", "#,##0.00;[Red](#,##0.00)"));
        Vacio(x, "numFmt", ("numFmtId", "165"), ("formatCode", "#,##0.00;[Red](#,##0.00)"));
        Vacio(x, "numFmt", ("numFmtId", "166"), ("formatCode", "dd/mm/yyyy"));
        Vacio(x, "numFmt", ("numFmtId", "167"), ("formatCode", "0.######"));
        x.WriteEndElement();
        x.WriteStartElement("fonts", Ns); x.WriteAttributeString("count", "3");
        foreach (var tipo in new[] { 0, 1, 2 })
        {
            x.WriteStartElement("font", Ns);
            Vacio(x, "sz", ("val", tipo == 2 ? "12" : "10")); Vacio(x, "name", ("val", "Arial"));
            if (tipo != 0) Vacio(x, "b");
            Vacio(x, "color", ("rgb", tipo == 2 ? "FF217346" : "FF202020"));
            x.WriteEndElement();
        }
        x.WriteEndElement();
        x.WriteStartElement("fills", Ns); x.WriteAttributeString("count", "3");
        foreach (var tipo in new[] { "none", "gray125", "solid" })
        {
            x.WriteStartElement("fill", Ns); x.WriteStartElement("patternFill", Ns); x.WriteAttributeString("patternType", tipo);
            if (tipo == "solid") { Vacio(x, "fgColor", ("rgb", "FFE2EFDA")); Vacio(x, "bgColor", ("indexed", "64")); }
            x.WriteEndElement(); x.WriteEndElement();
        }
        x.WriteEndElement();
        x.WriteStartElement("borders", Ns); x.WriteAttributeString("count", "3");
        for (var i = 0; i < 3; i++)
        {
            x.WriteStartElement("border", Ns);
            foreach (var lado in new[] { "left", "right", "top", "bottom", "diagonal" })
            {
                x.WriteStartElement(lado, Ns);
                if (i > 0 && lado == "bottom")
                {
                    x.WriteAttributeString("style", i == 2 ? "medium" : "thin");
                    Vacio(x, "color", ("rgb", "FF217346"));
                }
                x.WriteEndElement();
            }
            x.WriteEndElement();
        }
        x.WriteEndElement();
        x.WriteStartElement("cellStyleXfs", Ns); x.WriteAttributeString("count", "1"); Vacio(x, "xf", ("numFmtId", "0"), ("fontId", "0"), ("fillId", "0"), ("borderId", "0")); x.WriteEndElement();
        x.WriteStartElement("cellXfs", Ns); x.WriteAttributeString("count", "8");
        foreach (var i in Enumerable.Range(0, 8))
        {
            x.WriteStartElement("xf", Ns);
            x.WriteAttributeString("numFmtId", i switch { 2 => "164", 3 => "165", 4 => "166", 5 => "49", 7 => "167", _ => "0" });
            x.WriteAttributeString("fontId", i == 6 ? "2" : i == 1 ? "1" : "0");
            x.WriteAttributeString("fillId", i == 1 ? "2" : "0");
            x.WriteAttributeString("borderId", i == 6 ? "2" : i == 1 ? "1" : "0"); x.WriteAttributeString("xfId", "0");
            x.WriteAttributeString("applyAlignment", "1"); x.WriteAttributeString("applyNumberFormat", "1");
            Vacio(x, "alignment", ("vertical", "center"), ("horizontal", i is 1 or 4 or 6 ? "center" : i == 5 ? "left" : "right"), ("wrapText", "1"));
            x.WriteEndElement();
        }
        x.WriteEndElement();
        x.WriteStartElement("cellStyles", Ns); x.WriteAttributeString("count", "1");
        Vacio(x, "cellStyle", ("name", "Normal"), ("xfId", "0"), ("builtinId", "0")); x.WriteEndElement();
        x.WriteEndElement();
    }

    private static void Hoja(XmlWriter x, Tabla tabla, ReporteIndexViewModel m, int numero)
    {
        x.WriteStartElement("worksheet", Ns);
        Vacio(x, "dimension", ("ref", $"A1:{Columna(tabla.Campos.Length)}{tabla.Filas.Count + 2}"));
        x.WriteStartElement("sheetViews", Ns); x.WriteStartElement("sheetView", Ns); x.WriteAttributeString("workbookViewId", "0");
        x.WriteAttributeString("showGridLines", "0");
        x.WriteAttributeString("tabSelected", numero == 1 ? "1" : "0");
        if (numero == 1)
            Vacio(x, "pane", ("xSplit", "3"), ("ySplit", "2"), ("topLeftCell", "D3"), ("activePane", "bottomRight"), ("state", "frozen"));
        else
            Vacio(x, "pane", ("ySplit", "2"), ("topLeftCell", "A3"), ("activePane", "bottomLeft"), ("state", "frozen"));
        x.WriteEndElement(); x.WriteEndElement();
        Vacio(x, "sheetFormatPr", ("defaultRowHeight", "18"));
        x.WriteStartElement("cols", Ns);
        for (var j = 0; j < tabla.Campos.Length; j++)
            Vacio(x, "col", ("min", (j + 1).ToString(Inv)), ("max", (j + 1).ToString(Inv)),
                ("width", tabla.Campos[j].Ancho.ToString(Inv)), ("customWidth", "1"));
        x.WriteEndElement();
        x.WriteStartElement("sheetData", Ns);
        var titulo = (numero == 1 ? "Documentos emitidos" : tabla.Nombre) +
            $" (DOP)  {m.Desde:dd/MM/yyyy} al {m.Hasta:dd/MM/yyyy}";
        if (numero == 1)
        {
            var titulos = new object?[12];
            titulos[0] = titulo; titulos[11] = "Operación, retenciones y referencias";
            Fila(x, 1, titulos, tabla.Campos, false, titulo: true);
        }
        else Fila(x, 1, [titulo], [new Campo("Título", 150)], false, titulo: true);
        Fila(x, 2, tabla.Campos.Select(c => (object?)c.Nombre).ToArray(), tabla.Campos, true);
        for (var i = 0; i < tabla.Filas.Count; i++) Fila(x, i + 3, tabla.Filas[i], tabla.Campos, false);
        x.WriteEndElement();
        x.WriteStartElement("mergeCells", Ns); x.WriteAttributeString("count", numero == 1 ? "2" : "1");
        Vacio(x, "mergeCell", ("ref", $"A1:{(numero == 1 ? "K" : Columna(tabla.Campos.Length))}1"));
        if (numero == 1) Vacio(x, "mergeCell", ("ref", "L1:T1"));
        x.WriteEndElement();
        Vacio(x, "pageMargins", ("left", "0.3"), ("right", "0.3"), ("top", "0.5"), ("bottom", "0.5"), ("header", "0.2"), ("footer", "0.2"));
        x.WriteStartElement("tableParts", Ns); x.WriteAttributeString("count", "1");
        x.WriteStartElement("tablePart", Ns); x.WriteAttributeString("r", "id", Relaciones, "tabla"); x.WriteEndElement();
        x.WriteEndElement();
        x.WriteEndElement();
    }
    private static void TablaNativa(XmlWriter x, Tabla tabla, int numero)
    {
        var rango = $"A2:{Columna(tabla.Campos.Length)}{Math.Max(3, tabla.Filas.Count + 2)}";
        var nombre = "NexoFEL_" + tabla.Nombre;
        x.WriteStartElement("table", Ns);
        x.WriteAttributeString("id", numero.ToString(Inv)); x.WriteAttributeString("name", nombre);
        x.WriteAttributeString("displayName", nombre); x.WriteAttributeString("ref", rango);
        x.WriteAttributeString("totalsRowShown", "0");
        Vacio(x, "autoFilter", ("ref", rango));
        x.WriteStartElement("tableColumns", Ns); x.WriteAttributeString("count", tabla.Campos.Length.ToString(Inv));
        for (var i = 0; i < tabla.Campos.Length; i++)
            Vacio(x, "tableColumn", ("id", (i + 1).ToString(Inv)), ("name", tabla.Campos[i].Nombre));
        x.WriteEndElement();
        Vacio(x, "tableStyleInfo", ("name", "TableStyleLight1"), ("showFirstColumn", "0"),
            ("showLastColumn", "0"), ("showRowStripes", "1"), ("showColumnStripes", "0"));
        x.WriteEndElement();
    }
    private static void Fila(XmlWriter x, int fila, object?[] valores, Campo[] campos, bool cabecera, bool titulo = false)
    {
        x.WriteStartElement("row", Ns); x.WriteAttributeString("r", fila.ToString(Inv));
        if (cabecera || titulo) { x.WriteAttributeString("ht", titulo ? "27" : "32"); x.WriteAttributeString("customHeight", "1"); }
        else
        {
            var lineas = valores.Select((v, i) => v is string texto
                ? texto.Split('\n').Sum(t => Math.Max(1, (int)Math.Ceiling(t.Length / Math.Max(8, campos[i].Ancho - 3)))) : 1).Max();
            x.WriteAttributeString("ht", Math.Clamp(lineas * 16 + 5, 21, 300).ToString(Inv));
            x.WriteAttributeString("customHeight", "1");
        }
        for (var j = 0; j < valores.Length; j++)
        {
            var valor = valores[j];
            x.WriteStartElement("c", Ns); x.WriteAttributeString("r", Columna(j + 1) + fila.ToString(Inv));
            var esFecha = valor is DateTime fecha && fecha >= new DateTime(1900, 3, 1);
            var numero = valor is decimal or int or long || esFecha;
            var estilo = titulo ? 6 : cabecera ? 1 : esFecha ? 4 : valor is string ? 5 : campos[j].Estilo != 0
                ? campos[j].Estilo : valor is decimal ? 2 : 0;
            x.WriteAttributeString("s", estilo.ToString(Inv));
            x.WriteAttributeString("t", numero ? "n" : "inlineStr");
            if (numero)
                x.WriteElementString("v", Ns, esFecha ? ((DateTime)valor!).ToOADate().ToString("R", Inv) : Convert.ToString(valor, Inv));
            else
            {
                x.WriteStartElement("is", Ns); x.WriteStartElement("t", Ns);
                x.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                // Excel no ejecuta texto inlineStr aunque comience por =, +, -, @.
                var texto = valor is DateTime f ? f.ToString("yyyy-MM-dd", Inv) : Convert.ToString(valor, Inv) ?? "";
                texto = Regex.Replace(texto, "_x[0-9A-Fa-f]{4}_", m => "_x005F_" + m.Value[1..]);
                var limpio = new StringBuilder();
                foreach (var rune in texto.EnumerateRunes())
                    if (rune.Value is 9 or 10 or 13 or >= 0x20 and <= 0xD7FF or >= 0xE000 and <= 0xFFFD or >= 0x10000 and <= 0x10FFFF)
                        limpio.Append(rune.ToString());
                x.WriteString(limpio.ToString()); x.WriteEndElement(); x.WriteEndElement();
            }
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }
    private static string Columna(int n)
    {
        var resultado = "";
        while (n > 0) { n--; resultado = (char)('A' + n % 26) + resultado; n /= 26; }
        return resultado;
    }
    private static string TextoPdf(object? valor) => valor switch
    {
        null => "—", DateTime fecha => fecha.ToString("dd/MM/yyyy", Inv),
        decimal monto => monto.ToString("N2", Cultura), int n => n.ToString(Inv), _ => valor.ToString() ?? ""
    };
}
