using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// La app muestra los números como en Costa Rica (1 500,50), pero los campos
/// type="number" siempre envían punto decimal (1500.50). Aquí se aceptan los dos:
/// el punto o la coma es el separador decimal y no se admiten separadores de miles.
/// </summary>
public class DecimalModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext ctx)
    {
        var valor = ctx.ValueProvider.GetValue(ctx.ModelName);
        if (valor == ValueProviderResult.None) return Task.CompletedTask;

        ctx.ModelState.SetModelValue(ctx.ModelName, valor);
        var texto = valor.FirstValue?.Trim();

        if (string.IsNullOrEmpty(texto))
        {
            if (ctx.ModelMetadata.IsReferenceOrNullableType)
                ctx.Result = ModelBindingResult.Success(null);
            else
                ctx.ModelState.TryAddModelError(ctx.ModelName,
                    ctx.ModelMetadata.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(texto ?? ""));
            return Task.CompletedTask;
        }

        if (decimal.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var numero))
            ctx.Result = ModelBindingResult.Success(numero);
        else
            ctx.ModelState.TryAddModelError(ctx.ModelName,
                ctx.ModelMetadata.ModelBindingMessageProvider.ValueMustBeANumberAccessor(ctx.ModelMetadata.GetDisplayName()));

        return Task.CompletedTask;
    }
}

public class DecimalModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(decimal) ? new DecimalModelBinder() : null;
}
