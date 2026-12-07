using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// Regla única para los filtros de fechas de los listados y reportes (Desde / Hasta):
/// ninguna fecha puede pasar de hoy (salvo con <see cref="PermiteFechasFuturasAttribute"/>) y "Desde" no puede quedar después de "Hasta".
/// El navegador ya lo impide (site.js); esto cubre enlaces escritos a mano o
/// navegadores sin calendario.
/// </summary>
public class RangoFechasFilter : IActionFilter
{
    public const string ClaveAviso = "AvisoFechas";

    private static readonly string[] NombresDesde = { "desde", "fechaInicio" };
    private static readonly string[] NombresHasta = { "hasta", "fechaFin" };

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
            return;

        var avisos = new List<string>();
        var futuras = context.ActionDescriptor.EndpointMetadata.OfType<PermiteFechasFuturasAttribute>().Any();

        // 1) Parámetros sueltos: Index(DateTime? desde, DateTime? hasta)
        var claveDesde = Buscar(context.ActionArguments, NombresDesde);
        var claveHasta = Buscar(context.ActionArguments, NombresHasta);
        if (claveDesde is not null || claveHasta is not null)
        {
            var desde = claveDesde is null ? null : context.ActionArguments[claveDesde] as DateTime?;
            var hasta = claveHasta is null ? null : context.ActionArguments[claveHasta] as DateTime?;
            if (Corregir(ref desde, ref hasta, avisos, futuras))
            {
                if (claveDesde is not null) context.ActionArguments[claveDesde] = desde;
                if (claveHasta is not null) context.ActionArguments[claveHasta] = hasta;
                LimpiarModelState(context);
            }
        }

        // 2) Modelos de filtro con propiedades Desde / Hasta
        foreach (var argumento in context.ActionArguments.Values)
        {
            if (argumento is null || argumento is DateTime) continue;
            var tipo = argumento.GetType();
            if (!tipo.IsClass || tipo == typeof(string)) continue;

            var propDesde = tipo.GetProperty("Desde");
            var propHasta = tipo.GetProperty("Hasta");
            if (!EsFecha(propDesde) && !EsFecha(propHasta)) continue;

            var desde = EsFecha(propDesde) ? (DateTime?)propDesde!.GetValue(argumento) : null;
            var hasta = EsFecha(propHasta) ? (DateTime?)propHasta!.GetValue(argumento) : null;
            if (Corregir(ref desde, ref hasta, avisos, futuras))
            {
                if (EsFecha(propDesde) && propDesde!.CanWrite) propDesde.SetValue(argumento, desde);
                if (EsFecha(propHasta) && propHasta!.CanWrite) propHasta.SetValue(argumento, hasta);
                LimpiarModelState(context);
            }
        }

        if (avisos.Count > 0 && context.Controller is Controller controller)
            controller.ViewData[ClaveAviso] = string.Join(" ", avisos.Distinct());
    }

    public void OnActionExecuted(ActionExecutedContext context) { }

    /// <summary>Devuelve true si tuvo que cambiar alguna fecha.</summary>
    private static bool Corregir(ref DateTime? desde, ref DateTime? hasta, List<string> avisos, bool futuras)
    {
        var hoy = DateTime.Today;
        var cambio = false;

        if (!futuras && (desde?.Date > hoy || hasta?.Date > hoy))
        {
            if (desde?.Date > hoy) desde = hoy;
            if (hasta?.Date > hoy) hasta = hoy;
            avisos.Add("No se puede buscar en fechas futuras; se buscó hasta hoy.");
            cambio = true;
        }

        if (desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date)
        {
            (desde, hasta) = (hasta, desde);
            avisos.Add("La fecha «Desde» era posterior a «Hasta»; se invirtieron.");
            cambio = true;
        }

        return cambio;
    }

    private static string? Buscar(IDictionary<string, object?> argumentos, string[] nombres) =>
        argumentos.Keys.FirstOrDefault(k =>
            nombres.Contains(k, StringComparer.OrdinalIgnoreCase)
            && (argumentos[k] is null || argumentos[k] is DateTime));

    private static bool EsFecha(System.Reflection.PropertyInfo? p) =>
        p is not null && (p.PropertyType == typeof(DateTime?) || p.PropertyType == typeof(DateTime));

    /// <summary>
    /// Los campos con asp-for muestran lo que vino en la URL (ModelState) antes que el valor
    /// corregido; se borra esa entrada para que se vea la fecha ya corregida.
    /// </summary>
    private static void LimpiarModelState(ActionExecutingContext context)
    {
        var claves = context.ModelState.Keys
            .Where(k => NombresDesde.Concat(NombresHasta)
                .Any(n => k.Equals(n, StringComparison.OrdinalIgnoreCase)
                          || k.EndsWith("." + n, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        foreach (var k in claves) context.ModelState.Remove(k);
    }
}
