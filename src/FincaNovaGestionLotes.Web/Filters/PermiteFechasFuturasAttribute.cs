namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// Para listados que sí tienen fechas futuras (labores programadas):
/// <see cref="RangoFechasFilter"/> no las recorta a hoy.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class PermiteFechasFuturasAttribute : Attribute
{
}
