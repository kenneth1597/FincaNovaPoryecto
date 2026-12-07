using ClosedXML.Excel;
using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

public class ReporteFinancieroExportService
{
    private const string FormatoColones = "\"₡\"#,##0.00;-\"₡\"#,##0.00";

    private static string Dinero(decimal v) => (v < 0 ? "−" : "") + "₡" + Math.Abs(v).ToString("N2");

    private static string Resultado(decimal b) =>
        b < 0 ? "Pérdida" : b == 0 ? "Sin diferencia" : "Ganancia";

    // ---------------- TEXTO COMÚN ----------------
    /// <summary>"Resumen ejecutivo": las mismas frases en la pantalla, el PDF y el Excel.</summary>
    private static List<(string Texto, bool Negrita)> Explicacion(ReporteFinancieroViewModel vm)
    {
        var vendido = string.Join(" y ", vm.IngresosPorTipo.Select(f => $"{f.CantidadTexto} de {f.Nombre.ToLowerInvariant()}"));
        var lineas = new List<(string, bool)>
        {
            (vm.IngresosPorTipo.Count > 0
                ? $"Ingresos: {Dinero(vm.TotalIngresos)} por la venta de {vendido}."
                : $"Ingresos: {Dinero(vm.TotalIngresos)}. No se registran ventas en el período.", false),
            ($"Egresos: {Dinero(vm.TotalEgresos)}, compuestos por {Dinero(vm.TotalRecoleccion)} en pago de recolección ({vm.CajuelasPagadas:#,##0.##} {(vm.CajuelasPagadas == 1 ? "cajuela" : "cajuelas")}), " +
             $"{Dinero(vm.TotalLabores)} en mano de obra de labores ({vm.HorasLabores:#,##0.##} horas) y {Dinero(vm.TotalGastos)} en gastos operativos (insumos, transporte y servicios).", false)
        };
        if (vm.PorPagar > 0)
            lineas.Add(($"Pendiente de pago a trabajadores: {Dinero(vm.PorPagar)}.", false));
        lineas.Add((ResultadoFormal(vm.Balance), true));
        lineas.Add(($"Cajuelas: {vm.CajuelasRecolectadas:#,##0.##} recolectadas, {vm.CajuelasPagadas:#,##0.##} con precio asignado y {vm.CajuelasVendidas:#,##0.##} vendidas.", false));
        return lineas;
    }

    private static string ResultadoFormal(decimal b) =>
        b == 0 ? "Resultado del período: sin diferencia entre ingresos y egresos."
               : $"Resultado del período: {Resultado(b).ToLowerInvariant()} de {Dinero(Math.Abs(b))}.";

    private static string DetalleGasto(MovimientoFinanciero g) =>
        g.Insumos is null ? g.Detalle ?? "" : $"{g.Detalle} · Se compró: {g.Insumos}";

    // ---------------- EXCEL ----------------
    // Hoja "Reporte": todo el contenido del PDF, en el mismo orden.
    // Hoja "Movimientos": cada venta, gasto, recolección y labor, para filtrar u ordenar.
    private const int ColumnasReporte = 7;
    private static readonly XLColor FondoTitulo = XLColor.FromHtml("#EAF1E1");
    private static readonly XLColor FondoEncabezado = XLColor.FromHtml("#E5E7EB");
    private static readonly XLColor VerdeIngreso = XLColor.FromHtml("#1F6B1F");
    private static readonly XLColor RojoEgreso = XLColor.FromHtml("#A32317");

    public byte[] GenerarExcel(ReporteFinancieroViewModel vm, string periodoTexto)
    {
        using var wb = new XLWorkbook();
        HojaReporte(wb, vm, periodoTexto);
        HojaMovimientos(wb, vm, periodoTexto);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void HojaReporte(XLWorkbook wb, ReporteFinancieroViewModel vm, string periodoTexto)
    {
        var ws = wb.Worksheets.Add("Reporte");
        ws.Cell(1, 1).Value = "FincaNova — Reporte financiero";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 16;
        ws.Cell(2, 1).Value = $"{periodoTexto} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.Gray;

        // Resumen
        int r = 4;
        r = TituloSeccion(ws, r, "Indicadores principales");
        r = Renglon(ws, r, "Ingresos", "Ventas de café", vm.TotalIngresos, VerdeIngreso);
        r = Renglon(ws, r, "Egresos", "Gastos, recolección y labores", vm.TotalEgresos, RojoEgreso);
        r = Renglon(ws, r, "Balance", Resultado(vm.Balance), vm.Balance, vm.Balance < 0 ? RojoEgreso : VerdeIngreso, true);

        // Resumen ejecutivo
        r = TituloSeccion(ws, r + 1, "Resumen ejecutivo");
        foreach (var (texto, negrita) in Explicacion(vm))
        {
            var rango = ws.Range(r, 1, r, ColumnasReporte).Merge();
            rango.Value = "• " + texto;
            rango.Style.Alignment.WrapText = true;
            rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            rango.Style.Font.Bold = negrita;
            ws.Row(r).Height = texto.Length > 110 ? 32 : 18;
            r++;
        }

        // Detalle (mismas tablas que el PDF)
        r = TablaDetalleExcel(ws, r + 1, "Ingresos por tipo de café", "Tipo de café", vm.IngresosPorTipo, false, true);
        r = TablaDetalleExcel(ws, r, "Ingresos por comprador", "Comprador", vm.IngresosPorComprador, false, true);
        r = TablaDetalleExcel(ws, r, "Egresos por concepto", "Concepto", vm.EgresosPorConcepto, true, false);
        r = TablaDetalleExcel(ws, r, "Recolección por trabajador", "Trabajador", vm.RecoleccionPorTrabajador, true, false);
        r = TablaDetalleExcel(ws, r, "Recolección por finca o lote", "Finca o lote", vm.RecoleccionPorLote, true, false);
        r = TablaDetalleExcel(ws, r, "Labores por trabajador", "Trabajador", vm.LaboresPorTrabajador, true, false);
        r = TablaDetalleExcel(ws, r, "Labores por tipo de trabajo", "Labor", vm.LaboresPorTipo, true, false);
        r = TablaGastosExcel(ws, r, vm.Gastos);
        r = TablaResumenExcel(ws, r, "Por período productivo", "Período", vm.PorPeriodo, true);
        r = TablaResumenExcel(ws, r, "Por mes", "Mes", vm.PorMes, false);

        // Balance final
        r = TituloSeccion(ws, r, "Balance final");
        int ini = r;
        r = Renglon(ws, r, "Ventas de café", "Ingresos", vm.TotalIngresos, VerdeIngreso);
        r = Renglon(ws, r, "Pago de recolección", $"{vm.CajuelasPagadas:#,##0.##} {(vm.CajuelasPagadas == 1 ? "cajuela" : "cajuelas")}", -vm.TotalRecoleccion, RojoEgreso);
        r = Renglon(ws, r, "Mano de obra de labores", $"{vm.HorasLabores:#,##0.##} horas", -vm.TotalLabores, RojoEgreso);
        r = Renglon(ws, r, "Gastos registrados", "Insumos, transporte, servicios…", -vm.TotalGastos, RojoEgreso);
        ws.Cell(r, 1).Value = "Balance";
        ws.Cell(r, 2).Value = Resultado(vm.Balance);
        ws.Cell(r, 6).FormulaA1 = $"SUM(F{ini}:F{r - 1})";
        ws.Cell(r, 6).Style.NumberFormat.Format = FormatoColones;
        ws.Range(r, 1, r, ColumnasReporte).Style.Font.Bold = true;
        ws.Range(r, 1, r, ColumnasReporte).Style.Border.TopBorder = XLBorderStyleValues.Medium;

        ws.Column(1).Width = 32;
        ws.Column(2).Width = 46;
        for (int c = 3; c <= ColumnasReporte; c++) ws.Column(c).Width = 17;
        ws.Column(2).Style.Alignment.WrapText = true;
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
    }

    private static int TituloSeccion(IXLWorksheet ws, int r, string titulo)
    {
        var rango = ws.Range(r, 1, r, ColumnasReporte);
        rango.Style.Fill.BackgroundColor = FondoTitulo;
        ws.Cell(r, 1).Value = titulo;
        ws.Cell(r, 1).Style.Font.Bold = true;
        ws.Cell(r, 1).Style.Font.FontSize = 13;
        return r + 1;
    }

    private static void Encabezado(IXLWorksheet ws, int fila, params string[] enc)
    {
        for (int i = 0; i < enc.Length; i++)
        {
            var c = ws.Cell(fila, i + 1);
            c.Value = enc[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = FondoEncabezado;
            c.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }
    }

    /// <summary>Renglón "concepto · detalle · monto" (monto en la columna F, como en las tablas).</summary>
    private static int Renglon(IXLWorksheet ws, int r, string concepto, string detalle, decimal monto, XLColor color, bool negrita = false)
    {
        ws.Cell(r, 1).Value = concepto;
        ws.Cell(r, 2).Value = detalle;
        ws.Cell(r, 6).Value = monto;
        ws.Cell(r, 6).Style.NumberFormat.Format = FormatoColones;
        ws.Cell(r, 6).Style.Font.FontColor = color;
        ws.Range(r, 1, r, ColumnasReporte).Style.Font.Bold = negrita;
        ws.Cell(r, 1).Style.Font.Bold = true;
        return r + 1;
    }

    private static int TablaDetalleExcel(IXLWorksheet ws, int r, string titulo, string colNombre,
        IReadOnlyList<FilaDetalle> filas, bool conPorPagar, bool esIngreso)
    {
        if (filas.Count == 0) return r;
        r = TituloSeccion(ws, r, titulo);
        Encabezado(ws, r, colNombre, "Detalle", "Cantidad", "Unidad", "Precio promedio", "Monto", conPorPagar ? "Por pagar" : "");
        int ini = r + 1;
        foreach (var f in filas)
        {
            r++;
            ws.Cell(r, 1).Value = f.Nombre;
            ws.Cell(r, 2).Value = f.Nota ?? "";
            if (!string.IsNullOrEmpty(f.Unidad)) { ws.Cell(r, 3).Value = f.Cantidad; ws.Cell(r, 4).Value = f.Unidad; }
            if (f.Precio is { } p) ws.Cell(r, 5).Value = p;
            ws.Cell(r, 6).Value = f.Monto;
            ws.Cell(r, 6).Style.Font.FontColor = esIngreso ? VerdeIngreso : RojoEgreso;
            if (conPorPagar) ws.Cell(r, 7).Value = f.SinEstadoPago ? "—" : f.PorPagar > 0 ? f.PorPagar : "Pagado";
        }
        r++;
        ws.Cell(r, 1).Value = "Total";
        var unidades = filas.Select(f => f.Unidad).Where(u => !string.IsNullOrEmpty(u)).Distinct().ToList();
        if (unidades.Count == 1)
        {
            ws.Cell(r, 3).FormulaA1 = $"SUM(C{ini}:C{r - 1})";
            ws.Cell(r, 4).Value = unidades[0];
        }
        ws.Cell(r, 6).FormulaA1 = $"SUM(F{ini}:F{r - 1})";
        if (conPorPagar) ws.Cell(r, 7).FormulaA1 = $"SUM(G{ini}:G{r - 1})";
        ws.Range(r, 1, r, ColumnasReporte).Style.Font.Bold = true;
        ws.Range(r, 1, r, ColumnasReporte).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        ws.Range(ini, 3, r, 3).Style.NumberFormat.Format = "#,##0.##";
        ws.Range(ini, 5, r, 7).Style.NumberFormat.Format = FormatoColones;
        return r + 2;
    }

    private static int TablaGastosExcel(IXLWorksheet ws, int r, IReadOnlyList<MovimientoFinanciero> gastos)
    {
        if (gastos.Count == 0) return r;
        r = TituloSeccion(ws, r, "Gastos registrados");
        Encabezado(ws, r, "Categoría", "Descripción", "Fecha", "Finca o lote", "Proveedor", "Monto", "Período");
        int ini = r + 1;
        foreach (var g in gastos)
        {
            r++;
            ws.Cell(r, 1).Value = g.Concepto;
            ws.Cell(r, 2).Value = DetalleGasto(g);
            ws.Cell(r, 3).Value = g.Fecha;
            ws.Cell(r, 3).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 4).Value = g.TerrenoCodigo ?? "General";
            ws.Cell(r, 5).Value = g.Persona ?? "";
            ws.Cell(r, 6).Value = g.Monto;
            ws.Cell(r, 6).Style.Font.FontColor = RojoEgreso;
            ws.Cell(r, 7).Value = g.Periodo ?? "";
        }
        r++;
        ws.Cell(r, 1).Value = "Total gastos";
        ws.Cell(r, 6).FormulaA1 = $"SUM(F{ini}:F{r - 1})";
        ws.Range(r, 1, r, ColumnasReporte).Style.Font.Bold = true;
        ws.Range(r, 1, r, ColumnasReporte).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        ws.Range(ini, 6, r, 6).Style.NumberFormat.Format = FormatoColones;
        return r + 2;
    }

    private static int TablaResumenExcel(IXLWorksheet ws, int r, string titulo, string colNombre,
        IReadOnlyList<ResumenFinancieroViewModel> filas, bool conTotal)
    {
        if (filas.Count == 0) return r;
        r = TituloSeccion(ws, r, titulo);
        // Mismas columnas de montos (F) que el resto del reporte: Ingresos en D, Egresos en E, Balance en F.
        Encabezado(ws, r, colNombre, "Resultado", "", "Ingresos", "Egresos", "Balance", "");
        int ini = r + 1;
        foreach (var f in filas)
        {
            r++;
            ws.Cell(r, 1).Value = f.Nombre;
            ws.Cell(r, 2).Value = Resultado(f.Balance);
            ws.Cell(r, 4).Value = f.Ingresos;
            ws.Cell(r, 5).Value = f.Egresos;
            ws.Cell(r, 6).FormulaA1 = $"D{r}-E{r}";
        }
        if (conTotal)
        {
            r++;
            ws.Cell(r, 1).Value = "Total";
            ws.Cell(r, 2).FormulaA1 = $"IF(F{r}<0,\"Pérdida\",IF(F{r}=0,\"Sin diferencia\",\"Ganancia\"))";
            ws.Cell(r, 4).FormulaA1 = $"SUM(D{ini}:D{r - 1})";
            ws.Cell(r, 5).FormulaA1 = $"SUM(E{ini}:E{r - 1})";
            ws.Cell(r, 6).FormulaA1 = $"D{r}-E{r}";
            ws.Range(r, 1, r, ColumnasReporte).Style.Font.Bold = true;
            ws.Range(r, 1, r, ColumnasReporte).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        }
        ws.Range(ini, 4, r, 4).Style.Font.FontColor = VerdeIngreso;
        ws.Range(ini, 5, r, 5).Style.Font.FontColor = RojoEgreso;
        ws.Range(ini, 4, r, 6).Style.NumberFormat.Format = FormatoColones;
        return r + 2;
    }

    private static void HojaMovimientos(XLWorkbook wb, ReporteFinancieroViewModel vm, string periodoTexto)
    {
        var ws = wb.Worksheets.Add("Movimientos");
        ws.Cell(1, 1).Value = "FincaNova — Todos los movimientos";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"{periodoTexto} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}";
        Encabezado(ws, 4, "Fecha", "Tipo", "Concepto", "Detalle", "Cantidad", "Finca o lote", "Quién", "Período", "Estado", "Monto");
        int r = 4;
        foreach (var m in vm.Movimientos)
        {
            r++;
            ws.Cell(r, 1).Value = m.Fecha;
            ws.Cell(r, 1).Style.DateFormat.Format = "dd/MM/yyyy";
            ws.Cell(r, 2).Value = m.EsIngreso ? "Ingreso" : "Egreso";
            ws.Cell(r, 3).Value = m.Concepto;
            ws.Cell(r, 4).Value = string.Join(" · ", new[]
            {
                m.TipoCafe is { } t ? FincaNovaGestionLotes.Web.ViewSupport.Ui.TipoCafeTexto(t) : null,
                m.Detalle,
                m.Insumos is null ? null : "Se compró: " + m.Insumos
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
            ws.Cell(r, 5).Value = m.CantidadTexto ?? "";
            ws.Cell(r, 6).Value = m.TerrenoCodigo ?? (m.EsIngreso ? "" : "General");
            ws.Cell(r, 7).Value = m.Persona ?? "";
            ws.Cell(r, 8).Value = m.Periodo ?? "";
            ws.Cell(r, 9).Value = m.Pagado is { } pg ? (pg ? "Pagado" : "Por pagar") : "";
            ws.Cell(r, 10).Value = m.EsIngreso ? m.Monto : -m.Monto;
            ws.Cell(r, 10).Style.Font.FontColor = m.EsIngreso ? VerdeIngreso : RojoEgreso;
        }
        if (r > 4)
        {
            r++;
            ws.Cell(r, 9).Value = "Balance";
            ws.Cell(r, 10).FormulaA1 = $"SUM(J5:J{r - 1})";
            ws.Range(r, 9, r, 10).Style.Font.Bold = true;
            ws.Range(4, 1, r - 1, 10).SetAutoFilter();
        }
        ws.Range(5, 10, Math.Max(r, 5), 10).Style.NumberFormat.Format = FormatoColones;
        // El ancho sale de la tabla, no del título; los textos largos bajan de línea.
        ws.Columns(1, 10).AdjustToContents(4, Math.Max(r, 4));
        ws.Column(10).Width = Math.Max(ws.Column(10).Width, 18);
        foreach (var col in new[] { 4, 7 })
        {
            if (ws.Column(col).Width <= 50) continue;
            ws.Column(col).Width = 50;
            ws.Range(5, col, Math.Max(r, 5), col).Style.Alignment.WrapText = true;
        }
        ws.Range(5, 1, Math.Max(r, 5), 10).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        ws.SheetView.FreezeRows(4);
    }

    // ---------------- PDF ----------------
    public byte[] GenerarPdf(ReporteFinancieroViewModel vm, string periodoTexto)
    {
        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9));

                page.Header().Column(col =>
                {
                    col.Item().Text("FincaNova — Reporte financiero").FontSize(15).Bold();
                    col.Item().Text($"{periodoTexto} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}")
                        .FontColor(Colors.Grey.Darken1);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(14);

                    // Resumen
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        Kpi(row.RelativeItem(), "Ingresos", Dinero(vm.TotalIngresos));
                        Kpi(row.RelativeItem(), "Egresos", Dinero(vm.TotalEgresos));
                        Kpi(row.RelativeItem(), "Balance", $"{Dinero(vm.Balance)} · {Resultado(vm.Balance)}");
                    });

                    // Balance explicado
                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(b =>
                    {
                        b.Spacing(3);
                        b.Item().Text("Resumen ejecutivo").FontSize(11).Bold();
                        foreach (var (texto, negrita) in Explicacion(vm))
                        {
                            var t = b.Item().Text("• " + texto);
                            if (negrita) t.Bold();
                        }
                    });

                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Ingresos por tipo de café", "Tipo de café", vm.IngresosPorTipo, false));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Ingresos por comprador", "Comprador", vm.IngresosPorComprador, false));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Egresos por concepto", "Concepto", vm.EgresosPorConcepto, true));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Recolección por trabajador", "Trabajador", vm.RecoleccionPorTrabajador, true));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Recolección por finca o lote", "Finca o lote", vm.RecoleccionPorLote, true));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Labores por trabajador", "Trabajador", vm.LaboresPorTrabajador, true));
                    col.Item().EnsureSpace(110).Element(c => TablaDetalle(c, "Labores por tipo de trabajo", "Labor", vm.LaboresPorTipo, true));

                    col.Item().EnsureSpace(110).Element(c => TablaGastos(c, vm.Gastos));
                    col.Item().EnsureSpace(110).Element(c => Tabla(c, "Por período productivo", "Período", vm.PorPeriodo, true));
                    col.Item().EnsureSpace(110).Element(c => Tabla(c, "Por mes", "Mes", vm.PorMes, false));
                    col.Item().ShowEntire().Element(c => BalanceFinal(c, vm));
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    private static void Kpi(IContainer c, string titulo, string valor)
    {
        c.Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(col =>
        {
            col.Item().Text(titulo).FontColor(Colors.Grey.Darken1);
            col.Item().Text(valor).FontSize(12).Bold();
        });
    }

    private static void Tabla(IContainer container, string titulo, string colNombre,
           IReadOnlyList<ResumenFinancieroViewModel> filas, bool conTotal)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(titulo).FontSize(11).Bold();

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(3);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                    c.RelativeColumn(1.6f);
                });

                t.Header(h =>
                {
                    h.Cell().Element(Cabecera).Text(colNombre);
                    h.Cell().Element(Cabecera).AlignRight().Text("Ingresos");
                    h.Cell().Element(Cabecera).AlignRight().Text("Egresos");
                    h.Cell().Element(Cabecera).AlignRight().Text("Balance");
                    h.Cell().Element(Cabecera).Text("Resultado");
                });

                foreach (var f in filas)
                {
                    t.Cell().Element(Celda).Text(f.Nombre);
                    t.Cell().Element(Celda).AlignRight().Text(Dinero(f.Ingresos));
                    t.Cell().Element(Celda).AlignRight().Text(Dinero(f.Egresos));
                    t.Cell().Element(Celda).AlignRight().Text(Dinero(f.Balance));
                    t.Cell().Element(Celda).Text(Resultado(f.Balance));
                }

                if (conTotal && filas.Count > 0)
                {
                    var ing = filas.Sum(x => x.Ingresos);
                    var egr = filas.Sum(x => x.Egresos);
                    t.Cell().Element(Total).Text("Total").Bold();
                    t.Cell().Element(Total).AlignRight().Text(Dinero(ing)).Bold();
                    t.Cell().Element(Total).AlignRight().Text(Dinero(egr)).Bold();
                    t.Cell().Element(Total).AlignRight().Text(Dinero(ing - egr)).Bold();
                    t.Cell().Element(Total).Text(Resultado(ing - egr)).Bold();
                }
            });
        });
    }

    private static void TablaDetalle(IContainer container, string titulo, string colNombre,
        IReadOnlyList<FilaDetalle> filas, bool conPorPagar)
    {
        if (filas.Count == 0) return;
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(titulo).FontSize(11).Bold();
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(4);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                    if (conPorPagar) c.RelativeColumn(2);
                });
                t.Header(h =>
                {
                    h.Cell().Element(Cabecera).Text(colNombre);
                    h.Cell().Element(Cabecera).AlignRight().Text("Cantidad");
                    h.Cell().Element(Cabecera).AlignRight().Text("Precio prom.");
                    h.Cell().Element(Cabecera).AlignRight().Text("Monto");
                    if (conPorPagar) h.Cell().Element(Cabecera).AlignRight().Text("Por pagar");
                });
                foreach (var f in filas)
                {
                    t.Cell().Element(Celda).Column(c =>
                    {
                        c.Item().Text(f.Nombre).SemiBold();
                        if (!string.IsNullOrEmpty(f.Nota)) c.Item().Text(f.Nota).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                    });
                    t.Cell().Element(Celda).AlignRight().Text(f.CantidadTexto);
                    t.Cell().Element(Celda).AlignRight().Text(f.Precio is { } p ? Dinero(p) : "—");
                    t.Cell().Element(Celda).AlignRight().Text(Dinero(f.Monto));
                    if (conPorPagar) t.Cell().Element(Celda).AlignRight().Text(f.SinEstadoPago ? "—" : f.PorPagar > 0 ? Dinero(f.PorPagar) : "Pagado");
                }
                t.Cell().Element(Total).Text("Total").Bold();
                t.Cell().Element(Total);
                t.Cell().Element(Total);
                t.Cell().Element(Total).AlignRight().Text(Dinero(filas.Sum(f => f.Monto))).Bold();
                if (conPorPagar) t.Cell().Element(Total).AlignRight().Text(Dinero(filas.Sum(f => f.PorPagar))).Bold();
            });
        });
    }

    private static void TablaGastos(IContainer container, IReadOnlyList<MovimientoFinanciero> gastos)
    {
        if (gastos.Count == 0) return;
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("Gastos registrados").FontSize(11).Bold();
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(1.5f);
                    c.RelativeColumn(2);
                    c.RelativeColumn(4);
                    c.RelativeColumn(1.6f);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                });
                t.Header(h =>
                {
                    h.Cell().Element(Cabecera).Text("Fecha");
                    h.Cell().Element(Cabecera).Text("Categoría");
                    h.Cell().Element(Cabecera).Text("Descripción");
                    h.Cell().Element(Cabecera).Text("Lote");
                    h.Cell().Element(Cabecera).Text("Proveedor");
                    h.Cell().Element(Cabecera).AlignRight().Text("Monto");
                });
                foreach (var g in gastos)
                {
                    t.Cell().Element(Celda).Text(g.Fecha.ToString("dd/MM/yyyy"));
                    t.Cell().Element(Celda).Text(g.Concepto);
                    t.Cell().Element(Celda).Text(DetalleGasto(g));
                    t.Cell().Element(Celda).Text(g.TerrenoCodigo ?? "General");
                    t.Cell().Element(Celda).Text(g.Persona ?? "—");
                    t.Cell().Element(Celda).AlignRight().Text(Dinero(g.Monto));
                }
                t.Cell().ColumnSpan(5).Element(Total).Text("Total gastos").Bold();
                t.Cell().Element(Total).AlignRight().Text(Dinero(gastos.Sum(g => g.Monto))).Bold();
            });
        });
    }

    private static void BalanceFinal(IContainer container, ReporteFinancieroViewModel vm)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).Text("Balance final").FontSize(11).Bold();
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(3); c.RelativeColumn(2); });
                void Fila(string concepto, string detalle, string monto)
                {
                    t.Cell().Element(Celda).Text(concepto).SemiBold();
                    t.Cell().Element(Celda).Text(detalle).FontColor(Colors.Grey.Darken1);
                    t.Cell().Element(Celda).AlignRight().Text(monto);
                }
                Fila("Ventas de café", "Ingresos", "+" + Dinero(vm.TotalIngresos));
                Fila("Pago de recolección", $"{vm.CajuelasPagadas:#,##0.##} {(vm.CajuelasPagadas == 1 ? "cajuela" : "cajuelas")}", "−" + Dinero(vm.TotalRecoleccion));
                Fila("Mano de obra de labores", $"{vm.HorasLabores:#,##0.##} horas", "−" + Dinero(vm.TotalLabores));
                Fila("Gastos registrados", "Insumos, transporte, servicios…", "−" + Dinero(vm.TotalGastos));
                t.Cell().Element(Total).Text("Balance").Bold();
                t.Cell().Element(Total).Text(Resultado(vm.Balance)).Bold();
                t.Cell().Element(Total).AlignRight().Text(Dinero(vm.Balance)).Bold();
            });
        });
    }

    private static IContainer Cabecera(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).BorderBottom(1).Padding(4)
         .DefaultTextStyle(x => x.Bold());

    // ShowEntire: una fila con texto largo pasa completa a la página siguiente.
    private static IContainer Celda(IContainer c) =>
        c.ShowEntire().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static IContainer Total(IContainer c) =>
        c.BorderTop(1).Padding(4);
}