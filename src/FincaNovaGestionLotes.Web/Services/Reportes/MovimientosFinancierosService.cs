using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Reportes;

/// <summary>De dónde sale cada movimiento de dinero.</summary>
public enum OrigenMovimiento
{
    /// <summary>Venta de café registrada en Finanzas (ingreso).</summary>
    Venta = 1,
    /// <summary>Gasto registrado a mano en Finanzas.</summary>
    Gasto = 2,
    /// <summary>Pago por cajuelas, leído de las recolecciones (no se registra otra vez).</summary>
    Recoleccion = 3,
    /// <summary>Pago de mano de obra, leído de las horas trabajadas en labores (no se registra otra vez).</summary>
    Labor = 4
}

/// <summary>Un ingreso o egreso, con el detalle de qué fue, cuánto, de qué lote y de quién.</summary>
public class MovimientoFinanciero
{
    public DateTime Fecha { get; set; }
    public DateTime Creado { get; set; }
    public OrigenMovimiento Origen { get; set; }
    public bool EsIngreso => Origen == OrigenMovimiento.Venta;

    /// <summary>Venta de café, categoría del gasto, Pago de recolección o Mano de obra de labores.</summary>
    public string Concepto { get; set; } = string.Empty;

    /// <summary>Descripción del gasto, nombre de la labor u observaciones.</summary>
    public string? Detalle { get; set; }

    /// <summary>Comprador, trabajador o proveedor.</summary>
    public string? Persona { get; set; }

    public int? TerrenoId { get; set; }
    public string? TerrenoCodigo { get; set; }
    public string? TerrenoNombre { get; set; }

    public int? PeriodoId { get; set; }
    public string? Periodo { get; set; }

    /// <summary>Cajuelas, fanegas, kg u horas.</summary>
    public decimal? Cantidad { get; set; }
    public UnidadVentaCafe? Unidad { get; set; }
    public decimal? Precio { get; set; }
    public decimal HorasPorJornada { get; set; }

    public decimal Monto { get; set; }

    /// <summary>Solo ventas: café en fruta o seco.</summary>
    public TipoCafeVenta? TipoCafe { get; set; }

    /// <summary>Solo recolección y labores: si ya se incluyó en un pago a trabajadores.</summary>
    public bool? Pagado { get; set; }

    /// <summary>Solo gastos de compra de insumos: qué se compró (ej. "Abono 10-30-10: 20 sacos").</summary>
    public string? Insumos { get; set; }

    /// <summary>Id del registro de origen (venta, gasto, recolección o avance de labor).</summary>
    public int OrigenId { get; set; }

    /// <summary>Ej.: "30 cajuelas × ₡3,000.00" o "8 h × ₡12,000.00 por jornada de 8 h".</summary>
    public string? CantidadTexto { get; set; }

    /// <summary>Cajuelas que representa el movimiento (ventas en cajuelas o recolección).</summary>
    public decimal Cajuelas => Unidad == UnidadVentaCafe.Cajuela ? Cantidad ?? 0 : 0;
}

/// <summary>
/// Junta en una sola lista los ingresos y egresos de la finca:
/// ventas y gastos (registrados en Finanzas) y, además, lo que se paga por recolección
/// y por labores. Estos dos últimos se LEEN de donde ya están registrados
/// (Recolecciones y avances de Labores); no se copian ni se guardan otra vez,
/// así que no hay forma de que se dupliquen.
/// </summary>
public class MovimientosFinancierosService
{
    /// <summary>Categorías de gasto que podrían repetir un pago de recolección o de labores.</summary>
    public static readonly string[] CategoriasDePlanilla = { "Planilla", "Mano de obra" };

    private readonly AppDbContext _db;
    public MovimientosFinancierosService(AppDbContext db) => _db = db;

    public static string Unidades(decimal cantidad, UnidadVentaCafe? unidad) => unidad switch
    {
        UnidadVentaCafe.Cajuela => cantidad == 1 ? "cajuela" : "cajuelas",
        UnidadVentaCafe.Fanega => cantidad == 1 ? "fanega" : "fanegas",
        UnidadVentaCafe.Kilogramo => "kg",
        _ => ""
    };

    public async Task<List<MovimientoFinanciero>> ObtenerAsync(
        DateTime? desde, DateTime? hasta, int? periodoId, CancellationToken ct = default)
    {
        var d = desde?.Date;
        var h = hasta?.Date;

        var ventas = await _db.Ventas.AsNoTracking()
            .Where(v => (d == null || v.Fecha >= d) && (h == null || v.Fecha <= h)
                     && (periodoId == null || v.PeriodoProductivoId == periodoId))
            .Select(v => new MovimientoFinanciero
            {
                Fecha = v.Fecha,
                Creado = v.FechaCreacion,
                Origen = OrigenMovimiento.Venta,
                OrigenId = v.Id,
                Concepto = "Venta de café",
                TipoCafe = v.TipoCafe,
                Detalle = v.Observaciones,
                Persona = v.Comprador,
                PeriodoId = v.PeriodoProductivoId,
                Periodo = v.PeriodoProductivo != null ? v.PeriodoProductivo.Nombre : null,
                Cantidad = v.Cantidad,
                Unidad = v.Unidad,
                Precio = v.PrecioUnitario,
                Monto = v.Total
            })
            .ToListAsync(ct);

        var gastos = await _db.Gastos.AsNoTracking()
            .Where(g => (d == null || g.Fecha >= d) && (h == null || g.Fecha <= h)
                     && (periodoId == null || g.PeriodoProductivoId == periodoId))
            .Select(g => new MovimientoFinanciero
            {
                Fecha = g.Fecha,
                Creado = g.FechaCreacion,
                Origen = OrigenMovimiento.Gasto,
                OrigenId = g.Id,
                Concepto = g.CategoriaGasto.Nombre,
                Detalle = g.Descripcion,
                Persona = g.Proveedor,
                TerrenoId = g.TerrenoId,
                TerrenoCodigo = g.Terreno != null ? g.Terreno.Codigo : null,
                TerrenoNombre = g.Terreno != null ? g.Terreno.Nombre : null,
                PeriodoId = g.PeriodoProductivoId,
                Periodo = g.PeriodoProductivo != null ? g.PeriodoProductivo.Nombre : null,
                Monto = g.Monto
            })
            .ToListAsync(ct);

        // Pago por recolección: cajuelas × precio de ese día, tal como se registró.
        var recolecciones = await _db.Recolecciones.AsNoTracking()
            .Where(r => r.MontoPago > 0
                     && (d == null || r.Fecha >= d) && (h == null || r.Fecha <= h)
                     && (periodoId == null || r.PeriodoProductivoId == periodoId))
            .Select(r => new MovimientoFinanciero
            {
                Fecha = r.Fecha,
                Creado = r.FechaCreacion,
                Origen = OrigenMovimiento.Recoleccion,
                OrigenId = r.Id,
                Concepto = "Pago de recolección",
                Detalle = r.Observaciones,
                Persona = r.Colaborador.Nombre,
                TerrenoId = r.TerrenoId,
                TerrenoCodigo = r.Terreno.Codigo,
                TerrenoNombre = r.Terreno.Nombre,
                PeriodoId = r.PeriodoProductivoId,
                Periodo = r.PeriodoProductivo.Nombre,
                Cantidad = r.Cajuelas,
                Unidad = UnidadVentaCafe.Cajuela,
                Precio = r.TarifaCajuela,
                Monto = r.MontoPago
            })
            .ToListAsync(ct);

        // Pago de labores: horas trabajadas × tarifa por jornada, tal como quedó en cada avance.
        var avances = await _db.LaboresAvances.AsNoTracking()
            .Where(a => a.Costo > 0 && (d == null || a.Fecha >= d) && (h == null || a.Fecha <= h))
            .Select(a => new
            {
                a.Id,
                a.Fecha,
                a.FechaCreacion,
                a.Labor.Tipo,
                a.Labor.TipoOtro,
                a.Labor.TerrenoId,
                a.Labor.Terreno.Codigo,
                TerrenoNombre = a.Labor.Terreno.Nombre,
                Colaborador = a.Colaborador.Nombre,
                a.Horas,
                a.HorasPorJornada,
                a.TarifaJornada,
                a.Costo
            })
            .ToListAsync(ct);

        // Las labores no guardan período: se ubican en el período cuyas fechas y fincas o lotes coinciden.
        var periodos = await PeriodosConTerrenosAsync(ct);
        var labores = avances
            .Select(a =>
            {
                var p = periodos.FirstOrDefault(p => p.Contiene(a.Fecha, a.TerrenoId));
                return new MovimientoFinanciero
                {
                    Fecha = a.Fecha,
                    Creado = a.FechaCreacion,
                    Origen = OrigenMovimiento.Labor,
                    OrigenId = a.Id,
                    Concepto = "Mano de obra de labores",
                    Detalle = Ui.NombreLabor(a.Tipo, a.TipoOtro),
                    Persona = a.Colaborador,
                    TerrenoId = a.TerrenoId,
                    TerrenoCodigo = a.Codigo,
                    TerrenoNombre = a.TerrenoNombre,
                    PeriodoId = p?.Id,
                    Periodo = p?.Nombre,
                    Cantidad = a.Horas,
                    Precio = a.TarifaJornada,
                    HorasPorJornada = a.HorasPorJornada,
                    Monto = a.Costo
                };
            })
            .Where(m => periodoId == null || m.PeriodoId == periodoId)
            .ToList();

        // Qué recolecciones y avances ya se pagaron (módulo Pagos a trabajadores).
        var recoleccionIds = recolecciones.Select(r => r.OrigenId).ToList();
        var avanceIds = labores.Select(l => l.OrigenId).ToList();
        var pagados = await _db.PagoDetalles.AsNoTracking()
            .Where(pd => (pd.RecoleccionId != null && recoleccionIds.Contains(pd.RecoleccionId.Value))
                      || (pd.LaborAvanceId != null && avanceIds.Contains(pd.LaborAvanceId.Value)))
            .Select(pd => new { pd.RecoleccionId, pd.LaborAvanceId })
            .ToListAsync(ct);
        var recoleccionesPagadas = pagados.Where(x => x.RecoleccionId != null).Select(x => x.RecoleccionId!.Value).ToHashSet();
        var avancesPagados = pagados.Where(x => x.LaborAvanceId != null).Select(x => x.LaborAvanceId!.Value).ToHashSet();
        foreach (var r in recolecciones) r.Pagado = recoleccionesPagadas.Contains(r.OrigenId);
        foreach (var l in labores) l.Pagado = avancesPagados.Contains(l.OrigenId);

        // Gastos de compra de insumos: se muestra qué se compró, según la entrada de inventario enlazada.
        var gastoIds = gastos.Select(g => g.OrigenId).ToList();
        var compras = (await _db.MovimientosInventario.AsNoTracking()
                .Where(m => m.GastoId != null && gastoIds.Contains(m.GastoId.Value))
                .Select(m => new { GastoId = m.GastoId!.Value, m.Insumo.Nombre, m.Cantidad, Unidad = m.Insumo.UnidadMedida.Abreviatura })
                .ToListAsync(ct))
            .ToLookup(m => m.GastoId);
        foreach (var g in gastos.Where(g => compras.Contains(g.OrigenId)))
            g.Insumos = string.Join(", ", compras[g.OrigenId].Select(c => $"{c.Nombre}: {c.Cantidad:0.##} {c.Unidad}"));

        var todos = ventas.Concat(gastos).Concat(recolecciones).Concat(labores).ToList();
        foreach (var m in todos)
            m.CantidadTexto = TextoCantidad(m);
        return todos;
    }

    /// <summary>Recolecciones del filtro que no tienen precio y por eso no suman como egreso.</summary>
    public Task<int> RecoleccionesSinPrecioAsync(DateTime? desde, DateTime? hasta, int? periodoId, CancellationToken ct = default)
    {
        var d = desde?.Date;
        var h = hasta?.Date;
        return _db.Recolecciones.AsNoTracking()
            .CountAsync(r => r.TarifaCajuela <= 0
                          && (d == null || r.Fecha >= d) && (h == null || r.Fecha <= h)
                          && (periodoId == null || r.PeriodoProductivoId == periodoId), ct);
    }

    private static string? TextoCantidad(MovimientoFinanciero m)
    {
        if (m.Cantidad is not { } c || m.Precio is not { } p) return null;
        if (m.Origen == OrigenMovimiento.Labor)
            return $"{c:0.##} h × ₡{p:N2} por jornada de {m.HorasPorJornada:0.##} h";
        return $"{c:0.##} {Unidades(c, m.Unidad)} × ₡{p:N2}";
    }

    private sealed record PeriodoFechas(int Id, string Nombre, DateTime Inicio, DateTime Fin, HashSet<int> Terrenos)
    {
        public bool Contiene(DateTime fecha, int terrenoId) =>
            fecha.Date >= Inicio && fecha.Date <= Fin && (Terrenos.Count == 0 || Terrenos.Contains(terrenoId));
    }

    private async Task<List<PeriodoFechas>> PeriodosConTerrenosAsync(CancellationToken ct)
    {
        var hoy = DateTime.Today;
        var lotesPorFinca = (await _db.Terrenos.AsNoTracking()
                .Where(t => t.FincaPadreId != null)
                .Select(t => new { t.Id, Padre = t.FincaPadreId!.Value })
                .ToListAsync(ct))
            .ToLookup(t => t.Padre, t => t.Id);
        var asignados = (await _db.PeriodosTerrenos.AsNoTracking()
                .Select(pt => new { pt.PeriodoProductivoId, pt.TerrenoId })
                .ToListAsync(ct))
            .ToLookup(x => x.PeriodoProductivoId, x => x.TerrenoId);

        return (await _db.PeriodosProductivos.AsNoTracking()
                .OrderByDescending(p => p.FechaInicio)
                .Select(p => new { p.Id, p.Nombre, p.FechaInicio, p.FechaFin, p.Cerrado })
                .ToListAsync(ct))
            .Select(p => new PeriodoFechas(
                p.Id, p.Nombre, p.FechaInicio.Date,
                // Un período abierto sigue sumando hasta hoy; uno cerrado llega hasta su fecha final.
                p.Cerrado ? (p.FechaFin ?? hoy).Date : (p.FechaFin is { } f && f.Date > hoy ? f.Date : hoy),
                asignados[p.Id].SelectMany(t => lotesPorFinca[t].Append(t)).ToHashSet()))
            .ToList();
    }
}
