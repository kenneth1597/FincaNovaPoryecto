using System.Globalization;
using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Controllers;

[Area("Finanzas")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class ReporteFinancieroController : Controller
{
    private readonly AppDbContext _db;
    private readonly ReporteFinancieroExportService _export;
    private readonly MovimientosFinancierosService _movimientos;

    public ReporteFinancieroController(AppDbContext db, ReporteFinancieroExportService export,
        MovimientosFinancierosService movimientos)
    {
        _db = db;
        _export = export;
        _movimientos = movimientos;
    }

    // HU-62: reporte consolidado de ingresos, egresos y balance, por período productivo y por mes,
    // con el detalle de ventas, gastos, recolección (cajuelas, trabajador, lote) y labores.
    [HttpGet]
    public async Task<IActionResult> Index(ReporteFinancieroViewModel filtro)
    {
        await ConstruirAsync(filtro);
        return View(filtro);
    }

    [HttpGet]
    public async Task<IActionResult> ExportarPdf(ReporteFinancieroViewModel filtro)
    {
        await ConstruirAsync(filtro);
        var bytes = _export.GenerarPdf(filtro, TextoPeriodo(filtro));
        return File(bytes, "application/pdf",
            $"reporte_financiero_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
    }

    [HttpGet]
    public async Task<IActionResult> ExportarExcel(ReporteFinancieroViewModel filtro)
    {
        await ConstruirAsync(filtro);
        var bytes = _export.GenerarExcel(filtro, TextoPeriodo(filtro));
        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"reporte_financiero_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    private static string TextoPeriodo(ReporteFinancieroViewModel filtro)
    {
        if (!filtro.PeriodoProductivoId.HasValue) return "Todos los períodos";
        var nombre = filtro.Periodos
            .FirstOrDefault(p => p.Value == filtro.PeriodoProductivoId.Value.ToString())?.Text;
        nombre ??= filtro.PeriodoProductivoId.Value.ToString();
        return nombre.StartsWith("Período", StringComparison.OrdinalIgnoreCase) ? nombre : $"Período: {nombre}";
    }

    private async Task ConstruirAsync(ReporteFinancieroViewModel filtro)
    {
        var ct = HttpContext.RequestAborted;
        var periodoId = filtro.PeriodoProductivoId;

        // Ventas, gastos y, leídos de sus módulos, los pagos de recolección y de labores.
        var todos = await _movimientos.ObtenerAsync(null, null, periodoId, ct);
        var ventas = todos.Where(m => m.Origen == OrigenMovimiento.Venta).ToList();
        var gastos = todos.Where(m => m.Origen == OrigenMovimiento.Gasto).ToList();
        var recoleccion = todos.Where(m => m.Origen == OrigenMovimiento.Recoleccion).ToList();
        var labores = todos.Where(m => m.Origen == OrigenMovimiento.Labor).ToList();

        filtro.Movimientos = todos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Creado).ToList();
        filtro.TotalIngresos = ventas.Sum(m => m.Monto);
        filtro.TotalGastos = gastos.Sum(m => m.Monto);
        filtro.TotalRecoleccion = recoleccion.Sum(m => m.Monto);
        filtro.TotalLabores = labores.Sum(m => m.Monto);
        filtro.TotalEgresos = filtro.TotalGastos + filtro.TotalRecoleccion + filtro.TotalLabores;
        filtro.PorPagar = recoleccion.Concat(labores).Where(m => m.Pagado == false).Sum(m => m.Monto);

        filtro.CajuelasPagadas = recoleccion.Sum(m => m.Cajuelas);
        filtro.CajuelasVendidas = ventas.Sum(m => m.Cajuelas);
        filtro.HorasLabores = labores.Sum(m => m.Cantidad ?? 0);
        filtro.CajuelasRecolectadas = await _db.Recolecciones.AsNoTracking()
            .Where(r => periodoId == null || r.PeriodoProductivoId == periodoId)
            .SumAsync(r => (decimal?)r.Cajuelas, ct) ?? 0;
        filtro.RecoleccionesSinPrecio = await _movimientos.RecoleccionesSinPrecioAsync(null, null, periodoId, ct);
        // Lo que no cae en ningún período: aparece aquí pero no en Costo de producción.
        filtro.GastosSinPeriodo = gastos.Where(m => m.PeriodoId == null).Sum(m => m.Monto);
        filtro.ManoObraSinPeriodo = labores.Where(m => m.PeriodoId == null).Sum(m => m.Monto);
        filtro.HorasSinPeriodo = labores.Where(m => m.PeriodoId == null).Sum(m => m.Cantidad ?? 0);
        filtro.GastosPlanilla = gastos
            .Where(m => MovimientosFinancierosService.CategoriasDePlanilla.Contains(m.Concepto, StringComparer.OrdinalIgnoreCase))
            .Sum(m => m.Monto);

        // Ingresos: por tipo de café (y unidad) y por comprador.
        filtro.IngresosPorTipo = ventas
            .GroupBy(m => new { m.TipoCafe, m.Unidad })
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key.TipoCafe is { } t ? Ui.TipoCafeTexto(t) : "Café",
                Nota = $"{g.Count()} {(g.Count() == 1 ? "venta" : "ventas")}",
                Cantidad = g.Sum(m => m.Cantidad ?? 0),
                Unidad = MovimientosFinancierosService.Unidades(2, g.Key.Unidad),
                Monto = g.Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        filtro.IngresosPorComprador = ventas
            .GroupBy(m => new { Comprador = m.Persona ?? "Sin comprador", m.Unidad })
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key.Comprador,
                Nota = string.Join(", ", g.Select(m => m.TipoCafe).Distinct().Select(t => t is { } x ? Ui.TipoCafeTexto(x) : "Café")),
                Cantidad = g.Sum(m => m.Cantidad ?? 0),
                Unidad = MovimientosFinancierosService.Unidades(2, g.Key.Unidad),
                Monto = g.Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        // Egresos por concepto.
        var conceptos = new List<FilaDetalle>();
        if (recoleccion.Count > 0)
            conceptos.Add(new FilaDetalle
            {
                Nombre = "Pago de recolección",
                Nota = "Tomado de Recolecciones",
                Cantidad = filtro.CajuelasPagadas,
                Unidad = "cajuelas",
                Monto = filtro.TotalRecoleccion,
                PorPagar = recoleccion.Where(m => m.Pagado == false).Sum(m => m.Monto)
            });
        if (labores.Count > 0)
            conceptos.Add(new FilaDetalle
            {
                Nombre = "Mano de obra de labores",
                Nota = "Tomado de Labores",
                Cantidad = filtro.HorasLabores,
                Unidad = "h",
                Monto = filtro.TotalLabores,
                PorPagar = labores.Where(m => m.Pagado == false).Sum(m => m.Monto)
            });
        conceptos.AddRange(gastos
            .GroupBy(m => m.Concepto)
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key,
                Nota = $"Registrado en Gastos · {g.Count()} {(g.Count() == 1 ? "gasto" : "gastos")}",
                SinEstadoPago = true,
                Monto = g.Sum(m => m.Monto)
            }));
        filtro.EgresosPorConcepto = conceptos.OrderByDescending(f => f.Monto).ToList();

        // Recolección: a quién se pagó y de qué lote.
        filtro.RecoleccionPorTrabajador = recoleccion
            .GroupBy(m => m.Persona ?? "—")
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key,
                Nota = string.Join(", ", g.Select(m => m.TerrenoCodigo).Distinct().OrderBy(x => x)),
                Cantidad = g.Sum(m => m.Cajuelas),
                Unidad = "cajuelas",
                Monto = g.Sum(m => m.Monto),
                PorPagar = g.Where(m => m.Pagado == false).Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        filtro.RecoleccionPorLote = recoleccion
            .GroupBy(m => new { m.TerrenoCodigo, m.TerrenoNombre })
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key.TerrenoCodigo ?? "—",
                Nota = g.Key.TerrenoNombre,
                Cantidad = g.Sum(m => m.Cajuelas),
                Unidad = "cajuelas",
                Monto = g.Sum(m => m.Monto),
                PorPagar = g.Where(m => m.Pagado == false).Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        // Labores: a quién se le debe y qué trabajos fueron.
        filtro.LaboresPorTrabajador = labores
            .GroupBy(m => m.Persona ?? "—")
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key,
                Nota = string.Join(", ", g.Select(m => $"{m.Detalle} ({m.TerrenoCodigo})").Distinct().OrderBy(x => x)),
                Cantidad = g.Sum(m => m.Cantidad ?? 0),
                Unidad = "h",
                Monto = g.Sum(m => m.Monto),
                PorPagar = g.Where(m => m.Pagado == false).Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        filtro.LaboresPorTipo = labores
            .GroupBy(m => m.Detalle ?? "Labor")
            .Select(g => new FilaDetalle
            {
                Nombre = g.Key,
                Nota = string.Join(", ", g.Select(m => m.TerrenoCodigo).Distinct().OrderBy(x => x)),
                Cantidad = g.Sum(m => m.Cantidad ?? 0),
                Unidad = "h",
                Monto = g.Sum(m => m.Monto),
                PorPagar = g.Where(m => m.Pagado == false).Sum(m => m.Monto)
            })
            .OrderByDescending(f => f.Monto)
            .ToList();

        filtro.Gastos = gastos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Creado).ToList();

        // Totales por período; lo que no tiene período se muestra aparte para que los totales cuadren.
        var nombres = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new { p.Id, p.Nombre })
            .ToListAsync(ct);
        var porPeriodo = todos.GroupBy(m => m.PeriodoId).ToDictionary(g => g.Key ?? 0, g => g.ToList());

        var filasPeriodo = nombres
            .Where(p => porPeriodo.ContainsKey(p.Id))
            .Select(p => Resumen(p.Nombre, porPeriodo[p.Id]))
            .ToList();
        if (porPeriodo.TryGetValue(0, out var sinPeriodo))
            filasPeriodo.Add(Resumen("Sin período asignado", sinPeriodo));
        filtro.PorPeriodo = filasPeriodo;

        // Totales por mes, del más reciente al más antiguo.
        var cultura = new CultureInfo("es-CR");
        filtro.PorMes = todos
            .GroupBy(m => new DateTime(m.Fecha.Year, m.Fecha.Month, 1))
            .OrderByDescending(g => g.Key)
            .Select(g => Resumen(cultura.TextInfo.ToTitleCase(g.Key.ToString("MMMM yyyy", cultura)), g))
            .ToList();

        filtro.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.Id)
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Nombre })
            .ToListAsync(ct);
    }

    private static ResumenFinancieroViewModel Resumen(string nombre, IEnumerable<MovimientoFinanciero> movimientos) => new()
    {
        Nombre = nombre,
        Ingresos = movimientos.Where(m => m.EsIngreso).Sum(m => m.Monto),
        Egresos = movimientos.Where(m => !m.EsIngreso).Sum(m => m.Monto)
    };
}
