using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// Cuando una fecha o un número llega vacío, .NET pone siempre el mismo texto
/// y no el mensaje escrito en el modelo. Aquí se cambia por el del campo:
/// «La fecha es obligatoria.» en lugar de «Este campo es obligatorio.».
/// </summary>
public class MensajesObligatoriosFilter : IActionFilter
{
    public const string TextoGeneral = "Este campo es obligatorio.";

    private readonly IModelMetadataProvider _metadatos;
    public MensajesObligatoriosFilter(IModelMetadataProvider metadatos) => _metadatos = metadatos;

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ModelState.IsValid) return;

        foreach (var (clave, entrada) in context.ModelState)
        {
            if (entrada is null || !entrada.Errors.Any(e => e.ErrorMessage == TextoGeneral)) continue;

            var propiedad = context.ActionArguments.Values
                .Where(a => a is not null && a.GetType().IsClass && a is not string)
                .Select(a => _metadatos.GetMetadataForType(a!.GetType()).Properties[clave])
                .FirstOrDefault(p => p is not null);
            var requerido = propiedad?.ValidatorMetadata.OfType<RequiredAttribute>().FirstOrDefault();
            if (propiedad is null || requerido is null) continue;

            entrada.Errors.Clear();
            entrada.Errors.Add(requerido.FormatErrorMessage(propiedad.GetDisplayName()));
        }
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
