using FincaNovaGestionLotes.Web.Services.Seguridad;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace FincaNovaGestionLotes.Web.ViewSupport;

/// <summary>Agrega a los &lt;script&gt; de las vistas el código que exige la Content-Security-Policy.</summary>
[HtmlTargetElement("script")]
public class ScriptNonceTagHelper : TagHelper
{
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output) =>
        output.Attributes.SetAttribute("nonce", CabecerasSeguridad.Nonce(ViewContext.HttpContext));
}
