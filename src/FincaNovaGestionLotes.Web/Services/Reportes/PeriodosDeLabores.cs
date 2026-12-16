using FincaNovaGestionLotes.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

/// <summary>
/// Regla única para saber a qué período productivo pertenece una hora de labor.
/// Las labores no guardan período: un avance cae en el período cuyas fechas incluyen
/// el día trabajado y que tiene asignado ese terreno (una finca incluye sus lotes;
/// un período sin terrenos asignados abarca todos). Si dos períodos coinciden, cuenta
/// solo en el más reciente, para que la misma hora no se sume dos veces.
/// La usan Costo de producción (HU-17) y Reporte financiero (HU-62), así los dos dan
/// el mismo monto de mano de obra con el mismo filtro.
/// </summary>
public sealed class PeriodosDeLabores
{
    private readonly List<PeriodoFechas> _periodos;

    private PeriodosDeLabores(List<PeriodoFechas> periodos) => _periodos = periodos;

    /// <summary>Período de un avance de labor, o null si no cae en ninguno.</summary>
    public (int Id, string Nombre)? PeriodoDe(DateTime fecha, int terrenoId)
    {
        var p = _periodos.FirstOrDefault(p => p.Contiene(fecha, terrenoId));
        return p is null ? null : (p.Id, p.Nombre);
    }

    public static async Task<PeriodosDeLabores> CargarAsync(AppDbContext db, CancellationToken ct = default)
    {
        var hoy = DateTime.Today;
        var lotesPorFinca = (await db.Terrenos.AsNoTracking()
                .Where(t => t.FincaPadreId != null)
                .Select(t => new { t.Id, Padre = t.FincaPadreId!.Value })
                .ToListAsync(ct))
            .ToLookup(t => t.Padre, t => t.Id);
        var asignados = (await db.PeriodosTerrenos.AsNoTracking()
                .Select(pt => new { pt.PeriodoProductivoId, pt.TerrenoId })
                .ToListAsync(ct))
            .ToLookup(x => x.PeriodoProductivoId, x => x.TerrenoId);

        var periodos = (await db.PeriodosProductivos.AsNoTracking()
                .OrderByDescending(p => p.FechaInicio)
                .Select(p => new { p.Id, p.Nombre, p.FechaInicio, p.FechaFin, p.Cerrado })
                .ToListAsync(ct))
            .Select(p => new PeriodoFechas(
                p.Id, p.Nombre, p.FechaInicio.Date,
                // Un período abierto sigue sumando hasta hoy; uno cerrado llega hasta su fecha final.
                p.Cerrado ? (p.FechaFin ?? hoy).Date : (p.FechaFin is { } f && f.Date > hoy ? f.Date : hoy),
                asignados[p.Id].SelectMany(t => lotesPorFinca[t].Append(t)).ToHashSet()))
            .ToList();

        return new PeriodosDeLabores(periodos);
    }

    private sealed record PeriodoFechas(int Id, string Nombre, DateTime Inicio, DateTime Fin, HashSet<int> Terrenos)
    {
        public bool Contiene(DateTime fecha, int terrenoId) =>
            fecha.Date >= Inicio && fecha.Date <= Fin && (Terrenos.Count == 0 || Terrenos.Contains(terrenoId));
    }
}
