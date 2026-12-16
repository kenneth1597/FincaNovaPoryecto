using System.Security.Cryptography;

namespace FincaNovaGestionLotes.Web.ViewSupport;

public static class PasswordTemporal
{
    // Sin caracteres confusos (0/O, 1/l/I) para que se pueda dictar o copiar sin errores.
    private const string Mayus = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Minus = "abcdefghijkmnopqrstuvwxyz";
    private const string Digitos = "23456789";
    private const string Simbolos = "!@#$%*?";

    public static string Generar(int longitud = 12)
    {
        var todos = Mayus + Minus + Digitos + Simbolos;
        var chars = new List<char> { Tomar(Mayus), Tomar(Minus), Tomar(Digitos), Tomar(Simbolos) };
        while (chars.Count < longitud) chars.Add(Tomar(todos));

        for (int i = chars.Count - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }

    private static char Tomar(string s) => s[RandomNumberGenerator.GetInt32(s.Length)];
}