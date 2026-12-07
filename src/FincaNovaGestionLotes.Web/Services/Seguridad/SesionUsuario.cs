using System.Security.Cryptography;
using System.Text;
using FincaNovaGestionLotes.Web.Domain.Usuarios;

namespace FincaNovaGestionLotes.Web.Services.Seguridad;

/// <summary>
/// Datos de la sesión del usuario. La sesión queda ligada a dos cosas:
/// la contraseña vigente (si cambia, las sesiones abiertas dejan de servir) y una cookie
/// que se genera al entrar (una sesión anterior al inicio de sesión no sirve).
/// </summary>
public static class SesionUsuario
{
    private const string CookieAcceso = "FincaNova.Acceso";

    public static void Iniciar(HttpContext http, Usuario usuario)
    {
        http.Session.Clear();
        http.Session.SetInt32("UsuarioId", usuario.Id);
        http.Session.SetString("UsuarioNombre", usuario.Nombre);
        http.Session.SetString("UsuarioRol", usuario.Rol);
        http.Session.SetString("UsuarioSello", Huella(usuario.PasswordHash));

        var acceso = NuevoToken();
        http.Session.SetString("UsuarioAcceso", acceso);
        http.Response.Cookies.Append(CookieAcceso, acceso, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true
        });
    }

    public static void Cerrar(HttpContext http)
    {
        http.Session.Clear();
        http.Response.Cookies.Delete(CookieAcceso);
    }

    /// <summary>Después de cambiar la propia contraseña: esta sesión sigue, las demás se cierran.</summary>
    public static void RenovarSello(HttpContext http, string passwordHash) =>
        http.Session.SetString("UsuarioSello", Huella(passwordHash));

    public static bool EsValida(HttpContext http, string passwordHash) =>
        Iguales(http.Session.GetString("UsuarioSello"), Huella(passwordHash))
        && Iguales(http.Session.GetString("UsuarioAcceso"), http.Request.Cookies[CookieAcceso]);

    /// <summary>Texto aleatorio que no se puede adivinar (64 caracteres).</summary>
    public static string NuevoToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256 de un texto; es lo que se guarda en la base en lugar del token.</summary>
    public static string Huella(string texto) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    private static bool Iguales(string? a, string? b) =>
        a is not null && b is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
