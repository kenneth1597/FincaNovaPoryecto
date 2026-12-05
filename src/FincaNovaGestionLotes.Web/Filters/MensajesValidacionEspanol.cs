using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// Da un mensaje en español, corto y claro, a toda validación que no tenga uno propio
/// (si no, .NET usa el suyo en inglés: "The X field is required.").
/// Los mensajes que ya están escritos en cada modelo no se tocan.
/// </summary>
public class MensajesValidacionEspanol : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        // Los números, fechas y opciones que no aceptan vacío (int, decimal, DateTime, enums…):
        // .NET les agrega por su cuenta un [Required] con el mensaje en inglés.
        // Se agrega aquí con mensaje en español para que no lo ponga él.
        var tipo = context.Key.ModelType;
        var esValorObligatorio = context.Key.MetadataKind == ModelMetadataKind.Property
                                 && tipo.IsValueType && Nullable.GetUnderlyingType(tipo) is null;
        if (esValorObligatorio && !context.ValidationMetadata.ValidatorMetadata.OfType<RequiredAttribute>().Any())
            context.ValidationMetadata.ValidatorMetadata.Add(new RequiredAttribute { ErrorMessage = "«{0}» es obligatorio." });

        foreach (var atributo in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            if (!string.IsNullOrEmpty(atributo.ErrorMessage) || !string.IsNullOrEmpty(atributo.ErrorMessageResourceName))
                continue;

            atributo.ErrorMessage = atributo switch
            {
                RequiredAttribute => "«{0}» es obligatorio.",
                StringLengthAttribute s when s.MinimumLength > 0 => "«{0}» debe tener entre {2} y {1} caracteres.",
                StringLengthAttribute => "«{0}» no puede pasar de {1} caracteres.",
                MaxLengthAttribute => "«{0}» no puede pasar de {1} caracteres.",
                MinLengthAttribute => "«{0}» debe tener al menos {1} caracteres.",
                RangeAttribute => "«{0}» debe estar entre {1} y {2}.",
                EmailAddressAttribute => "Escriba un correo válido.",
                PhoneAttribute => "Escriba un teléfono válido.",
                UrlAttribute => "Escriba una dirección web válida.",
                CompareAttribute => "«{0}» no coincide con «{1}».",
                RegularExpressionAttribute => "El formato de «{0}» no es válido.",
                _ => "«{0}» no es válido."
            };
        }
    }
}
