using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Models;

/// <summary>Pantalla "Costo de producción por cajuela" (HU-17).</summary>
public class CostoCajuelaViewModel
{
    public int? PeriodoProductivoId { get; set; }

    /// <summary>Finca o lote; una finca incluye sus lotes.</summary>
    public int? TerrenoId { get; set; }

    public int Pagina { get; set; } = 1;

    public IEnumerable<SelectListItem> Periodos { get; set; } = Enumerable.Empty<SelectListItem>();
    public IEnumerable<SelectListItem> Terrenos { get; set; } = Enumerable.Empty<SelectListItem>();

    /// <summary>Nombre del terreno elegido, para los textos de la pantalla.</summary>
    public string? TerrenoNombre { get; set; }

    public decimal TotalGastos { get; set; }
    public decimal TotalPagoRecoleccion { get; set; }
    public decimal TotalManoObra { get; set; }
    public decimal TotalCajuelas { get; set; }
    public decimal TotalCosto => TotalGastos + TotalPagoRecoleccion + TotalManoObra;
    public decimal? CostoPorCajuela => TotalCajuelas > 0 ? Math.Round(TotalCosto / TotalCajuelas, 2) : null;

    /// <summary>Precio promedio de venta de la cajuela en los períodos mostrados.</summary>
    public decimal? PrecioVentaCajuela { get; set; }
    public decimal? MargenPorCajuela => CostoPorCajuela is { } c && PrecioVentaCajuela is { } p ? p - c : null;

    public int RecoleccionesSinPrecio { get; set; }

    /// <summary>Gastos que no tienen período y por eso no entran en el cálculo.</summary>
    public decimal GastosSinPeriodo { get; set; }

    /// <summary>Gastos generales (sin finca ni lote) que quedan fuera al filtrar por terreno.</summary>
    public decimal GastosGeneralesExcluidos { get; set; }

    public IReadOnlyList<CostoProduccionFila> Filas { get; set; } = Array.Empty<CostoProduccionFila>();

    public PaginaInfo Paginacion { get; set; } = new();
}
