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
public class ControlFinancieroController : Controller
{
    private readonly AppDbContext _db;
    private readonly MovimientosFinancierosService _movimientos;

    public ControlFinancieroController(AppDbContext db, MovimientosFinancierosService movimientos)
    {
        _db = db;
        _movimientos = movimientos;
    }

    // Control de ingresos (ventas) y egresos (gastos, pago de recolección y de labores) con balance.
    // Recolección y labores se leen de sus módulos: no se registran otra vez en Finanzas.
    [HttpGet]
    public async Task<IActionResult> Index(ControlFinancieroViewModel filtro, CancellationToken ct)
    {
        if (filtro.Desde.HasValue && filtro.Hasta.HasValue && filtro.Desde > filtro.Hasta)
            ModelState.AddModelError(nameof(filtro.Hasta), "La fecha final no puede ser anterior a la inicial.");

        var todos = await _movimientos.ObtenerAsync(filtro.Desde, filtro.Hasta, filtro.PeriodoProductivoId, ct);

        filtro.TotalIngresos = todos.Where(m => m.EsIngreso).Sum(m => m.Monto);
        filtro.TotalEgresos = todos.Where(m => !m.EsIngreso).Sum(m => m.Monto);
        filtro.TotalGastos = todos.Where(m => m.Origen == OrigenMovimiento.Gasto).Sum(m => m.Monto);
        filtro.TotalRecoleccion = todos.Where(m => m.Origen == OrigenMovimiento.Recoleccion).Sum(m => m.Monto);
        filtro.TotalLabores = todos.Where(m => m.Origen == OrigenMovimiento.Labor).Sum(m => m.Monto);

        filtro.EgresosPorCategoria = todos
            .Where(m => !m.EsIngreso)
            .GroupBy(m => new { m.Concepto, m.Origen })
            .Select(g => new EgresoCategoriaViewModel
            {
                Categoria = g.Key.Concepto,
                Total = g.Sum(m => m.Monto),
                Origen = g.Key.Origen switch
                {
                    OrigenMovimiento.Recoleccion => "De Recolecciones",
                    OrigenMovimiento.Labor => "De Labores",
                    _ => null
                }
            })
            .OrderByDescending(c => c.Total)
            .ToList();

        filtro.GastosPlanilla = todos
            .Where(m => m.Origen == OrigenMovimiento.Gasto
                     && MovimientosFinancierosService.CategoriasDePlanilla.Contains(m.Concepto, StringComparer.OrdinalIgnoreCase))
            .Sum(m => m.Monto);
        filtro.RecoleccionesSinPrecio = await _movimientos.RecoleccionesSinPrecioAsync(
            filtro.Desde, filtro.Hasta, filtro.PeriodoProductivoId, ct);

        var visibles = filtro.Tipo switch
        {
            "ingresos" => todos.Where(m => m.EsIngreso),
            "egresos" => todos.Where(m => !m.EsIngreso),
            _ => todos
        };
        var lista = visibles.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Creado).ToList();
        filtro.TablaIngresos = lista.Where(m => m.EsIngreso).Sum(m => m.Monto);
        filtro.TablaEgresos = lista.Where(m => !m.EsIngreso).Sum(m => m.Monto);

        var (pagina, paginacion) = lista.Paginar(filtro.Pagina);
        filtro.Movimientos = pagina;
        filtro.Paginacion = paginacion;
        filtro.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.Id)
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Nombre })
            .ToListAsync(ct);

        return View(filtro);
    }
}
