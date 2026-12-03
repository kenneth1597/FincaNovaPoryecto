using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Domain.Terrenos;
using System.ComponentModel.DataAnnotations;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Models;

public class OpcionSelectViewModel
{
    public int Id { get; set; }
    public string Texto { get; set; } = string.Empty;
}

public class PesoSecadoItemViewModel
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public string TerrenoCodigo { get; set; } = string.Empty;
    public string TerrenoNombre { get; set; } = string.Empty;
    public string PeriodoNombre { get; set; } = string.Empty;
    public decimal PesoKg { get; set; }
    public string? Observaciones { get; set; }
    public string? RegistradoPor { get; set; }
}

public class PesoSecadoFormViewModel
{
    [Required(ErrorMessage = "Debe seleccionar un período productivo.")]
    [Display(Name = "Período productivo")]
    public int PeriodoProductivoId { get; set; }

    [Required(ErrorMessage = "Debe seleccionar una finca o lote.")]
    [Display(Name = "Terreno (Finca / Lote)")]
    public int TerrenoId { get; set; }

    [Required(ErrorMessage = "La fecha es obligatoria.")]
    [DataType(DataType.Date)]
    [Display(Name = "Fecha de secado")]
    public DateTime Fecha { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "El peso después del secado es obligatorio.")]
    [Range(0.01, 100000000, ErrorMessage = "El peso debe ser mayor a 0.")]
    [Display(Name = "Peso después del secado (kg)")]
    public decimal PesoKg { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    public IEnumerable<OpcionSelectViewModel> Periodos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
    public IEnumerable<OpcionSelectViewModel> Terrenos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
}

public class PesoProcesadoItemViewModel
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public string TerrenoCodigo { get; set; } = string.Empty;
    public string TerrenoNombre { get; set; } = string.Empty;
    public string PeriodoNombre { get; set; } = string.Empty;
    public decimal PesoKg { get; set; }
    public string? Observaciones { get; set; }
    public string? RegistradoPor { get; set; }
}

public class PesoProcesadoFormViewModel
{
    [Required(ErrorMessage = "Debe seleccionar un período productivo.")]
    [Display(Name = "Período productivo")]
    public int PeriodoProductivoId { get; set; }

    [Required(ErrorMessage = "Debe seleccionar una finca o lote.")]
    [Display(Name = "Terreno (Finca / Lote)")]
    public int TerrenoId { get; set; }

    [Required(ErrorMessage = "La fecha es obligatoria.")]
    [DataType(DataType.Date)]
    [Display(Name = "Fecha de procesado")]
    public DateTime Fecha { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "El peso del café procesado es obligatorio.")]
    [Range(0.01, 100000000, ErrorMessage = "El peso debe ser mayor a 0.")]
    [Display(Name = "Peso café procesado (kg)")]
    public decimal PesoKg { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    public IEnumerable<OpcionSelectViewModel> Periodos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
    public IEnumerable<OpcionSelectViewModel> Terrenos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
}

public class RendimientoLoteItemViewModel
{
    public int TerrenoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public TipoTerreno Tipo { get; set; }
    public decimal PesoRecolectadoKg { get; set; }
    public decimal PesoSecadoKg { get; set; }
    public decimal PesoProcesadoKg { get; set; }

    public decimal RendimientoSecadoPorcentaje => PesoRecolectadoKg > 0
        ? Math.Round((PesoSecadoKg / PesoRecolectadoKg) * 100, 2)
        : 0;

    public decimal RendimientoProcesadoPorcentaje => PesoRecolectadoKg > 0
        ? Math.Round((PesoProcesadoKg / PesoRecolectadoKg) * 100, 2)
        : 0;
}

public class RendimientoLoteFiltroViewModel
{
    public int? PeriodoProductivoId { get; set; }
    public IEnumerable<OpcionSelectViewModel> Periodos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
    public List<RendimientoLoteItemViewModel> Items { get; set; } = new();
}