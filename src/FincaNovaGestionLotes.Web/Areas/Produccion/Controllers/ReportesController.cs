using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class ReportesController : Controller
{
    private readonly AppDbContext _db;
    private readonly ReporteProduccionService _reporte;
    private readonly ReporteProduccionExportService _export;

    public ReportesController(
        AppDbContext db,
        ReporteProduccionService reporte,
        ReporteProduccionExportService export)
    {
        _db = db;
        _reporte = reporte;
        _export = export;
    }

    [HttpGet]
    public async Task<IActionResult> ProduccionLotePeriodo(
        ReporteProduccionViewModel vm, CancellationToken ct)
    {
        vm.Terrenos = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado)
            .OrderBy(t => t.Codigo)
            .Select(t => new SelectListItem(t.Codigo + " — " + t.Nombre, t.Id.ToString()))
            .ToListAsync(ct);

        var periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new { p.Id, p.FechaInicio, p.FechaFin })
            .ToListAsync(ct);

        vm.Periodos = periodos
            .Select(p => new SelectListItem(
                $"{p.FechaInicio:dd/MM/yyyy} – {(p.FechaFin.HasValue ? p.FechaFin.Value.ToString("dd/MM/yyyy") : "en curso")}",
                p.Id.ToString()))
            .ToList();

        vm.Filas = await _reporte.GenerarAsync(ToFiltro(vm), ct);

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> ExportarPdf(ReporteProduccionViewModel vm, CancellationToken ct)
    {
        var filtro = ToFiltro(vm);
        var filas = await _reporte.GenerarAsync(filtro, ct);
        var bytes = _export.GenerarPdf(filas, filtro);
        return File(bytes, "application/pdf",
            $"produccion_lote_periodo_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
    }

    [HttpGet]
    public async Task<IActionResult> ExportarExcel(ReporteProduccionViewModel vm, CancellationToken ct)
    {
        var filtro = ToFiltro(vm);
        var filas = await _reporte.GenerarAsync(filtro, ct);
        var bytes = _export.GenerarExcel(filas, filtro);
        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"produccion_lote_periodo_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    private static ReporteProduccionFiltro ToFiltro(ReporteProduccionViewModel vm) =>
        new(vm.TerrenoId, vm.PeriodoProductivoId, vm.Desde, vm.Hasta);
}