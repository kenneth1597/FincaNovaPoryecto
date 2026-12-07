using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Produccion;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Models;

public class OpcionSelectViewModel
{
    public int Id { get; set; }
    public string Texto { get; set; } = string.Empty;
}

public class PesoItemViewModel
{
    public int Id { get; set; }
    public DateTime Fecha { get; set; }
    public string TerrenoCodigo { get; set; } = string.Empty;
    public string TerrenoNombre { get; set; } = string.Empty;
    public string PeriodoNombre { get; set; } = string.Empty;
    public decimal PesoKg { get; set; }

    /// <summary>Solo en café procesado y si se midió.</summary>
    public decimal? HumedadPorcentaje { get; set; }
    public string? Observaciones { get; set; }
    public string? RegistradoPor { get; set; }
}

/// <summary>Formulario del peso después del secado y del café procesado.</summary>
public class PesoFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Selecciona el período productivo.")]
    [Display(Name = "Período productivo")]
    public int? PeriodoProductivoId { get; set; }

    [Required(ErrorMessage = "Selecciona la finca o el lote.")]
    [Display(Name = "Finca o lote")]
    public int? TerrenoId { get; set; }

    [Required(ErrorMessage = "Indica la fecha en que se pesó el café.")]
    [FechaValida]
    [Display(Name = "Fecha")]
    public DateTime? Fecha { get; set; }

    [Required(ErrorMessage = "Escribe el peso en kilos.")]
    [Range(0.01, 1000000, ErrorMessage = "El peso debe ser mayor a 0 y no pasar de 1 000 000 kg.")]
    [Display(Name = "Peso (kg)")]
    public decimal? PesoKg { get; set; }

    [Range(5, 30, ErrorMessage = "La humedad debe estar entre 5 y 30 %. Si no la mediste, déjala vacía.")]
    [Display(Name = "Humedad del café oro (%)")]
    public decimal? HumedadPorcentaje { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    [ValidateNever] public IReadOnlyList<PeriodoOpcion> Periodos { get; set; } = Array.Empty<PeriodoOpcion>();
    [ValidateNever] public IReadOnlyList<LoteOpcion> Lotes { get; set; } = Array.Empty<LoteOpcion>();
}

/// <summary>Textos que cambian entre el peso de secado y el del café procesado.</summary>
public record TextosPeso(
    string Titulo, string Subtitulo, string Registrar, string Editar, string Ayuda,
    string EtiquetaPeso, string Columna, string TipoCafe, string Vacio, string VacioAyuda,
    string EjemploPeso, string EjemploNota, string Nombre);

/// <summary>Un lote con su café en cada etapa, sumado sobre los períodos del filtro.</summary>
public class RendimientoLoteItemViewModel
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;

    /// <summary>El rendimiento usa solo los períodos que ya tienen fruta y café oro.</summary>
    public ResumenCafe Resumen { get; set; } = null!;
    public EtapasCafe Etapas => Resumen.Total;
    public bool Incompleto { get; set; }
    public IReadOnlyList<string> Avisos { get; set; } = Array.Empty<string>();
}

public class RendimientoLoteFiltroViewModel
{
    public int? PeriodoProductivoId { get; set; }
    public IEnumerable<OpcionSelectViewModel> Periodos { get; set; } = Enumerable.Empty<OpcionSelectViewModel>();
    public List<RendimientoLoteItemViewModel> Items { get; set; } = new();
    public ResumenCafe Resumen { get; set; } = null!;

    /// <summary>Café que se vendió antes de llegar a la etapa siguiente; las ventas no dicen de qué lote salió.</summary>
    public decimal CajuelasVendidasEnFruta { get; set; }
    public decimal KgVendidosSecos { get; set; }
}
