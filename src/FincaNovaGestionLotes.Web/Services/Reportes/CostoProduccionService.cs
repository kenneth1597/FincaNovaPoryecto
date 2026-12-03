using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

/// <summary>Costo de producción de un período (y opcionalmente de una finca o lote).</summary>
public class CostoProduccionFila
{
    public int PeriodoId { get; set; }
    public string Periodo { get; set; } = string.Empty;
    public DateTime FechaInicio { get; set; }
    public DateTime? FechaFin { get; set; }
    public bool Cerrado { get; set; }

    /// <summary>Fincas y lotes asignados al período (códigos).</summary>
    public string Terrenos { get; set; } = string.Empty;

    public decimal Gastos { get; set; }
    public decimal PagoRecoleccion { get; set; }
    public decimal ManoObraLabores { get; set; }
    public decimal Cajuelas { get; set; }
    public int RecoleccionesSinPrecio { get; set; }

    /// <summary>Precio promedio al que se vendió la cajuela en el período (ventas en cajuelas).</summary>
    public decimal? PrecioVentaCajuela { get; set; }

    public decimal CostoTotal => Gastos + PagoRecoleccion + ManoObraLabores;
    public bool ProduccionIniciada => Cajuelas > 0;
    public decimal? CostoPorCajuela => Cajuelas > 0 ? Math.Round(CostoTotal / Cajuelas, 2) : null;
    public decimal? MargenPorCajuela => CostoPorCajuela is { } c && PrecioVentaCajuela is { } p ? p - c : null;
}

/// <summary>
/// HU-17: cuánto cuesta producir cada cajuela.
/// Costo = gastos del período + pago por recolección (cajuelas × precio de cada día)
///       + mano de obra de las labores (horas trabajadas × tarifa por jornada).
/// Con finca o lote: solo lo registrado en ese terreno (una finca incluye sus lotes);
/// los gastos generales, sin terreno, quedan fuera porque no se pueden repartir.
/// </summary>
public class CostoProduccionService
{
    private readonly AppDbContext _db;
    public CostoProduccionService(AppDbContext db) => _db = db;

    /// <summary>Ids del terreno elegido; si es una finca, también sus lotes. Null = todos.</summary>
    public async Task<List<int>?> TerrenosDelFiltroAsync(int? terrenoId, CancellationToken ct = default)
    {
        if (terrenoId is null) return null;
        var ids = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado && (t.Id == terrenoId || t.FincaPadreId == terrenoId))
            .Select(t => t.Id)
            .ToListAsync(ct);
        return ids.Count > 0 ? ids : new List<int> { terrenoId.Value };
    }

    public async Task<List<CostoProduccionFila>> GenerarAsync(int? periodoId, int? terrenoId, CancellationToken ct = default)
    {
        var terrenos = await TerrenosDelFiltroAsync(terrenoId, ct);

        var periodos = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => periodoId == null || p.Id == periodoId)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new { p.Id, p.Nombre, p.FechaInicio, p.FechaFin, p.Cerrado })
            .ToListAsync(ct);
        if (periodos.Count == 0) return new();

        var ids = periodos.Select(p => p.Id).ToList();

        var asignados = (await _db.PeriodosTerrenos.AsNoTracking()
                .Where(pt => ids.Contains(pt.PeriodoProductivoId))
                .Select(pt => new { pt.PeriodoProductivoId, pt.Terreno.Codigo })
                .ToListAsync(ct))
            .GroupBy(x => x.PeriodoProductivoId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Codigo).OrderBy(c => c)));

        var gastos = await _db.Gastos.AsNoTracking()
            .Where(g => g.PeriodoProductivoId != null && ids.Contains(g.PeriodoProductivoId.Value)
                     && (terrenos == null || (g.TerrenoId != null && terrenos.Contains(g.TerrenoId.Value))))
            .GroupBy(g => g.PeriodoProductivoId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Monto) })
            .ToDictionaryAsync(x => x.Key, x => x.Total, ct);

        var recolecciones = await _db.Recolecciones.AsNoTracking()
            .Where(r => ids.Contains(r.PeriodoProductivoId) && (terrenos == null || terrenos.Contains(r.TerrenoId)))
            .GroupBy(r => r.PeriodoProductivoId)
            .Select(g => new
            {
                g.Key,
                Cajuelas = g.Sum(x => x.Cajuelas),
                Pago = g.Sum(x => x.MontoPago),
                SinPrecio = g.Count(x => x.TarifaCajuela <= 0)
            })
            .ToDictionaryAsync(x => x.Key, ct);

        // Las ventas no tienen lote: el precio de venta es el del período completo.
        var ventas = await _db.Ventas.AsNoTracking()
            .Where(v => v.PeriodoProductivoId != null && ids.Contains(v.PeriodoProductivoId.Value) && v.Unidad == UnidadVentaCafe.Cajuela)
            .GroupBy(v => v.PeriodoProductivoId!.Value)
            .Select(g => new { g.Key, Total = g.Sum(x => x.Total), Cantidad = g.Sum(x => x.Cantidad) })
            .ToDictionaryAsync(x => x.Key, ct);

        // Las labores no guardan período: se toman las horas trabajadas dentro de las fechas del período.
        // Un período abierto sigue sumando hasta hoy aunque su fecha final ya haya pasado;
        // uno cerrado llega hasta su fecha final.
        var hoy = DateTime.Today;
        DateTime FinDe(DateTime? fechaFin, bool cerrado) => cerrado
            ? (fechaFin ?? hoy).Date
            : (fechaFin is { } f && f.Date > hoy ? f.Date : hoy);
        var desde = periodos.Min(p => p.FechaInicio.Date);
        var hasta = periodos.Max(p => FinDe(p.FechaFin, p.Cerrado));
        var avances = await _db.LaboresAvances.AsNoTracking()
            .Where(a => a.Fecha >= desde && a.Fecha <= hasta
                     && (terrenos == null || terrenos.Contains(a.Labor.TerrenoId)))
            .Select(a => new { a.Fecha, a.Costo, a.Labor.TerrenoId })
            .ToListAsync(ct);

        // La mano de obra solo cuenta en los terrenos asignados al período (una finca incluye sus lotes).
        var lotesPorFinca = (await _db.Terrenos.AsNoTracking()
                .Where(t => t.FincaPadreId != null)
                .Select(t => new { t.Id, Padre = t.FincaPadreId!.Value })
                .ToListAsync(ct))
            .ToLookup(t => t.Padre, t => t.Id);
        var terrenosPorPeriodo = (await _db.PeriodosTerrenos.AsNoTracking()
                .Where(pt => ids.Contains(pt.PeriodoProductivoId))
                .Select(pt => new { pt.PeriodoProductivoId, pt.TerrenoId })
                .ToListAsync(ct))
            .GroupBy(x => x.PeriodoProductivoId)
            .ToDictionary(g => g.Key,
                g => g.SelectMany(x => lotesPorFinca[x.TerrenoId].Append(x.TerrenoId)).ToHashSet());

        return periodos.Select(p =>
        {
            var fin = FinDe(p.FechaFin, p.Cerrado);
            var delPeriodo = terrenosPorPeriodo.GetValueOrDefault(p.Id);
            var manoObra = avances
                .Where(a => a.Fecha.Date >= p.FechaInicio.Date && a.Fecha.Date <= fin
                         && (delPeriodo == null || delPeriodo.Contains(a.TerrenoId)))
                .Sum(a => a.Costo);
            var r = recolecciones.GetValueOrDefault(p.Id);
            var v = ventas.GetValueOrDefault(p.Id);
            return new CostoProduccionFila
            {
                PeriodoId = p.Id,
                Periodo = p.Nombre,
                FechaInicio = p.FechaInicio,
                FechaFin = p.FechaFin,
                Cerrado = p.Cerrado,
                Terrenos = asignados.GetValueOrDefault(p.Id) ?? "",
                Gastos = gastos.GetValueOrDefault(p.Id),
                PagoRecoleccion = r?.Pago ?? 0,
                ManoObraLabores = manoObra,
                Cajuelas = r?.Cajuelas ?? 0,
                RecoleccionesSinPrecio = r?.SinPrecio ?? 0,
                PrecioVentaCajuela = v is { Cantidad: > 0 } ? Math.Round(v.Total / v.Cantidad, 2) : null
            };
        }).ToList();
    }
}
