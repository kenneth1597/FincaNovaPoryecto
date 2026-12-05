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

    /// <summary>Cajuelas de fruta recolectadas (base del cálculo del ICAFE).</summary>
    public decimal Cajuelas { get; set; }

    public decimal Fanegas => ReferenciaIcafe.Fanegas(Cajuelas);

    /// <summary>Rendimiento ICAFE: kilos de café oro por fanega de fruta.</summary>
    public decimal? KgOroPorFanega => ReferenciaIcafe.KgOroPorFanega(Cajuelas, PesoProcesadoKg);

    /// <summary>Kilos por fanega de más (+) o de menos (−) contra el promedio nacional.</summary>
    public decimal? DiferenciaNacional => KgOroPorFanega - ReferenciaIcafe.KgOroPorFanegaNacional;

    /// <summary>Peso del café oro sobre el peso de la fruta (dato de apoyo).</summary>
    public decimal? PorcentajeOroSobreFruta => PesoRecolectadoKg > 0 && PesoProcesadoKg > 0
        ? Math.Round(PesoProcesadoKg / PesoRecolectadoKg * 100, 1)
        : null;

    /// <summary>Peso que se perdió al secar (pulpa, mucílago y agua), sobre la fruta.</summary>
    public decimal? PerdidaSecadoPorcentaje => PesoRecolectadoKg > 0 && PesoSecadoKg > 0
        ? Math.Round((PesoRecolectadoKg - PesoSecadoKg) / PesoRecolectadoKg * 100, 1)
        : null;

    /// <summary>Peso que se perdió en la trilla (cascarilla e impurezas), sobre el pergamino seco.</summary>
    public decimal? PerdidaTrillaPorcentaje => PesoSecadoKg > 0 && PesoProcesadoKg > 0
        ? Math.Round((PesoSecadoKg - PesoProcesadoKg) / PesoSecadoKg * 100, 1)
        : null;
}

public class RendimientoLoteFiltroViewModel
{
    public int? PeriodoProductivoId { get; set; }
    public IEnumerable<OpcionSelectViewModel> Periodos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
    public List<RendimientoLoteItemViewModel> Items { get; set; } = new();
}