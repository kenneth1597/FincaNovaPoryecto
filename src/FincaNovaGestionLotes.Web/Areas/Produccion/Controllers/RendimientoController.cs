using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Terrenos;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class RendimientoController : Controller
{
    private readonly AppDbContext _db;

    public RendimientoController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? periodoProductivoId)
    {
        var periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new OpcionSelectViewModel { Id = p.Id, Texto = p.Nombre })
            .ToListAsync();

        var periodoSeleccionado = periodoProductivoId ?? periodos.FirstOrDefault()?.Id;

        // Fincas y lotes; más abajo las fincas sin registros se quitan.
        var lotes = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado)
            .OrderBy(t => t.Codigo)
            .Select(t => new
            {
                t.Id,
                t.Codigo,
                t.Nombre,
                t.Tipo
            })
            .ToListAsync();

        var recoleccionesQuery = _db.Recolecciones.AsNoTracking().AsQueryable();
        var secadoQuery = _db.PesosSecado.AsNoTracking().AsQueryable();
        var procesadoQuery = _db.PesosProcesado.AsNoTracking().AsQueryable();

        if (periodoSeleccionado.HasValue)
        {
            recoleccionesQuery = recoleccionesQuery.Where(r => r.PeriodoProductivoId == periodoSeleccionado.Value);
            secadoQuery = secadoQuery.Where(s => s.PeriodoProductivoId == periodoSeleccionado.Value);
            procesadoQuery = procesadoQuery.Where(p => p.PeriodoProductivoId == periodoSeleccionado.Value);
        }

        var recoleccionesPorLote = await recoleccionesQuery
            .GroupBy(r => r.TerrenoId)
            .Select(g => new { TerrenoId = g.Key, Kg = g.Sum(x => x.PesoEstimadoKg), Cajuelas = g.Sum(x => x.Cajuelas) })
            .ToDictionaryAsync(x => x.TerrenoId, x => (x.Kg, x.Cajuelas));

        var secadoPorLote = await secadoQuery
            .GroupBy(s => s.TerrenoId)
            .Select(g => new { TerrenoId = g.Key, Total = g.Sum(x => x.PesoKg) })
            .ToDictionaryAsync(x => x.TerrenoId, x => x.Total);

        var procesadoPorLote = await procesadoQuery
            .GroupBy(p => p.TerrenoId)
            .Select(g => new { TerrenoId = g.Key, Total = g.Sum(x => x.PesoKg) })
            .ToDictionaryAsync(x => x.TerrenoId, x => x.Total);

        // Una finca solo aparece si se le registró producción directamente.
        var items = lotes
            .Where(l => l.Tipo == TipoTerreno.Lote
                     || recoleccionesPorLote.ContainsKey(l.Id)
                     || secadoPorLote.ContainsKey(l.Id)
                     || procesadoPorLote.ContainsKey(l.Id))
            .Select(l => new RendimientoLoteItemViewModel
        {
            TerrenoId = l.Id,
            Codigo = l.Codigo,
            Nombre = l.Nombre,
            Tipo = l.Tipo,
            PesoRecolectadoKg = recoleccionesPorLote.GetValueOrDefault(l.Id).Kg,
            Cajuelas = recoleccionesPorLote.GetValueOrDefault(l.Id).Cajuelas,
            PesoSecadoKg = secadoPorLote.GetValueOrDefault(l.Id),
            PesoProcesadoKg = procesadoPorLote.GetValueOrDefault(l.Id)
        }).ToList();

        return View(new RendimientoLoteFiltroViewModel
        {
            PeriodoProductivoId = periodoSeleccionado,
            Periodos = periodos,
            Items = items
        });
    }
}