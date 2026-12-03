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

    // ---------------- EXCEL ----------------
    public byte[] GenerarExcel(ReporteFinancieroViewModel vm, string periodoTexto)
    {
        using var wb = new XLWorkbook();
        HojaExcel(wb, "Por período", "Período", vm.PorPeriodo, periodoTexto);
        HojaExcel(wb, "Por mes", "Mes", vm.PorMes, periodoTexto);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void HojaExcel(XLWorkbook wb, string hoja, string colNombre,
            IReadOnlyList<ResumenFinancieroViewModel> filas, string periodoTexto)
    {
        var ws = wb.Worksheets.Add(hoja);

        ws.Cell(1, 1).Value = $"FincaNova — Reporte financiero ({hoja.ToLower()})";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"{periodoTexto} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}";

        const int filaEnc = 4;
        string[] enc = { colNombre, "Ingresos", "Egresos", "Balance", "Resultado" };
        for (int i = 0; i < enc.Length; i++)
        {
            var c = ws.Cell(filaEnc, i + 1);
            c.Value = enc[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E7EB");
            c.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        int r = filaEnc + 1;
        foreach (var f in filas)
        {
            ws.Cell(r, 1).Value = f.Nombre;
            ws.Cell(r, 2).Value = f.Ingresos;
            ws.Cell(r, 3).Value = f.Egresos;
            ws.Cell(r, 4).FormulaA1 = $"B{r}-C{r}";
            ws.Cell(r, 5).Value = Resultado(f.Balance);
            r++;
        }

        if (filas.Count > 0)
        {
            int ini = filaEnc + 1, fin = r - 1;
            ws.Cell(r, 1).Value = "Total";
            ws.Cell(r, 2).FormulaA1 = $"SUM(B{ini}:B{fin})";
            ws.Cell(r, 3).FormulaA1 = $"SUM(C{ini}:C{fin})";
            ws.Cell(r, 4).FormulaA1 = $"B{r}-C{r}";
            ws.Cell(r, 5).FormulaA1 = $"IF(D{r}<0,\"Pérdida\",IF(D{r}=0,\"Sin diferencia\",\"Ganancia\"))";
            ws.Range(r, 1, r, 5).Style.Font.Bold = true;
            ws.Range(r, 1, r, 5).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        }

        ws.Range(filaEnc + 1, 2, r, 4).Style.NumberFormat.Format = FormatoColones;
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(filaEnc);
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

                    col.Item().Element(c => Tabla(c, "Por período productivo", "Período", vm.PorPeriodo, true));
                    col.Item().Element(c => Tabla(c, "Por mes", "Mes", vm.PorMes, false));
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

    private static IContainer Cabecera(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).BorderBottom(1).Padding(4)
         .DefaultTextStyle(x => x.Bold());

    private static IContainer Celda(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static IContainer Total(IContainer c) =>
        c.BorderTop(1).Padding(4);
}