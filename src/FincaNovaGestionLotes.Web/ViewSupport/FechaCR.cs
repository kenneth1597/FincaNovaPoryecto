namespace FincaNovaGestionLotes.Web.ViewSupport;

/// <summary>
/// La base guarda la fecha y hora en UTC; en pantalla siempre se muestra la de Costa Rica,
/// sin depender de la zona horaria del servidor.
/// </summary>
public static class FechaCR
{
    private static readonly TimeZoneInfo Zona = Resolver();

    private static TimeZoneInfo Resolver()
    {
        foreach (var id in new[] { "America/Costa_Rica", "Central America Standard Time" })
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zona)) return zona;
        return TimeZoneInfo.CreateCustomTimeZone("CR", TimeSpan.FromHours(-6), "Costa Rica", "Costa Rica");
    }

    /// <summary>De UTC (como está en la base) a la hora de Costa Rica.</summary>
    public static DateTime ACostaRica(this DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona);

    /// <summary>De un día u hora de Costa Rica a UTC, para comparar con lo guardado.</summary>
    public static DateTime DeCostaRicaAUtc(this DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zona);
}
