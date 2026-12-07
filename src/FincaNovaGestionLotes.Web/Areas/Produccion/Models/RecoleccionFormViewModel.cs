using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Produccion;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Models;

/// <summary>Los únicos datos de una recolección que se aceptan del formulario.</summary>
public class RecoleccionFormViewModel
{
    public int Id { get; set; }

    [Display(Name = "Colaborador")]
    [Required(ErrorMessage = "Selecciona el colaborador que recogió el café.")]
    public int? ColaboradorId { get; set; }

    [Display(Name = "Finca o lote")]
    [Required(ErrorMessage = "Selecciona el lote donde se recogió.")]
    public int? TerrenoId { get; set; }

    [Display(Name = "Período productivo")]
    [Required(ErrorMessage = "Selecciona el período productivo.")]
    public int? PeriodoProductivoId { get; set; }

    [Display(Name = "Fecha de recolección")]
    [Required(ErrorMessage = "Indica la fecha de la recolección.")]
    [FechaValida]
    public DateTime? Fecha { get; set; }

    /// <summary>Obligatoria al registrar; los registros antiguos pueden no tenerla.</summary>
    [Display(Name = "Hora")]
    public TimeOnly? Hora { get; set; }

    [Display(Name = "Cantidad")]
    [Required(ErrorMessage = "Escribe cuántas cajuelas se recogieron.")]
    [Range(0.01, 100000, ErrorMessage = "Escribe las cajuelas recogidas: más de 0 y hasta 100 000.")]
    public decimal? Cajuelas { get; set; }

    [Display(Name = "Precio por cajuela")]
    [Required(ErrorMessage = "Escribe el precio que se paga por cajuela.")]
    [Range(0.01, 1000000, ErrorMessage = "El precio por cajuela debe ser mayor a cero y no pasar de ₡1 000 000.")]
    public decimal? TarifaCajuela { get; set; }

    [Display(Name = "Observaciones")]
    [StringLength(500)]
    public string? Observaciones { get; set; }

    [ValidateNever] public IReadOnlyList<PeriodoOpcion> Periodos { get; set; } = Array.Empty<PeriodoOpcion>();
    [ValidateNever] public IReadOnlyList<LoteOpcion> Lotes { get; set; } = Array.Empty<LoteOpcion>();

    public static RecoleccionFormViewModel Desde(Recoleccion r) => new()
    {
        Id = r.Id,
        ColaboradorId = r.ColaboradorId,
        TerrenoId = r.TerrenoId,
        PeriodoProductivoId = r.PeriodoProductivoId,
        Fecha = r.Fecha,
        Hora = r.Hora,
        Cajuelas = r.Cajuelas,
        TarifaCajuela = r.TarifaCajuela > 0 ? r.TarifaCajuela : null,
        Observaciones = r.Observaciones
    };

    /// <summary>Solo se llama con el formulario ya validado.</summary>
    public void CopiarA(Recoleccion r)
    {
        r.ColaboradorId = ColaboradorId!.Value;
        r.TerrenoId = TerrenoId!.Value;
        r.PeriodoProductivoId = PeriodoProductivoId!.Value;
        r.Fecha = Fecha!.Value.Date;
        r.Hora = Hora is { } h ? new TimeOnly(h.Hour, h.Minute) : null;
        r.Cajuelas = Math.Round(Cajuelas!.Value, 2);
        r.TarifaCajuela = Math.Round(TarifaCajuela!.Value, 2);
        r.Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim();
    }
}
