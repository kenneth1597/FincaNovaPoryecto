using System.Net.Sockets;

namespace FincaNovaGestionLotes.Web.Services.Seguridad;

/// <summary>
/// Cuenta los intentos de contraseña de cada cuenta según desde dónde se hacen. Al tercer fallo se bloquea
/// solo ese origen: quien falla a propósito con el correo de otra persona no la deja sin entrar.
/// Se guarda en memoria (la app corre en un solo servidor) y se vacía al reiniciar.
/// </summary>
public class IntentosContrasena
{
    public const int Maximo = 3;
    public const int Minutos = 15;

    /// <summary>Origen de los intentos hechos en «Mi perfil», con la sesión ya abierta.</summary>
    public const string Perfil = "perfil";

    // Tope sumando todos los orígenes, por si alguien prueba desde muchas redes a la vez.
    private const int MaximoPorCuenta = 30;
    private const string Todos = "*";

    private readonly object _candado = new();
    private readonly Dictionary<(int UsuarioId, string Origen), (int Intentos, DateTime Vence)> _intentos = new();

    /// <summary>
    /// Aparta un intento antes de comparar la contraseña, para que varios a la vez no pasen del máximo.
    /// Devuelve qué número de intento es, o null si ese origen está bloqueado.
    /// </summary>
    public int? Apartar(int usuarioId, string origen)
    {
        lock (_candado)
        {
            var ahora = DateTime.UtcNow;
            if (_intentos.Count > 1000)
                foreach (var vencido in _intentos.Where(i => i.Value.Vence <= ahora).Select(i => i.Key).ToList())
                    _intentos.Remove(vencido);

            var propios = Vigentes((usuarioId, origen), ahora);
            var total = Vigentes((usuarioId, Todos), ahora);
            if (propios >= Maximo || total >= MaximoPorCuenta) return null;

            var vence = ahora.AddMinutes(Minutos);
            _intentos[(usuarioId, origen)] = (propios + 1, vence);
            _intentos[(usuarioId, Todos)] = (total + 1, vence);
            return propios + 1;
        }
    }

    /// <summary>La contraseña era correcta: ese origen empieza de nuevo.</summary>
    public void Acerto(int usuarioId, string origen)
    {
        lock (_candado)
        {
            _intentos.Remove((usuarioId, origen));
            if (_intentos.TryGetValue((usuarioId, Todos), out var total))
                _intentos[(usuarioId, Todos)] = (Math.Max(0, total.Intentos - 1), total.Vence);
        }
    }

    /// <summary>Quita todos los bloqueos de la cuenta (al restablecer la contraseña). Indica si había alguno.</summary>
    public bool Limpiar(int usuarioId)
    {
        lock (_candado)
        {
            var ahora = DateTime.UtcNow;
            var claves = _intentos.Keys.Where(k => k.UsuarioId == usuarioId).ToList();
            var bloqueada = claves.Any(k => Vigentes(k, ahora) >= (k.Origen == Todos ? MaximoPorCuenta : Maximo));
            foreach (var clave in claves) _intentos.Remove(clave);
            return bloqueada;
        }
    }

    private int Vigentes((int, string) clave, DateTime ahora) =>
        _intentos.TryGetValue(clave, out var i) && i.Vence > ahora ? i.Intentos : 0;

    /// <summary>La IP del visitante. En IPv6 cada conexión recibe millones de direcciones: se toma la red (/64).</summary>
    public static string OrigenDe(HttpContext http)
    {
        var ip = http.Connection.RemoteIpAddress;
        if (ip is null) return "?";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(ip.GetAddressBytes(), 0, 8)
            : ip.ToString();
    }
}
