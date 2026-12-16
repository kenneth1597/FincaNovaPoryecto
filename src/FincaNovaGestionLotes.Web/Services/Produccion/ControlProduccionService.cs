using System.Data;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FincaNovaGestionLotes.Web.Services.Produccion;

/// <summary>Período para los formularios, con lo necesario para validar la fecha.</summary>
public record PeriodoOpcion(int Id, string Nombre, DateTime Inicio, DateTime? Fin, bool Cerrado)
{
    public string Fechas => Fin is { } f ? $"va del {Inicio:dd/MM/yyyy} al {f:dd/MM/yyyy}" : $"empieza el {Inicio:dd/MM/yyyy}";
}

/// <summary>Finca o lote para los formularios, con los períodos en los que participa.</summary>
public record LoteOpcion(int Id, string Texto, IReadOnlyList<int> Periodos);

/// <summary>
/// Cuida que las etapas del café cuadren: fruta recolectada → café seco → café oro → ventas.
/// Ninguna puede quedar con más kilos que la anterior ni con menos café del que ya se vendió.
/// </summary>
public class ControlProduccionService
{
    private readonly AppDbContext _db;
    private readonly DisponibilidadCafeService _disponibilidad;
    private readonly ParametrosRecoleccion _recoleccion;

    public ControlProduccionService(AppDbContext db, DisponibilidadCafeService disponibilidad,
        IOptions<ParametrosRecoleccion> recoleccion)
    {
        _db = db;
        _disponibilidad = disponibilidad;
        _recoleccion = recoleccion.Value;
    }

    /// <summary>Períodos que admiten registros (abiertos y ya empezados), más el que ya tenía el registro.</summary>
    public Task<List<PeriodoOpcion>> PeriodosAsync(int? incluirId = null) =>
        _db.PeriodosProductivos.AsNoTracking()
            .Where(p => (!p.Cerrado && p.FechaInicio <= DateTime.Today) || p.Id == incluirId)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new PeriodoOpcion(p.Id, p.Nombre, p.FechaInicio, p.FechaFin, p.Cerrado))
            .ToListAsync();

    /// <summary>Fincas y lotes activos que participan en algún período, más el que ya tenía el registro.</summary>
    public async Task<List<LoteOpcion>> LotesAsync(int? incluirId = null)
    {
        var lotes = await _db.Terrenos.AsNoTracking()
            .Where(t => (!t.Eliminado && t.Estado != EstadoTerreno.Inactivo) || t.Id == incluirId)
            .OrderBy(t => t.Codigo)
            .Select(t => new { t.Id, t.Codigo, t.Nombre })
            .ToListAsync();
        var periodos = (await _db.PeriodosTerrenos.AsNoTracking()
                .Select(pt => new { pt.TerrenoId, pt.PeriodoProductivoId }).ToListAsync())
            .ToLookup(x => x.TerrenoId, x => x.PeriodoProductivoId);
        return lotes.Where(l => periodos.Contains(l.Id))
            .Select(l => new LoteOpcion(l.Id, $"{l.Codigo} — {l.Nombre}", periodos[l.Id].ToList()))
            .ToList();
    }

    /// <summary>Problema del lote para ese período, o null si se puede usar.</summary>
    public async Task<string?> ProblemaLoteAsync(int terrenoId, PeriodoOpcion periodo)
    {
        var lote = await _db.Terrenos.AsNoTracking()
            .Where(t => t.Id == terrenoId && !t.Eliminado)
            .Select(t => new { t.Codigo, t.Nombre, t.Estado })
            .FirstOrDefaultAsync();
        if (lote is null) return "La finca o el lote elegido no existe.";
        if (lote.Estado == EstadoTerreno.Inactivo)
            return $"{lote.Codigo} — {lote.Nombre} está inactivo; actívalo o elige otro.";
        if (!await _db.PeriodosTerrenos.AnyAsync(pt => pt.PeriodoProductivoId == periodo.Id && pt.TerrenoId == terrenoId))
            return $"{lote.Codigo} — {lote.Nombre} no participa en «{periodo.Nombre}». Agrégalo en Períodos productivos → Fincas y lotes, o elige otro.";
        return null;
    }

    /// <summary>
    /// Guarda el cambio solo si las cuentas siguen cuadrando; si no, lo deshace y devuelve el motivo.
    /// Solo rechaza lo que empeora: un descuadre anterior no impide corregir otros registros.
    /// </summary>
    public async Task<string?> GuardarAsync(IEnumerable<(int PeriodoId, int TerrenoId)> afectados, CancellationToken ct = default)
    {
        var claves = afectados.Distinct().ToList();
        await using var transaccion = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Cafe, ct);

        // Recolecciones que se están guardando: su día se vuelve a revisar ya dentro del turno,
        // así varios envíos al mismo tiempo no pueden pasar entre todos el máximo de cajuelas por persona.
        var dias = _db.ChangeTracker.Entries<Recoleccion>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => (e.Entity.ColaboradorId, Fecha: e.Entity.Fecha.Date))
            .Distinct()
            .ToList();

        var antes = await CuentasAsync(claves, ct);
        await _db.SaveChangesAsync(ct);

        foreach (var (colaboradorId, fecha) in dias)
        {
            var delDia = await _db.Recolecciones
                .Where(r => r.ColaboradorId == colaboradorId && r.Fecha == fecha)
                .SumAsync(r => (decimal?)r.Cajuelas, ct) ?? 0;
            if (delDia <= _recoleccion.MaximoCajuelasDia) continue;
            await transaccion.RollbackAsync(ct);
            return $"Con este registro el colaborador sumaría {delDia:0.##} cajuelas el {fecha:dd/MM/yyyy}; " +
                   $"una persona no puede pasar de {_recoleccion.MaximoCajuelasDia:0.##} cajuelas en un día. Revisa la cantidad.";
        }

        var despues = await CuentasAsync(claves, ct);

        for (var i = 0; i < despues.Count; i++)
        {
            if (despues[i].Falta <= 0 || despues[i].Falta <= antes[i].Falta) continue;
            await transaccion.RollbackAsync(ct);
            return despues[i].Mensaje;
        }

        await transaccion.CommitAsync(ct);
        return null;
    }

    private async Task<List<(decimal Falta, string Mensaje)>> CuentasAsync(List<(int PeriodoId, int TerrenoId)> claves, CancellationToken ct)
    {
        var cuentas = new List<(decimal, string)>();

        // 1) Por finca o lote: el café seco sale de la fruta y el oro sale del seco.
        //    Una finca suma también lo de sus lotes.
        foreach (var (periodoId, terrenoId) in claves)
        {
            var padre = await _db.Terrenos.AsNoTracking().Where(t => t.Id == terrenoId)
                .Select(t => t.FincaPadreId).FirstOrDefaultAsync(ct);
            foreach (var id in padre is { } p ? new[] { terrenoId, p } : new[] { terrenoId })
            {
                var t = await _db.Terrenos.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { Texto = x.Codigo + " — " + x.Nombre }).FirstOrDefaultAsync(ct);
                var fruta = await _db.Recolecciones.AsNoTracking()
                    .Where(r => r.PeriodoProductivoId == periodoId && (r.TerrenoId == id || r.Terreno.FincaPadreId == id))
                    .SumAsync(r => (decimal?)r.PesoEstimadoKg, ct) ?? 0;
                var seco = await _db.PesosSecado.AsNoTracking()
                    .Where(r => r.PeriodoProductivoId == periodoId && (r.TerrenoId == id || r.Terreno.FincaPadreId == id))
                    .SumAsync(r => (decimal?)r.PesoKg, ct) ?? 0;
                var oro = await _db.PesosProcesado.AsNoTracking()
                    .Where(r => r.PeriodoProductivoId == periodoId && (r.TerrenoId == id || r.Terreno.FincaPadreId == id))
                    .SumAsync(r => (decimal?)r.PesoKg, ct) ?? 0;

                cuentas.Add((seco - fruta,
                    $"No cuadra: {t?.Texto} quedaría con {seco:N2} kg de café seco y solo {fruta:N2} kg de fruta recolectada en ese período."));
                // Sin peso de secado, el oro se compara con la fruta.
                cuentas.Add(seco > 0
                    ? (oro - seco, $"No cuadra: {t?.Texto} quedaría con {oro:N2} kg de café procesado y solo {seco:N2} kg de café seco en ese período.")
                    : (oro - fruta, $"No cuadra: {t?.Texto} quedaría con {oro:N2} kg de café procesado y solo {fruta:N2} kg de fruta recolectada en ese período."));
            }
        }

        // 2) Por período: no puede quedar menos café del que ya se vendió.
        foreach (var periodoId in claves.Select(c => c.PeriodoId).Distinct())
            foreach (var (tipo, unidad, nombre) in new[]
                     {
                         (TipoCafeVenta.Fruta, UnidadVentaCafe.Cajuela, "en fruta"),
                         (TipoCafeVenta.Seco, UnidadVentaCafe.Kilogramo, "seco"),
                         (TipoCafeVenta.Procesado, UnidadVentaCafe.Kilogramo, "procesado")
                     })
            {
                var d = await _disponibilidad.CalcularAsync(tipo, unidad, periodoId, DateTime.Today);
                cuentas.Add((d.Vendido - d.Producido,
                    $"No se puede: en «{d.PeriodoNombre}» ya se vendieron {d.Vendido:#,##0.##} {d.Unidad} de café {nombre} y solo quedarían {d.Producido:#,##0.##} registrados. Corrige primero la venta."));
            }

        return cuentas;
    }
}
