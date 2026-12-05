using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

public record ReporteProduccionFiltro(
    int? TerrenoId, int? PeriodoProductivoId, DateTime? Desde, DateTime? Hasta);

public class ReporteProduccionFilaDto
{
    public int TerrenoId { get; set; }
    public string Terreno { get; set; } = "";
    public decimal Hectareas { get; set; }
    public int PeriodoProductivoId { get; set; }
    public DateTime PeriodoInicio { get; set; }
    public DateTime? PeriodoFin { get; set; }
    public bool PeriodoCerrado { get; set; }

    public int Recolecciones { get; set; }
    public decimal Cajuelas { get; set; }
    public decimal RecolectadoKg { get; set; }
    public decimal SecadoKg { get; set; }
    public decimal ProcesadoKg { get; set; }

    public decimal? MermaSecadoPct =>
        RecolectadoKg > 0 && SecadoKg > 0
            ? Math.Round((RecolectadoKg - SecadoKg) / RecolectadoKg * 100, 2) : null;

    public decimal? MermaTotalPct =>
        RecolectadoKg > 0 && ProcesadoKg > 0
            ? Math.Round((RecolectadoKg - ProcesadoKg) / RecolectadoKg * 100, 2) : null;

    public decimal? RecolectadoKgPorHa =>
        Hectareas > 0 ? Math.Round(RecolectadoKg / Hectareas, 2) : null;

    public decimal? SecadoKgPorHa =>
        Hectareas > 0 && SecadoKg > 0 ? Math.Round(SecadoKg / Hectareas, 2) : null;

    /// <summary>Peso perdido en la trilla (cascarilla e impurezas) sobre el café seco.</summary>
    public decimal? PerdidaTrillaPct =>
        SecadoKg > 0 && ProcesadoKg > 0 ? Math.Round((SecadoKg - ProcesadoKg) / SecadoKg * 100, 2) : null;

    /// <summary>Fanegas de fruta: cajuelas ÷ 20.</summary>
    public decimal Fanegas => ReferenciaIcafe.Fanegas(Cajuelas);

    /// <summary>Rendimiento ICAFE: kilos de café oro por fanega de fruta.</summary>
    public decimal? KgOroPorFanega => ReferenciaIcafe.KgOroPorFanega(Cajuelas, ProcesadoKg);

    /// <summary>Kilos por fanega de más (+) o de menos (−) que el promedio nacional.</summary>
    public decimal? DiferenciaNacional => KgOroPorFanega - ReferenciaIcafe.KgOroPorFanegaNacional;
}

public class ReporteProduccionService
{
    private readonly AppDbContext _db;
    public ReporteProduccionService(AppDbContext db) => _db = db;

    public async Task<List<ReporteProduccionFilaDto>> GenerarAsync(
        ReporteProduccionFiltro f, CancellationToken ct = default)
    {
        var hastaExcl = f.Hasta?.Date.AddDays(1); // incluye todo el día "hasta"

        var recol = await _db.Recolecciones.AsNoTracking()
            .Where(r => (f.TerrenoId == null || r.TerrenoId == f.TerrenoId)
                     && (f.PeriodoProductivoId == null || r.PeriodoProductivoId == f.PeriodoProductivoId)
                     && (f.Desde == null || r.Fecha >= f.Desde)
                     && (hastaExcl == null || r.Fecha < hastaExcl))
            .GroupBy(r => new { r.TerrenoId, r.PeriodoProductivoId })
            .Select(g => new
            {
                g.Key.TerrenoId,
                g.Key.PeriodoProductivoId,
                Cantidad = g.Count(),
                Cajuelas = g.Sum(x => x.Cajuelas),
                Kg = g.Sum(x => x.PesoEstimadoKg)
            }).ToListAsync(ct);

        var secado = await _db.PesosSecado.AsNoTracking()
            .Where(s => (f.TerrenoId == null || s.TerrenoId == f.TerrenoId)
                     && (f.PeriodoProductivoId == null || s.PeriodoProductivoId == f.PeriodoProductivoId)
                     && (f.Desde == null || s.Fecha >= f.Desde)
                     && (hastaExcl == null || s.Fecha < hastaExcl))
            .GroupBy(s => new { s.TerrenoId, s.PeriodoProductivoId })
            .Select(g => new { g.Key.TerrenoId, g.Key.PeriodoProductivoId, Kg = g.Sum(x => x.PesoKg) })
            .ToListAsync(ct);

        var procesado = await _db.PesosProcesado.AsNoTracking()
            .Where(p => (f.TerrenoId == null || p.TerrenoId == f.TerrenoId)
                     && (f.PeriodoProductivoId == null || p.PeriodoProductivoId == f.PeriodoProductivoId)
                     && (f.Desde == null || p.Fecha >= f.Desde)
                     && (hastaExcl == null || p.Fecha < hastaExcl))
            .GroupBy(p => new { p.TerrenoId, p.PeriodoProductivoId })
            .Select(g => new { g.Key.TerrenoId, g.Key.PeriodoProductivoId, Kg = g.Sum(x => x.PesoKg) })
            .ToListAsync(ct);

        var llaves = recol.Select(x => (x.TerrenoId, x.PeriodoProductivoId))
            .Union(secado.Select(x => (x.TerrenoId, x.PeriodoProductivoId)))
            .Union(procesado.Select(x => (x.TerrenoId, x.PeriodoProductivoId)))
            .ToList();

        var terrenoIds = llaves.Select(k => k.TerrenoId).Distinct().ToList();
        var periodoIds = llaves.Select(k => k.PeriodoProductivoId).Distinct().ToList();

        var terrenos = await _db.Terrenos.AsNoTracking()
            .Where(t => terrenoIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, ct);
        var periodos = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => periodoIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        return llaves.Select(k =>
        {
            var r = recol.FirstOrDefault(x => x.TerrenoId == k.TerrenoId && x.PeriodoProductivoId == k.PeriodoProductivoId);
            var s = secado.FirstOrDefault(x => x.TerrenoId == k.TerrenoId && x.PeriodoProductivoId == k.PeriodoProductivoId);
            var p = procesado.FirstOrDefault(x => x.TerrenoId == k.TerrenoId && x.PeriodoProductivoId == k.PeriodoProductivoId);
            var t = terrenos[k.TerrenoId];
            var per = periodos[k.PeriodoProductivoId];

            return new ReporteProduccionFilaDto
            {
                TerrenoId = t.Id,
                Terreno = $"{t.Codigo} — {t.Nombre}",
                Hectareas = t.AreaHectareas,
                PeriodoProductivoId = per.Id,
                PeriodoInicio = per.FechaInicio,
                PeriodoFin = per.FechaFin,
                PeriodoCerrado = per.Cerrado,
                Recolecciones = r?.Cantidad ?? 0,
                Cajuelas = r?.Cajuelas ?? 0,
                RecolectadoKg = r?.Kg ?? 0,
                SecadoKg = s?.Kg ?? 0,
                ProcesadoKg = p?.Kg ?? 0
            };
        })
        .OrderByDescending(x => x.PeriodoInicio).ThenBy(x => x.Terreno)
        .ToList();
    }
}