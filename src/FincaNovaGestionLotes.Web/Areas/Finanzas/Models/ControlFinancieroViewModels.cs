using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Models;

public class ControlFinancieroViewModel
{
    [DataType(DataType.Date)]
    public DateTime? Desde { get; set; }

    [DataType(DataType.Date)]
    public DateTime? Hasta { get; set; }

    public int? PeriodoProductivoId { get; set; }

    /// <summary>"ingresos", "egresos" o vacío para ver todo.</summary>
    public string? Tipo { get; set; }

    public int Pagina { get; set; } = 1;

    public IEnumerable<SelectListItem> Periodos { get; set; } = Enumerable.Empty<SelectListItem>();

    /// <summary>Ventas que cumplen el filtro de fechas y período.</summary>
    public decimal TotalIngresos { get; set; }

    /// <summary>Gastos + pago de recolección + mano de obra de labores.</summary>
    public decimal TotalEgresos { get; set; }

    public decimal Balance => TotalIngresos - TotalEgresos;

    public decimal TotalGastos { get; set; }
    public decimal TotalRecoleccion { get; set; }
    public decimal TotalLabores { get; set; }

    public IReadOnlyList<MovimientoFinanciero> Movimientos { get; set; } = Array.Empty<MovimientoFinanciero>();
    public PaginaInfo Paginacion { get; set; } = new();

    /// <summary>Suma de los movimientos que se ven en la tabla (con el filtro de tipo).</summary>
    public decimal TablaIngresos { get; set; }
    public decimal TablaEgresos { get; set; }

    public IReadOnlyList<EgresoCategoriaViewModel> EgresosPorCategoria { get; set; } = Array.Empty<EgresoCategoriaViewModel>();

    /// <summary>Gastos en Planilla o Mano de obra: podrían repetir pagos que ya se suman solos.</summary>
    public decimal GastosPlanilla { get; set; }

    public int RecoleccionesSinPrecio { get; set; }
}

public class EgresoCategoriaViewModel
{
    public string Categoria { get; set; } = string.Empty;
    public decimal Total { get; set; }

    /// <summary>Texto corto cuando el monto viene de otro módulo (recolección o labores).</summary>
    public string? Origen { get; set; }
}
