using System.ComponentModel.DataAnnotations;

namespace FincaNovaGestionLotes.Web.ViewSupport;

/// <summary>Rechaza fechas imposibles (año 0001, 0206…) y, si se pide, las futuras.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class FechaValidaAttribute : ValidationAttribute
{
    public bool PermiteFutura { get; set; }

    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is not DateTime fecha) return ValidationResult.Success;

        var mensaje = fecha.Date < Validaciones.FechaMinima
            ? $"Revisa la fecha: no puede ser anterior al {Validaciones.FechaMinima:dd/MM/yyyy}."
            : !PermiteFutura && fecha.Date > DateTime.Today
                ? "La fecha no puede ser futura."
                : fecha.Date > DateTime.Today.AddYears(10)
                    ? "Revisa la fecha: está demasiado lejos en el futuro."
                    : null;

        return mensaje is null
            ? ValidationResult.Success
            : new ValidationResult(mensaje, context.MemberName is { } campo ? new[] { campo } : null);
    }
}
