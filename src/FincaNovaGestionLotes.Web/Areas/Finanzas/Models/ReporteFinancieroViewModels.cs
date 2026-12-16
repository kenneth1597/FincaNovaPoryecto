using FincaNovaGestionLotes.Web.Services.Reportes;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Models;

public class ReporteFinancieroViewModel
{
    public int? PeriodoProductivoId { get; set; }

    public IEnumerable<SelectListItem> Periodos { get; set; } = Enumerable.Empty<SelectListItem>();

    /// <summary>Ventas de café.</summary>
    public decimal TotalIngresos { get; set; }

    /// <summary>Gastos + pago de recolección + mano de obra de labores.</summary>
    public decimal TotalEgresos { get; set; }

    public decimal Balance => TotalIngresos - TotalEgresos;

    public decimal TotalGastos { get; set; }
    public decimal TotalRecoleccion { get; set; }
    public decimal TotalLabores { get; set; }

    /// <summary>Recolección y labores que todavía no se han incluido en un pago a trabajadores.</summary>
    public decimal PorPagar { get; set; }

    public decimal CajuelasRecolectadas { get; set; }
    public decimal CajuelasPagadas { get; set; }
    public decimal CajuelasVendidas { get; set; }
    public decimal HorasLabores { get; set; }
    public int RecoleccionesSinPrecio { get; set; }
    public decimal GastosPlanilla { get; set; }

    /// <summary>Egresos sin período (solo con "Todos los períodos"); Costo de producción no los incluye.</summary>
    public decimal GastosSinPeriodo { get; set; }
    public decimal ManoObraSinPeriodo { get; set; }
    public decimal HorasSinPeriodo { get; set; }

    public IReadOnlyList<ResumenFinancieroViewModel> PorPeriodo { get; set; } = Array.Empty<ResumenFinancieroViewModel>();
    public IReadOnlyList<ResumenFinancieroViewModel> PorMes { get; set; } = Array.Empty<ResumenFinancieroViewModel>();

    /// <summary>Ingresos por tipo de café y unidad (fruta en cajuelas, seco en kg…).</summary>
    public IReadOnlyList<FilaDetalle> IngresosPorTipo { get; set; } = Array.Empty<FilaDetalle>();
    public IReadOnlyList<FilaDetalle> IngresosPorComprador { get; set; } = Array.Empty<FilaDetalle>();

    /// <summary>Egresos por concepto: cada categoría de gasto, recolección y labores.</summary>
    public IReadOnlyList<FilaDetalle> EgresosPorConcepto { get; set; } = Array.Empty<FilaDetalle>();

    public IReadOnlyList<FilaDetalle> RecoleccionPorTrabajador { get; set; } = Array.Empty<FilaDetalle>();
    public IReadOnlyList<FilaDetalle> RecoleccionPorLote { get; set; } = Array.Empty<FilaDetalle>();
    public IReadOnlyList<FilaDetalle> LaboresPorTrabajador { get; set; } = Array.Empty<FilaDetalle>();
    public IReadOnlyList<FilaDetalle> LaboresPorTipo { get; set; } = Array.Empty<FilaDetalle>();

    /// <summary>Cada gasto registrado (insumos, transporte, servicios…).</summary>
    public IReadOnlyList<MovimientoFinanciero> Gastos { get; set; } = Array.Empty<MovimientoFinanciero>();

    /// <summary>Todos los movimientos, para la hoja "Movimientos" del Excel.</summary>
    public IReadOnlyList<MovimientoFinanciero> Movimientos { get; set; } = Array.Empty<MovimientoFinanciero>();
}

/// <summary>Una línea del reporte: ingresos, egresos y balance de un período o de un mes.</summary>
public class ResumenFinancieroViewModel
{
    public string Nombre { get; set; } = string.Empty;
    public decimal Ingresos { get; set; }
    public decimal Egresos { get; set; }
    public decimal Balance => Ingresos - Egresos;
}

/// <summary>Línea de detalle: a quién, de qué lote o de qué tipo; cuánto y por cuánto.</summary>
public class FilaDetalle
{
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Texto de apoyo (lotes, labores, de dónde sale el dato).</summary>
    public string? Nota { get; set; }

    public decimal Cantidad { get; set; }

    /// <summary>"cajuelas", "kg", "h"…</summary>
    public string? Unidad { get; set; }

    /// <summary>Precio promedio por unidad (monto ÷ cantidad).</summary>
    public decimal? Precio => Cantidad > 0 && !string.IsNullOrEmpty(Unidad) ? Math.Round(Monto / Cantidad, 2) : null;

    public decimal Monto { get; set; }

    /// <summary>Parte del monto que todavía no se ha pagado (solo recolección y labores).</summary>
    public decimal PorPagar { get; set; }

    /// <summary>Los gastos no llevan estado de pago (Pagado / Por pagar); solo recolección y labores.</summary>
    public bool SinEstadoPago { get; set; }

    public string CantidadTexto => string.IsNullOrEmpty(Unidad) ? "—" : $"{Cantidad:#,##0.##} {(Cantidad == 1 ? Unidad.TrimEnd('s') : Unidad)}";
}
