using System.Security.Cryptography;

namespace FincaNovaGestionLotes.Web.Services.Seguridad;

/// <summary>
/// Contraseña para cuentas nuevas o restablecidas: la genera el sistema y la persona
/// tiene que cambiarla al entrar. Cumple <see cref="PoliticaContrasena"/>.
/// </summary>
public static class PasswordTemporal
{
    // Sin caracteres que se confunden (0/O, 1/l/I), para poder copiarla o dictarla sin errores.
    private const string Mayusculas = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Minusculas = "abcdefghijkmnopqrstuvwxyz";
    private const string Digitos = "23456789";
    private const string Simbolos = "!@#$%*?";

    public static string Generar(int longitud = 12)
    {
        var letras = new List<char> { Una(Mayusculas), Una(Minusculas), Una(Digitos), Una(Simbolos) };
        while (letras.Count < longitud) letras.Add(Una(Mayusculas + Minusculas + Digitos + Simbolos));

        var mezcla = letras.ToArray();
        RandomNumberGenerator.Shuffle<char>(mezcla);
        return new string(mezcla);
    }

    private static char Una(string opciones) => opciones[RandomNumberGenerator.GetInt32(opciones.Length)];
}
