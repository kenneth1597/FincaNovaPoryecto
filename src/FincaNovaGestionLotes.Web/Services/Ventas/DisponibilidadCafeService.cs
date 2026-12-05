using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Ventas;

/// <summary>Cuánto café queda para vender en un período, en la unidad de la venta.</summary>
public record DisponibilidadCafe(
    int? PeriodoId,
    string? PeriodoNombre,
    decimal Producido,
    decimal Vendido,
    decimal Disponible,
    string Unidad,
    string? Error)
{
    public string Resumen =>
        $"{(PeriodoNombre is null ? "En total" : $"En «{PeriodoNombre}»")} hay {Producido:#,##0.##} {Unidad} " +
        $"y ya se vendieron {Vendido:#,##0.##}: quedan {Math.Max(Disponible, 0):#,##0.##} {Unidad} para vender.";
}

/// <summary>
/// Punto 8: no se puede vender más café del que se tiene.
/// Fruta: lo recolectado (cajuelas). Seco: lo pesado después del secado (kg).
/// Procesado: lo pesado después de la trilla (kg). A eso se le resta lo ya vendido
/// del mismo tipo en el mismo período.
/// </summary>
public class DisponibilidadCafeService
{
    public const decimal CajuelasPorFanega = 20m;
    private const decimal KgPorCajuelaPorDefecto = 12.5m;

    private readonly AppDbContext _db;

    public DisponibilidadCafeService(AppDbContext db) => _db = db;

    /// <summary>El período elegido o, si no se eligió, el último que empezó antes de la fecha.</summary>
    public async Task<(int? Id, string? Nombre)> PeriodoDeVentaAsync(int? periodoId, DateTime fecha)
    {
        var q = _db.PeriodosProductivos.AsNoTracking();
        var p = periodoId is { } id
            ? await q.Where(x => x.Id == id).Select(x => new { x.Id, x.Nombre }).FirstOrDefaultAsync()
            : await q.Where(x => x.FechaInicio <= fecha.Date)
                     .OrderByDescending(x => x.FechaInicio)
                     .Select(x => new { x.Id, x.Nombre })
                     .FirstOrDefaultAsync();
        return p is null ? (null, null) : (p.Id, p.Nombre);
    }

    /// <param name="ventaIdExcluir">Al editar, la venta que se está cambiando (no cuenta como ya vendida).</param>
    public async Task<DisponibilidadCafe> CalcularAsync(TipoCafeVenta tipo, UnidadVentaCafe unidad,
        int? periodoId, DateTime fecha, int ventaIdExcluir = 0)
    {
        var (pid, nombre) = await PeriodoDeVentaAsync(periodoId, fecha);

        if (tipo != TipoCafeVenta.Fruta && unidad != UnidadVentaCafe.Kilogramo)
            return new DisponibilidadCafe(pid, nombre, 0, 0, 0, "kg",
                "El café seco o procesado se vende en kilos: elija «Kilogramo» como unidad.");

        // Lo que se tiene, en la unidad base del tipo de café (fruta: cajuelas; seco y procesado: kg).
        decimal producidoBase;
        decimal kgPorCajuela = KgPorCajuelaPorDefecto;
        switch (tipo)
        {
            case TipoCafeVenta.Fruta:
                var rec = await _db.Recolecciones.AsNoTracking()
                    .Where(r => pid == null || r.PeriodoProductivoId == pid)
                    .GroupBy(_ => 1)
                    .Select(g => new { Cajuelas = g.Sum(r => r.Cajuelas), Kg = g.Sum(r => r.PesoEstimadoKg) })
                    .FirstOrDefaultAsync();
                producidoBase = rec?.Cajuelas ?? 0;
                if (rec is { Cajuelas: > 0, Kg: > 0 }) kgPorCajuela = rec.Kg / rec.Cajuelas;
                break;
            case TipoCafeVenta.Seco:
                producidoBase = await _db.PesosSecado.AsNoTracking()
                    .Where(p => pid == null || p.PeriodoProductivoId == pid)
                    .SumAsync(p => (decimal?)p.PesoKg) ?? 0;
                break;
            default:
                producidoBase = await _db.PesosProcesado.AsNoTracking()
                    .Where(p => pid == null || p.PeriodoProductivoId == pid)
                    .SumAsync(p => (decimal?)p.PesoKg) ?? 0;
                break;
        }

        // Lo ya vendido del mismo tipo en el período (las ventas sin período cuentan
        // en el período al que pertenece su fecha).
        var ventas = await _db.Ventas.AsNoTracking()
            .Where(v => v.TipoCafe == tipo && v.Id != ventaIdExcluir)
            .Select(v => new { v.Cantidad, v.Unidad, v.PeriodoProductivoId, v.Fecha })
            .ToListAsync();
        var inicios = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(x => x.FechaInicio)
            .Select(x => new { x.Id, x.FechaInicio })
            .ToListAsync();
        decimal vendidoBase = 0;
        foreach (var v in ventas)
        {
            if (pid is not null)
            {
                var periodoVenta = v.PeriodoProductivoId
                    ?? inicios.FirstOrDefault(x => x.FechaInicio <= v.Fecha.Date)?.Id;
                if (periodoVenta != pid) continue;
            }
            vendidoBase += ABase(tipo, v.Cantidad, v.Unidad, kgPorCajuela);
        }

        var producido = DeBase(tipo, producidoBase, unidad, kgPorCajuela);
        var vendido = DeBase(tipo, vendidoBase, unidad, kgPorCajuela);
        return new DisponibilidadCafe(pid, nombre,
            Math.Round(producido, 2), Math.Round(vendido, 2),
            // Hacia abajo: nunca se ofrece más de lo que hay.
            Math.Floor((producido - vendido) * 100) / 100,
            NombreUnidad(unidad), null);
    }

    private static decimal ABase(TipoCafeVenta tipo, decimal cantidad, UnidadVentaCafe unidad, decimal kgPorCajuela)
    {
        if (tipo != TipoCafeVenta.Fruta) return cantidad; // kg
        return unidad switch
        {
            UnidadVentaCafe.Fanega => cantidad * CajuelasPorFanega,
            UnidadVentaCafe.Kilogramo => cantidad / kgPorCajuela,
            _ => cantidad
        };
    }

    private static decimal DeBase(TipoCafeVenta tipo, decimal baseCant, UnidadVentaCafe unidad, decimal kgPorCajuela)
    {
        if (tipo != TipoCafeVenta.Fruta) return baseCant;
        return unidad switch
        {
            UnidadVentaCafe.Fanega => baseCant / CajuelasPorFanega,
            UnidadVentaCafe.Kilogramo => baseCant * kgPorCajuela,
            _ => baseCant
        };
    }

    public static string NombreUnidad(UnidadVentaCafe unidad) => unidad switch
    {
        UnidadVentaCafe.Fanega => "fanegas",
        UnidadVentaCafe.Kilogramo => "kg",
        _ => "cajuelas"
    };
}
