using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Reportes;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Models;

public class ReporteProduccionViewModel
{
    [Display(Name = "Lote / finca")]
    public int? TerrenoId { get; set; }

    [Display(Name = "Período")]
    public int? PeriodoProductivoId { get; set; }

    [DataType(DataType.Date)]
    public DateTime? Desde { get; set; }

    [DataType(DataType.Date)]
    public DateTime? Hasta { get; set; }

    public List<SelectListItem> Terrenos { get; set; } = new();
    public List<SelectListItem> Periodos { get; set; } = new();
    public List<ReporteProduccionFilaDto> Filas { get; set; } = new();
}