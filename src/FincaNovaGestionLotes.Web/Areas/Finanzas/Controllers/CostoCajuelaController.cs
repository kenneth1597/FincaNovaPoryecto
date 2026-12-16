using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Controllers;

[Area("Finanzas")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class CostoCajuelaController : Controller
{
    private readonly AppDbContext _db;
    private readonly CostoProduccionService _costos;

    public CostoCajuelaController(AppDbContext db, CostoProduccionService costos)
    {
        _db = db;
        _costos = costos;
    }

    // HU-17: costo de producción por cajuela, por período y opcionalmente por finca o lote.
    [HttpGet]
    public async Task<IActionResult> Index(CostoCajuelaViewModel filtro, CancellationToken ct)
    {
        var filas = await _costos.GenerarAsync(filtro.PeriodoProductivoId, filtro.TerrenoId, ct);

        filtro.TotalGastos = filas.Sum(f => f.Gastos);
        filtro.TotalPagoRecoleccion = filas.Sum(f => f.PagoRecoleccion);
        filtro.TotalManoObra = filas.Sum(f => f.ManoObraLabores);
        filtro.TotalCajuelas = filas.Sum(f => f.Cajuelas);
        filtro.RecoleccionesSinPrecio = filas.Sum(f => f.RecoleccionesSinPrecio);

        var ids = filas.Select(f => f.PeriodoId).ToList();
        var ventas = await _db.Ventas.AsNoTracking()
            .Where(v => v.PeriodoProductivoId != null && ids.Contains(v.PeriodoProductivoId.Value) && v.Unidad == UnidadVentaCafe.Cajuela)
            .GroupBy(v => 1)
            .Select(g => new { Total = g.Sum(x => x.Total), Cantidad = g.Sum(x => x.Cantidad) })
            .FirstOrDefaultAsync(ct);
        filtro.PrecioVentaCajuela = ventas is { Cantidad: > 0 } ? Math.Round(ventas.Total / ventas.Cantidad, 2) : null;

        if (filtro.TerrenoId.HasValue)
        {
            filtro.TerrenoNombre = await _db.Terrenos.AsNoTracking()
                .Where(t => t.Id == filtro.TerrenoId)
                .Select(t => t.Codigo + " — " + t.Nombre)
                .FirstOrDefaultAsync(ct);
            filtro.GastosGeneralesExcluidos = await _db.Gastos.AsNoTracking()
                .Where(g => g.TerrenoId == null && g.PeriodoProductivoId != null && ids.Contains(g.PeriodoProductivoId.Value))
                .SumAsync(g => (decimal?)g.Monto, ct) ?? 0;
        }

        // Los gastos sin período no se pueden repartir entre cajuelas; se avisa para que no sorprendan.
        if (!filtro.PeriodoProductivoId.HasValue)
        {
            filtro.GastosSinPeriodo = await _db.Gastos.AsNoTracking()
                .Where(g => g.PeriodoProductivoId == null
                         && (filtro.TerrenoId == null || g.TerrenoId == filtro.TerrenoId))
                .SumAsync(g => (decimal?)g.Monto, ct) ?? 0;

            // Misma regla que el Reporte financiero: lo que no cae en ningún período se muestra aparte.
            (filtro.ManoObraSinPeriodo, filtro.HorasSinPeriodo) = await _costos.ManoObraSinPeriodoAsync(filtro.TerrenoId, ct);
        }

        var (pagina, paginacion) = filas.Paginar(filtro.Pagina);
        filtro.Filas = pagina;
        filtro.Paginacion = paginacion;

        // Se muestran todos los períodos (abiertos primero) con sus fechas, para distinguirlos.
        filtro.Periodos = (await _db.PeriodosProductivos.AsNoTracking()
                .OrderBy(p => p.Cerrado).ThenByDescending(p => p.FechaInicio)
                .Select(p => new { p.Id, p.Nombre, p.Cerrado })
                .ToListAsync(ct))
            .Select(p => new SelectListItem(p.Nombre + (p.Cerrado ? " (cerrado)" : " (abierto)"), p.Id.ToString()))
            .ToList();

        // Fincas con sus lotes debajo.
        var terrenos = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado)
            .Select(t => new { t.Id, t.Codigo, t.Nombre, t.Tipo, t.FincaPadreId })
            .ToListAsync(ct);
        filtro.Terrenos = terrenos
            .Where(t => t.Tipo == TipoTerreno.Finca)
            .OrderBy(t => t.Codigo)
            .SelectMany(f => new[] { new SelectListItem($"{f.Codigo} — {f.Nombre} (finca completa)", f.Id.ToString()) }
                .Concat(terrenos.Where(l => l.FincaPadreId == f.Id).OrderBy(l => l.Codigo)
                    .Select(l => new SelectListItem($"    {l.Codigo} — {l.Nombre}", l.Id.ToString()))))
            .ToList();

        return View(filtro);
    }
}
