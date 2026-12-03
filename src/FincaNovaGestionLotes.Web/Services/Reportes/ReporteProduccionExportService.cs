using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

public class ReporteProduccionExportService
{
    private static readonly string[] Encabezados =
    {
        "Lote", "Período", "Ha", "Recolec.", "Cajuelas",
        "Recolectado kg", "Secado kg", "Procesado kg",
        "Merma secado %", "Merma total %", "Kg/ha recol.", "Kg/ha seco"
    };

    private static string Periodo(ReporteProduccionFilaDto f) =>
        $"{f.PeriodoInicio:dd/MM/yyyy} – {(f.PeriodoFin.HasValue ? f.PeriodoFin.Value.ToString("dd/MM/yyyy") : "en curso")}";

    private static string Filtros(ReporteProduccionFiltro f)
    {
        var partes = new List<string>();
        if (f.Desde.HasValue) partes.Add($"Desde {f.Desde:dd/MM/yyyy}");
        if (f.Hasta.HasValue) partes.Add($"Hasta {f.Hasta:dd/MM/yyyy}");
        return partes.Count == 0 ? "Sin filtro de fechas" : string.Join(" · ", partes);
    }

    // ---------------- EXCEL (HU 60) ----------------
    public byte[] GenerarExcel(List<ReporteProduccionFilaDto> filas, ReporteProduccionFiltro filtro)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Producción");

        ws.Cell(1, 1).Value = "FincaNova — Producción por lote y período";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"{Filtros(filtro)} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}";

        const int filaEnc = 4;
        for (int i = 0; i < Encabezados.Length; i++)
        {
            var c = ws.Cell(filaEnc, i + 1);
            c.Value = Encabezados[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E7EB");
            c.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        int r = filaEnc + 1;
        foreach (var f in filas)
        {
            ws.Cell(r, 1).Value = f.Terreno;
            ws.Cell(r, 2).Value = Periodo(f);
            ws.Cell(r, 3).Value = f.Hectareas;
            ws.Cell(r, 4).Value = f.Recolecciones;
            ws.Cell(r, 5).Value = f.Cajuelas;
            ws.Cell(r, 6).Value = f.RecolectadoKg;
            ws.Cell(r, 7).Value = f.SecadoKg;
            ws.Cell(r, 8).Value = f.ProcesadoKg;
            if (f.MermaSecadoPct.HasValue) ws.Cell(r, 9).Value = f.MermaSecadoPct.Value;
            if (f.MermaTotalPct.HasValue) ws.Cell(r, 10).Value = f.MermaTotalPct.Value;
            if (f.RecolectadoKgPorHa.HasValue) ws.Cell(r, 11).Value = f.RecolectadoKgPorHa.Value;
            if (f.SecadoKgPorHa.HasValue) ws.Cell(r, 12).Value = f.SecadoKgPorHa.Value;
            r++;
        }

        if (filas.Count > 0)
        {
            int ini = filaEnc + 1, fin = r - 1;
            ws.Cell(r, 1).Value = "Total";
            foreach (var col in new[] { 4, 5, 6, 7, 8 })
                ws.Cell(r, col).FormulaA1 = $"SUM({ws.Cell(ini, col).Address}:{ws.Cell(fin, col).Address})";
            ws.Range(r, 1, r, Encabezados.Length).Style.Font.Bold = true;
            ws.Range(r, 1, r, Encabezados.Length).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        }

        ws.Range(filaEnc + 1, 3, r, 12).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(filaEnc + 1, 4, r, 4).Style.NumberFormat.Format = "#,##0";
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(filaEnc);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ---------------- PDF (HU 59) ----------------
    public byte[] GenerarPdf(List<ReporteProduccionFilaDto> filas, ReporteProduccionFiltro filtro)
    {
        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8));

                page.Header().Column(col =>
                {
                    col.Item().Text("FincaNova — Producción por lote y período").FontSize(14).Bold();
                    col.Item().Text($"{Filtros(filtro)} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}")
                        .FontColor(Colors.Grey.Darken1);
                });

                page.Content().PaddingVertical(8).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(3);
                        c.RelativeColumn(2.6f);
                        for (int i = 0; i < 10; i++) c.RelativeColumn(1);
                    });

                    t.Header(h =>
                    {
                        foreach (var e in Encabezados)
                            h.Cell().Element(Cabecera).Text(e);
                    });

                    foreach (var f in filas)
                    {
                        t.Cell().Element(Celda).Text(f.Terreno);
                        t.Cell().Element(Celda).Text(Periodo(f));
                        t.Cell().Element(Celda).AlignRight().Text(f.Hectareas.ToString("N2"));
                        t.Cell().Element(Celda).AlignRight().Text(f.Recolecciones.ToString());
                        t.Cell().Element(Celda).AlignRight().Text(f.Cajuelas.ToString("N2"));
                        t.Cell().Element(Celda).AlignRight().Text(f.RecolectadoKg.ToString("N2"));
                        t.Cell().Element(Celda).AlignRight().Text(f.SecadoKg.ToString("N2"));
                        t.Cell().Element(Celda).AlignRight().Text(f.ProcesadoKg.ToString("N2"));
                        t.Cell().Element(Celda).AlignRight().Text(f.MermaSecadoPct?.ToString("N2") ?? "—");
                        t.Cell().Element(Celda).AlignRight().Text(f.MermaTotalPct?.ToString("N2") ?? "—");
                        t.Cell().Element(Celda).AlignRight().Text(f.RecolectadoKgPorHa?.ToString("N2") ?? "—");
                        t.Cell().Element(Celda).AlignRight().Text(f.SecadoKgPorHa?.ToString("N2") ?? "—");
                    }

                    if (filas.Count > 0)
                    {
                        t.Cell().ColumnSpan(3).Element(Total).Text("Total").Bold();
                        t.Cell().Element(Total).AlignRight().Text(filas.Sum(x => x.Recolecciones).ToString()).Bold();
                        t.Cell().Element(Total).AlignRight().Text(filas.Sum(x => x.Cajuelas).ToString("N2")).Bold();
                        t.Cell().Element(Total).AlignRight().Text(filas.Sum(x => x.RecolectadoKg).ToString("N2")).Bold();
                        t.Cell().Element(Total).AlignRight().Text(filas.Sum(x => x.SecadoKg).ToString("N2")).Bold();
                        t.Cell().Element(Total).AlignRight().Text(filas.Sum(x => x.ProcesadoKg).ToString("N2")).Bold();
                        t.Cell().ColumnSpan(4).Element(Total).Text("");
                    }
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

    private static IContainer Cabecera(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).BorderBottom(1).Padding(3)
         .DefaultTextStyle(x => x.Bold());

    private static IContainer Celda(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3);

    private static IContainer Total(IContainer c) =>
        c.BorderTop(1).Padding(3);
}