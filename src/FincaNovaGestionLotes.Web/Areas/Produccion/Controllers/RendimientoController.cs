using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.Services.Ventas;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class RendimientoController : Controller
{
    private readonly AppDbContext _db;
    private readonly ReporteProduccionService _reporte;
    private readonly DisponibilidadCafeService _ventas;

    public RendimientoController(AppDbContext db, ReporteProduccionService reporte, DisponibilidadCafeService ventas)
    {
        _db = db;
        _reporte = reporte;
        _ventas = ventas;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? periodoProductivoId, CancellationToken ct)
    {
        var periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new { p.Id, p.Nombre, p.FechaInicio })
            .ToListAsync(ct);

        // Al entrar se muestra la cosecha más reciente que ya empezó; «Todos los períodos» llega vacío en el enlace.
        var periodoId = Request.Query.ContainsKey("PeriodoProductivoId")
            ? periodoProductivoId
            : (periodos.FirstOrDefault(p => p.FechaInicio <= DateTime.Today) ?? periodos.FirstOrDefault())?.Id;

        // Las mismas filas (lote y período) del reporte de producción, para que siempre coincidan.
        var filas = await _reporte.GenerarAsync(new ReporteProduccionFiltro(null, periodoId, null, null), ct);
        var porLote = filas.ToLookup(f => f.TerrenoId);

        // Los lotes del período (o todos); una finca solo aparece si se le registró producción directamente.
        var lotes = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado && (periodoId == null || filas.Select(f => f.TerrenoId).Contains(t.Id) ||
                _db.PeriodosTerrenos.Any(pt => pt.TerrenoId == t.Id && pt.PeriodoProductivoId == periodoId)))
            .OrderBy(t => t.Codigo)
            .Select(t => new { t.Id, t.Codigo, t.Nombre, t.Tipo })
            .ToListAsync(ct);

        var model = new RendimientoLoteFiltroViewModel
        {
            PeriodoProductivoId = periodoId,
            Periodos = periodos.Select(p => new OpcionSelectViewModel { Id = p.Id, Texto = p.Nombre }),
            Resumen = EtapasCafe.Sumar(filas.Select(f => f.Etapas)),
            Items = lotes
                .Where(l => l.Tipo == TipoTerreno.Lote || porLote.Contains(l.Id))
                .Select(l =>
                {
                    var etapas = porLote[l.Id].Select(f => f.Etapas).ToList();
                    return new RendimientoLoteItemViewModel
                    {
                        Codigo = l.Codigo,
                        Nombre = l.Nombre,
                        Resumen = EtapasCafe.Sumar(etapas),
                        Incompleto = etapas.Any(e => e.Incompleto),
                        Avisos = etapas.Select(e => e.Aviso).OfType<string>().ToList()
                    };
                })
                .ToList()
        };

        foreach (var id in periodoId is { } uno ? new List<int> { uno } : periodos.Select(p => p.Id).ToList())
        {
            model.CajuelasVendidasEnFruta += (await _ventas.CalcularAsync(TipoCafeVenta.Fruta, UnidadVentaCafe.Cajuela, id, DateTime.Today)).Vendido;
            model.KgVendidosSecos += (await _ventas.CalcularAsync(TipoCafeVenta.Seco, UnidadVentaCafe.Kilogramo, id, DateTime.Today)).Vendido;
        }

        return View(model);
    }
}
