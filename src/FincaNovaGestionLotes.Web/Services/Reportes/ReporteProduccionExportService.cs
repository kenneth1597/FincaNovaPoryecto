using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

/// <summary>
/// HU 59/60: reporte de producción por lote y período en PDF y Excel.
/// Los dos llevan el mismo contenido y orden: resumen, "en pocas palabras",
/// tabla de lo recolectado, tabla de secado y procesado, y qué significa cada columna.
/// </summary>
public class ReporteProduccionExportService
{
    // Colores de la aplicación (paleta "café y hoja").
    private const string Cafe = "#5A3A22";
    private const string VerdeClaro = "#EAF1E1";
    private const string Linea = "#D9E2CF";
    private const string TextoSuave = "#5C5C5C";

    /// <summary>Totales de todas las filas, con los porcentajes calculados sobre el total (no promediados).</summary>
    private sealed class Totales
    {
        public int Recolecciones;
        public decimal Cajuelas, RecolectadoKg, SecadoKg, ProcesadoKg, Hectareas;

        public decimal? MermaSecadoPct => RecolectadoKg > 0 && SecadoKg > 0 ? Math.Round((RecolectadoKg - SecadoKg) / RecolectadoKg * 100, 2) : null;
        public decimal? MermaTotalPct => RecolectadoKg > 0 && ProcesadoKg > 0 ? Math.Round((RecolectadoKg - ProcesadoKg) / RecolectadoKg * 100, 2) : null;
        public decimal? RecolectadoKgPorHa => Hectareas > 0 ? Math.Round(RecolectadoKg / Hectareas, 2) : null;
        public decimal? SecadoKgPorHa => Hectareas > 0 && SecadoKg > 0 ? Math.Round(SecadoKg / Hectareas, 2) : null;

        public static Totales De(List<ReporteProduccionFilaDto> filas) => new()
        {
            Recolecciones = filas.Sum(f => f.Recolecciones),
            Cajuelas = filas.Sum(f => f.Cajuelas),
            RecolectadoKg = filas.Sum(f => f.RecolectadoKg),
            SecadoKg = filas.Sum(f => f.SecadoKg),
            ProcesadoKg = filas.Sum(f => f.ProcesadoKg),
            // Cada lote cuenta su área una sola vez aunque aparezca en varios períodos.
            Hectareas = filas.GroupBy(f => f.TerrenoId).Sum(g => g.First().Hectareas)
        };
    }

    private static readonly (string Termino, string Significado)[] Glosario =
    {
        ("Kilos recolectados", "Peso estimado del café en fruta: cajuelas × kilos por cajuela."),
        ("Kilos secos", "Peso del café después del secado."),
        ("Pérdida al secar", "Cuánto peso se pierde del café en fruta al secarlo."),
        ("Pérdida total", "Cuánto peso se pierde desde el café en fruta hasta el café procesado."),
        ("Kilos por hectárea", "Rendimiento del lote: kilos ÷ hectáreas del lote.")
    };

    private static string Periodo(ReporteProduccionFilaDto f) =>
        $"{f.PeriodoInicio:dd/MM/yyyy} – {(f.PeriodoFin.HasValue ? f.PeriodoFin.Value.ToString("dd/MM/yyyy") : "en curso")}";

    private static string EstadoPeriodo(ReporteProduccionFilaDto f) => f.PeriodoCerrado ? "Cerrado" : "Abierto";

    private static (string Codigo, string Nombre) PartesTerreno(ReporteProduccionFilaDto f)
    {
        var partes = f.Terreno.Split(" — ", 2);
        return (partes[0], partes.Length > 1 ? partes[1] : "");
    }

    private static string Filtros(ReporteProduccionFiltro f)
    {
        var partes = new List<string>();
        if (f.Desde.HasValue) partes.Add($"Desde {f.Desde:dd/MM/yyyy}");
        if (f.Hasta.HasValue) partes.Add($"Hasta {f.Hasta:dd/MM/yyyy}");
        return partes.Count == 0 ? "Todas las fechas" : string.Join(" · ", partes);
    }

    private static string Kg(decimal v) => $"{v:N2} kg";
    private static string Pct(decimal? v) => v is { } p ? $"{p:0.0} %" : "—";
    private static string KgHa(decimal? v) => v is { } k ? $"{k:N2} kg" : "—";

    /// <summary>Las mismas frases en el PDF y en el Excel.</summary>
    private static List<string> Explicacion(Totales t, int lotes)
    {
        var lineas = new List<string>
        {
            $"Se recogieron {t.Cajuelas:#,##0.##} cajuelas en {t.Recolecciones} {(t.Recolecciones == 1 ? "recolección" : "recolecciones")} " +
            $"de {lotes} {(lotes == 1 ? "finca o lote" : "fincas o lotes")}: unos {Kg(t.RecolectadoKg)} de café en fruta."
        };
        lineas.Add(t.SecadoKg > 0
            ? $"Al secarlo quedaron {Kg(t.SecadoKg)}; se perdió el {Pct(t.MermaSecadoPct)} del peso."
            : "Todavía no hay pesos de secado registrados.");
        lineas.Add(t.ProcesadoKg > 0
            ? $"Ya procesado quedaron {Kg(t.ProcesadoKg)}; desde la fruta se perdió el {Pct(t.MermaTotalPct)} del peso."
            : "Todavía no hay pesos de café procesado registrados.");
        if (t.RecolectadoKgPorHa is { } kh)
            lineas.Add($"Rendimiento: {Kg(kh)} de café en fruta por hectárea.");
        return lineas;
    }

    // =====================================================================
    // PDF (HU 59)
    // =====================================================================
    public byte[] GenerarPdf(List<ReporteProduccionFilaDto> filas, ReporteProduccionFiltro filtro)
    {
        var tot = Totales.De(filas);
        var lotes = filas.Select(f => f.TerrenoId).Distinct().Count();

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor("#1F1F1F"));

                page.Header().PaddingBottom(8).BorderBottom(2).BorderColor(Cafe).PaddingBottom(6).Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text("FincaNova — Producción por lote y período").FontSize(18).Bold().FontColor(Cafe);
                        col.Item().Text($"{Filtros(filtro)} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}").FontColor(TextoSuave);
                    });
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(11);

                    if (filas.Count == 0)
                    {
                        col.Item().Text("No hay recolecciones ni pesos registrados con este filtro.").FontSize(12);
                        return;
                    }

                    // Resumen en cuatro cuadros del mismo tamaño.
                    col.Item().Row(row =>
                    {
                        row.Spacing(10);
                        Kpi(row.RelativeItem(), "Cajuelas recolectadas", $"{tot.Cajuelas:#,##0.##}", $"{tot.Recolecciones} recolecciones");
                        Kpi(row.RelativeItem(), "Kilos recolectados", Kg(tot.RecolectadoKg), "Café en fruta");
                        Kpi(row.RelativeItem(), "Kilos secos", Kg(tot.SecadoKg), $"Pérdida al secar: {Pct(tot.MermaSecadoPct)}");
                        Kpi(row.RelativeItem(), "Kilos procesados", Kg(tot.ProcesadoKg), $"Pérdida total: {Pct(tot.MermaTotalPct)}");
                    });

                    // En pocas palabras
                    col.Item().Background(Colors.White).Border(1).BorderColor(Linea)
                        .BorderLeft(5).BorderColor(Cafe).Padding(10).Column(b =>
                        {
                            b.Spacing(3);
                            b.Item().Text("En pocas palabras").FontSize(12).Bold().FontColor(Cafe);
                            foreach (var linea in Explicacion(tot, lotes))
                                b.Item().Text("• " + linea);
                        });

                    // Tabla 1: lo recolectado
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(5).Text("1. Lo recolectado").FontSize(13).Bold().FontColor(Cafe);
                        sec.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(AnchoTerreno);
                                c.ConstantColumn(AnchoPeriodo);
                                c.RelativeColumn(1.4f);  // Hectáreas
                                c.RelativeColumn(1.5f);  // Recolecciones
                                c.RelativeColumn(1.4f);  // Cajuelas
                                c.RelativeColumn(1.9f);  // Kilos recolectados
                                c.RelativeColumn(1.9f);  // Kilos por hectárea
                            });
                            t.Header(h =>
                            {
                                h.Cell().Element(Cabecera).Text("Finca o lote");
                                h.Cell().Element(Cabecera).Text("Período");
                                h.Cell().Element(Cabecera).AlignRight().Text("Hectáreas");
                                h.Cell().Element(Cabecera).AlignRight().Text("Recolecciones");
                                h.Cell().Element(Cabecera).AlignRight().Text("Cajuelas");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos recolectados");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos por hectárea");
                            });
                            foreach (var f in filas)
                            {
                                CeldaTerreno(t, f);
                                CeldaPeriodo(t, f);
                                t.Cell().Element(Celda).AlignRight().Text($"{f.Hectareas:N2}");
                                t.Cell().Element(Celda).AlignRight().Text($"{f.Recolecciones}");
                                t.Cell().Element(Celda).AlignRight().Text($"{f.Cajuelas:#,##0.##}");
                                t.Cell().Element(Celda).AlignRight().Text(Kg(f.RecolectadoKg));
                                t.Cell().Element(Celda).AlignRight().Text(KgHa(f.RecolectadoKgPorHa));
                            }
                            t.Cell().ColumnSpan(2).Element(Total).Text("Total").Bold();
                            t.Cell().Element(Total).AlignRight().Text($"{tot.Hectareas:N2}").Bold();
                            t.Cell().Element(Total).AlignRight().Text($"{tot.Recolecciones}").Bold();
                            t.Cell().Element(Total).AlignRight().Text($"{tot.Cajuelas:#,##0.##}").Bold();
                            t.Cell().Element(Total).AlignRight().Text(Kg(tot.RecolectadoKg)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(KgHa(tot.RecolectadoKgPorHa)).Bold();
                        });
                    });

                    // Tabla 2: secado y procesado
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(5).Text("2. Secado y procesado").FontSize(13).Bold().FontColor(Cafe);
                        sec.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.ConstantColumn(AnchoTerreno);
                                c.ConstantColumn(AnchoPeriodo);
                                c.RelativeColumn(1.9f);  // Kilos recolectados
                                c.RelativeColumn(1.7f);  // Kilos secos
                                c.RelativeColumn(1.5f);  // Pérdida al secar
                                c.RelativeColumn(1.8f);  // Kilos procesados
                                c.RelativeColumn(1.4f);  // Pérdida total
                                c.RelativeColumn(1.9f);  // Kilos secos por hectárea
                            });
                            t.Header(h =>
                            {
                                h.Cell().Element(Cabecera).Text("Finca o lote");
                                h.Cell().Element(Cabecera).Text("Período");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos recolectados");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos secos");
                                h.Cell().Element(Cabecera).AlignRight().Text("Pérdida al secar");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos procesados");
                                h.Cell().Element(Cabecera).AlignRight().Text("Pérdida total");
                                h.Cell().Element(Cabecera).AlignRight().Text("Kilos secos por hectárea");
                            });
                            foreach (var f in filas)
                            {
                                CeldaTerreno(t, f);
                                CeldaPeriodo(t, f);
                                t.Cell().Element(Celda).AlignRight().Text(Kg(f.RecolectadoKg));
                                t.Cell().Element(Celda).AlignRight().Text(f.SecadoKg > 0 ? Kg(f.SecadoKg) : "—");
                                t.Cell().Element(Celda).AlignRight().Text(Pct(f.MermaSecadoPct));
                                t.Cell().Element(Celda).AlignRight().Text(f.ProcesadoKg > 0 ? Kg(f.ProcesadoKg) : "—");
                                t.Cell().Element(Celda).AlignRight().Text(Pct(f.MermaTotalPct));
                                t.Cell().Element(Celda).AlignRight().Text(KgHa(f.SecadoKgPorHa));
                            }
                            t.Cell().ColumnSpan(2).Element(Total).Text("Total").Bold();
                            t.Cell().Element(Total).AlignRight().Text(Kg(tot.RecolectadoKg)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(Kg(tot.SecadoKg)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(Pct(tot.MermaSecadoPct)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(Kg(tot.ProcesadoKg)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(Pct(tot.MermaTotalPct)).Bold();
                            t.Cell().Element(Total).AlignRight().Text(KgHa(tot.SecadoKgPorHa)).Bold();
                        });
                    });

                    // Qué significa cada columna (no se parte entre dos páginas)
                    col.Item().ShowEntire().Column(g =>
                    {
                        g.Spacing(2);
                        g.Item().Text("¿Qué significa cada columna?").FontSize(11).Bold().FontColor(Cafe);
                        foreach (var (termino, significado) in Glosario)
                            g.Item().Text(x =>
                            {
                                x.Span(termino + ": ").SemiBold();
                                x.Span(significado).FontColor(TextoSuave);
                            });
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontColor(TextoSuave).FontSize(9));
                    x.Span("Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    // Las dos tablas usan el mismo ancho para "Finca o lote" y "Período", así quedan alineadas.
    private const float AnchoTerreno = 150;
    private const float AnchoPeriodo = 150;

    private static void Kpi(IContainer c, string titulo, string valor, string nota)
    {
        c.Border(1).BorderColor(Linea).Background(Colors.White).Padding(10).Column(col =>
        {
            col.Item().Text(titulo).FontColor(TextoSuave);
            col.Item().Text(valor).FontSize(16).Bold().FontColor(Cafe);
            col.Item().Text(nota).FontSize(9).FontColor(TextoSuave);
        });
    }

    private static void CeldaTerreno(TableDescriptor t, ReporteProduccionFilaDto f)
    {
        var (codigo, nombre) = PartesTerreno(f);
        t.Cell().Element(Celda).Column(c =>
        {
            c.Item().Text(codigo).SemiBold();
            if (nombre.Length > 0) c.Item().Text(nombre).FontSize(8.5f).FontColor(TextoSuave);
        });
    }

    private static void CeldaPeriodo(TableDescriptor t, ReporteProduccionFilaDto f)
    {
        t.Cell().Element(Celda).Column(c =>
        {
            c.Item().Text(Periodo(f));
            c.Item().Text(EstadoPeriodo(f)).FontSize(8.5f).FontColor(TextoSuave);
        });
    }

    private static IContainer Cabecera(IContainer c) =>
        c.Background(VerdeClaro).BorderBottom(1.5f).BorderColor(Cafe)
         .PaddingVertical(6).PaddingHorizontal(5).AlignBottom()
         .DefaultTextStyle(x => x.Bold().FontColor(Cafe));

    private static IContainer Celda(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Linea).PaddingVertical(6).PaddingHorizontal(5).AlignMiddle();

    private static IContainer Total(IContainer c) =>
        c.Background(VerdeClaro).BorderTop(1.5f).BorderColor(Cafe).PaddingVertical(6).PaddingHorizontal(5);

    // =====================================================================
    // EXCEL (HU 60) — mismo contenido y orden que el PDF
    // =====================================================================
    private const int Columnas = 9;
    private static readonly XLColor XCafe = XLColor.FromHtml(Cafe);
    private static readonly XLColor XVerdeClaro = XLColor.FromHtml(VerdeClaro);
    private static readonly XLColor XTextoSuave = XLColor.FromHtml(TextoSuave);
    private const string FormatoKg = "#,##0.00 \"kg\"";
    private const string FormatoPct = "0.0 \"%\"";
    private const string FormatoNumero = "#,##0.##";

    public byte[] GenerarExcel(List<ReporteProduccionFilaDto> filas, ReporteProduccionFiltro filtro)
    {
        var tot = Totales.De(filas);
        var lotes = filas.Select(f => f.TerrenoId).Distinct().Count();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Producción");
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 11;

        ws.Cell(1, 1).Value = "FincaNova — Producción por lote y período";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 16;
        ws.Cell(1, 1).Style.Font.FontColor = XCafe;
        ws.Cell(2, 1).Value = $"{Filtros(filtro)} · Generado {DateTime.Now:dd/MM/yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.FontColor = XTextoSuave;
        ws.Range(2, 1, 2, Columnas).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        ws.Range(2, 1, 2, Columnas).Style.Border.BottomBorderColor = XCafe;

        int r = 4;
        if (filas.Count == 0)
        {
            ws.Cell(r, 1).Value = "No hay recolecciones ni pesos registrados con este filtro.";
            AnchosColumnas(ws);
            return Guardar(wb);
        }

        // Resumen
        r = TituloSeccion(ws, r, "Resumen");
        r = Dato(ws, r, "Cajuelas recolectadas", tot.Cajuelas, FormatoNumero, $"{tot.Recolecciones} recolecciones");
        r = Dato(ws, r, "Kilos recolectados", tot.RecolectadoKg, FormatoKg, "Café en fruta");
        r = Dato(ws, r, "Kilos secos", tot.SecadoKg, FormatoKg, $"Pérdida al secar: {Pct(tot.MermaSecadoPct)}");
        r = Dato(ws, r, "Kilos procesados", tot.ProcesadoKg, FormatoKg, $"Pérdida total: {Pct(tot.MermaTotalPct)}");

        // En pocas palabras
        r = TituloSeccion(ws, r + 1, "En pocas palabras");
        foreach (var linea in Explicacion(tot, lotes))
        {
            var rango = ws.Range(r, 1, r, Columnas).Merge();
            rango.Value = "• " + linea;
            rango.Style.Alignment.WrapText = true;
            ws.Row(r).Height = 18;
            r++;
        }

        // Tabla 1
        r = TituloSeccion(ws, r + 1, "1. Lo recolectado");
        Encabezado(ws, r, ("Finca o lote", false), ("Nombre", false), ("Período", false), ("Hectáreas", true),
            ("Recolecciones", true), ("Cajuelas", true), ("Kilos recolectados", true), ("Kilos por hectárea", true));
        int ini = r + 1;
        foreach (var f in filas)
        {
            r++;
            var (codigo, nombre) = PartesTerreno(f);
            ws.Cell(r, 1).Value = codigo;
            ws.Cell(r, 2).Value = nombre;
            ws.Cell(r, 3).Value = $"{Periodo(f)} ({EstadoPeriodo(f).ToLowerInvariant()})";
            ws.Cell(r, 4).Value = f.Hectareas;
            ws.Cell(r, 5).Value = f.Recolecciones;
            ws.Cell(r, 6).Value = f.Cajuelas;
            ws.Cell(r, 7).Value = f.RecolectadoKg;
            ws.Cell(r, 8).FormulaA1 = $"IF(D{r}>0,G{r}/D{r},\"—\")";
            FilaDatos(ws, r);
        }
        r++;
        ws.Cell(r, 1).Value = "Total";
        ws.Cell(r, 4).Value = tot.Hectareas;
        ws.Cell(r, 5).FormulaA1 = $"SUM(E{ini}:E{r - 1})";
        ws.Cell(r, 6).FormulaA1 = $"SUM(F{ini}:F{r - 1})";
        ws.Cell(r, 7).FormulaA1 = $"SUM(G{ini}:G{r - 1})";
        ws.Cell(r, 8).FormulaA1 = $"IF(D{r}>0,G{r}/D{r},\"—\")";
        FilaTotal(ws, r);
        ws.Range(ini, 4, r, 4).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(ini, 5, r, 5).Style.NumberFormat.Format = "#,##0";
        ws.Range(ini, 6, r, 6).Style.NumberFormat.Format = FormatoNumero;
        ws.Range(ini, 7, r, 8).Style.NumberFormat.Format = FormatoKg;

        // Tabla 2 (mismas tres primeras columnas que la tabla 1, para que queden alineadas)
        r = TituloSeccion(ws, r + 2, "2. Secado y procesado");
        Encabezado(ws, r, ("Finca o lote", false), ("Nombre", false), ("Período", false), ("Kilos recolectados", true),
            ("Kilos secos", true), ("Pérdida al secar", true), ("Kilos procesados", true), ("Pérdida total", true),
            ("Kilos secos por hectárea", true));
        ini = r + 1;
        foreach (var f in filas)
        {
            r++;
            var (codigo, nombre) = PartesTerreno(f);
            ws.Cell(r, 1).Value = codigo;
            ws.Cell(r, 2).Value = nombre;
            ws.Cell(r, 3).Value = $"{Periodo(f)} ({EstadoPeriodo(f).ToLowerInvariant()})";
            ws.Cell(r, 4).Value = f.RecolectadoKg;
            ws.Cell(r, 5).Value = f.SecadoKg;
            ws.Cell(r, 6).FormulaA1 = $"IF(AND(D{r}>0,E{r}>0),(D{r}-E{r})/D{r}*100,\"—\")";
            ws.Cell(r, 7).Value = f.ProcesadoKg;
            ws.Cell(r, 8).FormulaA1 = $"IF(AND(D{r}>0,G{r}>0),(D{r}-G{r})/D{r}*100,\"—\")";
            if (f.SecadoKgPorHa is { } kh) ws.Cell(r, 9).Value = kh; else ws.Cell(r, 9).Value = "—";
            FilaDatos(ws, r);
        }
        r++;
        ws.Cell(r, 1).Value = "Total";
        ws.Cell(r, 4).FormulaA1 = $"SUM(D{ini}:D{r - 1})";
        ws.Cell(r, 5).FormulaA1 = $"SUM(E{ini}:E{r - 1})";
        ws.Cell(r, 6).FormulaA1 = $"IF(AND(D{r}>0,E{r}>0),(D{r}-E{r})/D{r}*100,\"—\")";
        ws.Cell(r, 7).FormulaA1 = $"SUM(G{ini}:G{r - 1})";
        ws.Cell(r, 8).FormulaA1 = $"IF(AND(D{r}>0,G{r}>0),(D{r}-G{r})/D{r}*100,\"—\")";
        if (tot.SecadoKgPorHa is { } th) ws.Cell(r, 9).Value = th; else ws.Cell(r, 9).Value = "—";
        FilaTotal(ws, r);
        ws.Range(ini, 4, r, 5).Style.NumberFormat.Format = FormatoKg;
        ws.Range(ini, 7, r, 7).Style.NumberFormat.Format = FormatoKg;
        ws.Range(ini, 9, r, 9).Style.NumberFormat.Format = FormatoKg;
        ws.Range(ini, 6, r, 6).Style.NumberFormat.Format = FormatoPct;
        ws.Range(ini, 8, r, 8).Style.NumberFormat.Format = FormatoPct;

        // Glosario
        r = TituloSeccion(ws, r + 2, "¿Qué significa cada columna?");
        foreach (var (termino, significado) in Glosario)
        {
            ws.Cell(r, 1).Value = termino;
            ws.Cell(r, 1).Style.Font.Bold = true;
            var rango = ws.Range(r, 2, r, Columnas).Merge();
            rango.Value = significado;
            rango.Style.Font.FontColor = XTextoSuave;
            r++;
        }

        AnchosColumnas(ws);
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        return Guardar(wb);
    }

    private static byte[] Guardar(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void AnchosColumnas(IXLWorksheet ws)
    {
        ws.Column(1).Width = 24;
        ws.Column(2).Width = 34;
        ws.Column(3).Width = 34;
        for (int c = 4; c <= Columnas; c++) ws.Column(c).Width = 17;
    }

    private static int TituloSeccion(IXLWorksheet ws, int r, string titulo)
    {
        ws.Cell(r, 1).Value = titulo;
        ws.Cell(r, 1).Style.Font.Bold = true;
        ws.Cell(r, 1).Style.Font.FontSize = 13;
        ws.Cell(r, 1).Style.Font.FontColor = XCafe;
        ws.Row(r).Height = 22;
        return r + 1;
    }

    private static int Dato(IXLWorksheet ws, int r, string etiqueta, decimal valor, string formato, string nota)
    {
        ws.Cell(r, 1).Value = etiqueta;
        ws.Cell(r, 1).Style.Font.Bold = true;
        ws.Cell(r, 2).Value = valor;
        ws.Cell(r, 2).Style.NumberFormat.Format = formato;
        ws.Cell(r, 2).Style.Font.Bold = true;
        ws.Cell(r, 2).Style.Font.FontColor = XCafe;
        ws.Cell(r, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        ws.Cell(r, 3).Value = nota;
        ws.Cell(r, 3).Style.Font.FontColor = XTextoSuave;
        return r + 1;
    }

    private static void Encabezado(IXLWorksheet ws, int fila, params (string Texto, bool Numero)[] columnas)
    {
        for (int i = 0; i < columnas.Length; i++)
        {
            var c = ws.Cell(fila, i + 1);
            c.Value = columnas[i].Texto;
            c.Style.Font.Bold = true;
            c.Style.Font.FontColor = XCafe;
            c.Style.Fill.BackgroundColor = XVerdeClaro;
            c.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            c.Style.Border.BottomBorderColor = XCafe;
            c.Style.Alignment.WrapText = true;
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
            c.Style.Alignment.Horizontal = columnas[i].Numero ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        }
        ws.Row(fila).Height = 32;
    }

    private static void FilaDatos(IXLWorksheet ws, int r)
    {
        var rango = ws.Range(r, 1, r, Columnas);
        rango.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        rango.Style.Border.BottomBorderColor = XLColor.FromHtml(Linea);
        rango.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Range(r, 4, r, Columnas).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Cell(r, 1).Style.Font.Bold = true;
        ws.Row(r).Height = 20;
    }

    private static void FilaTotal(IXLWorksheet ws, int r)
    {
        var rango = ws.Range(r, 1, r, Columnas);
        rango.Style.Font.Bold = true;
        rango.Style.Fill.BackgroundColor = XVerdeClaro;
        rango.Style.Border.TopBorder = XLBorderStyleValues.Medium;
        rango.Style.Border.TopBorderColor = XCafe;
        ws.Range(r, 4, r, Columnas).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Row(r).Height = 20;
    }
}
