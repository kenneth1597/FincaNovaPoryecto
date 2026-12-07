namespace FincaNovaGestionLotes.Web.Services.Seguridad;

/// <summary>
/// Cabeceras que le dicen al navegador qué puede cargar la página. Los scripts escritos en las
/// vistas llevan un código distinto en cada respuesta (nonce, lo agrega ScriptNonceTagHelper);
/// uno inyectado no lo tiene y el navegador no lo ejecuta.
/// </summary>
public static class CabecerasSeguridad
{
    private const string Clave = "CspNonce";

    public static string Nonce(HttpContext http) => (string)(http.Items[Clave] ??= SesionUsuario.NuevoToken());

    public static IApplicationBuilder UseCabecerasSeguridad(this IApplicationBuilder app, bool desarrollo) =>
        app.Use(async (http, next) =>
        {
            http.Response.OnStarting(() =>
            {
                var h = http.Response.Headers;
                h["X-Content-Type-Options"] = "nosniff";
                h["X-Frame-Options"] = "SAMEORIGIN";
                h["Referrer-Policy"] = "same-origin";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
                h["Content-Security-Policy"] =
                    "default-src 'self'; " +
                    $"script-src 'self' 'nonce-{Nonce(http)}'; " +
                    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
                    "font-src 'self' https://fonts.gstatic.com; " +
                    "img-src 'self' data:; " +
                    // En desarrollo, Visual Studio recarga la página por websocket.
                    $"connect-src 'self'{(desarrollo ? " ws: wss: http://localhost:*" : "")}; " +
                    "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";
                return Task.CompletedTask;
            });
            await next();
        });
}
