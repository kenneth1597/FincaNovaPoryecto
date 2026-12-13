namespace FincaNovaGestionLotes.Web.ViewSupport;

public static class FechaCR
{
    private static readonly TimeZoneInfo Zona = Resolver();

    private static TimeZoneInfo Resolver()
    {
        foreach (var id in new[] { "America/Costa_Rica", "Central America Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("CR", TimeSpan.FromHours(-6), "Costa Rica", "Costa Rica");
    }

    public static DateTime ACostaRica(this DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zona);

    public static DateTime? ACostaRica(this DateTime? utc) =>
        utc.HasValue ? utc.Value.ACostaRica() : null;

    /// <summary>Formato estándar de pantalla: 13/12/2026 14:35</summary>
    public static string FechaHora(this DateTime utc) =>
        utc.ACostaRica().ToString("dd/MM/yyyy HH:mm");

    public static string FechaHora(this DateTime? utc, string vacio = "—") =>
        utc.HasValue ? utc.Value.FechaHora() : vacio;

    public static DateTime AhoraCR() => DateTime.UtcNow.ACostaRica();
}