using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Ventas;

/// <summary>Cuánto café queda para vender en un período, en la unidad de la venta.</summary>
public record DisponibilidadCafe(
    string? PeriodoNombre,
    decimal Producido,
    decimal Vendido,
    decimal Disponible,
    string Unidad,
    string? Error)
{
    public string Resumen =>
        $"En «{PeriodoNombre}» hay {Producido:#,##0.##} {Unidad} " +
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

    /// <summary>La cosecha abierta que ya empezó, para proponerla en una venta nueva. Null si no hay ninguna.</summary>
    public async Task<int?> PeriodoAbiertoAsync() =>
        await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => !p.Cerrado && p.FechaInicio <= DateTime.Today)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync();

    /// <param name="ventaIdExcluir">Al editar, la venta que se está cambiando (no cuenta como ya vendida).</param>
    public async Task<DisponibilidadCafe> CalcularAsync(TipoCafeVenta tipo, UnidadVentaCafe unidad,
        int periodoId, int ventaIdExcluir = 0)
    {
        var pid = periodoId;
        var nombre = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => p.Id == pid).Select(p => p.Nombre).FirstOrDefaultAsync();

        if (tipo != TipoCafeVenta.Fruta && unidad != UnidadVentaCafe.Kilogramo)
            return new DisponibilidadCafe(nombre, 0, 0, 0, "kg",
                "El café seco o procesado se vende en kilos: elige «Kilogramo» como unidad.");

        // Lo que se tiene, en la unidad base del tipo de café (fruta: cajuelas; seco y procesado: kg).
        decimal producidoBase;
        decimal kgPorCajuela = KgPorCajuelaPorDefecto;
        switch (tipo)
        {
            case TipoCafeVenta.Fruta:
                var rec = await _db.Recolecciones.AsNoTracking()
                    .Where(r => r.PeriodoProductivoId == pid)
                    .GroupBy(_ => 1)
                    .Select(g => new { Cajuelas = g.Sum(r => r.Cajuelas), Kg = g.Sum(r => r.PesoEstimadoKg) })
                    .FirstOrDefaultAsync();
                producidoBase = rec?.Cajuelas ?? 0;
                if (rec is { Cajuelas: > 0, Kg: > 0 }) kgPorCajuela = rec.Kg / rec.Cajuelas;
                break;
            case TipoCafeVenta.Seco:
                producidoBase = await _db.PesosSecado.AsNoTracking()
                    .Where(p => p.PeriodoProductivoId == pid)
                    .SumAsync(p => (decimal?)p.PesoKg) ?? 0;
                break;
            default:
                producidoBase = await _db.PesosProcesado.AsNoTracking()
                    .Where(p => p.PeriodoProductivoId == pid)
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
            var periodoVenta = v.PeriodoProductivoId
                ?? inicios.FirstOrDefault(x => x.FechaInicio <= v.Fecha.Date)?.Id;
            if (periodoVenta != pid) continue;
            vendidoBase += ABase(tipo, v.Cantidad, v.Unidad, kgPorCajuela);
        }

        var producido = DeBase(tipo, producidoBase, unidad, kgPorCajuela);
        var vendido = DeBase(tipo, vendidoBase, unidad, kgPorCajuela);
        return new DisponibilidadCafe(nombre,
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
