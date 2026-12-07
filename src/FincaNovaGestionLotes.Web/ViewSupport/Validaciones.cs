namespace FincaNovaGestionLotes.Web.ViewSupport;

public static class Validaciones
{
    public const string Codigo = @"^[A-Za-z0-9\-_]{1,30}$";
    public const string CodigoMsg = "El código solo admite letras, números, guion y guion bajo (sin espacios).";

    /// <summary>Letras (con acentos/ñ), números, espacios y . ' - . Ej. "Villa Sarchí", "V14".</summary>
    public const string Texto = @"^\s*[A-Za-zÀ-ÿ0-9][A-Za-zÀ-ÿ0-9 .'-]*\s*$";
    public const string TextoMsg = "Usa solo letras, números, espacios y . ' - (debe empezar con letra o número).";

    /// <summary>Nombres de cosechas, fincas e insumos: cualquier texto que lleve al menos una letra o número y no tenga &lt; ni &gt;.</summary>
    public const string Titulo = @"^[^<>]*[A-Za-zÀ-ÿ0-9][^<>]*$";
    public const string TituloMsg = "Escribe un nombre con letras o números (sin los símbolos < y >).";

    public const string NombrePersona = @"^\s*[A-Za-zÀ-ÿ][A-Za-zÀ-ÿ .'-]*\s*$";
    public const string NombrePersonaMsg = "El nombre solo admite letras (con tildes y ñ), espacios y . ' - (sin números ni símbolos).";

    /// <summary>Correo con dominio completo: rechaza «a@b».</summary>
    public const string Correo = @"^[^@\s<>]+@[^@\s<>.]+(\.[^@\s<>.]+)+$";
    public const string CorreoMsg = "Escribe el correo completo, por ejemplo nombre@correo.com.";

    public const string Telefono = @"^(?=(?:\D*\d){8})[0-9\-\+ ]{8,30}$";
    public const string TelefonoMsg = "El teléfono debe tener al menos 8 dígitos y solo admite números, espacios, + y guion.";

    public const string LongitudMsg = "{0} no puede superar {1} caracteres.";

    public const string CuartoDeHoraMsg = "Registra las horas de 0,25 en 0,25 (por ejemplo 3,25 o 3,5).";

    /// <summary>Las horas se registran por cuartos de hora.</summary>
    public static bool EsCuartoDeHora(decimal horas) => horas * 4 % 1 == 0;

    /// <summary>Intercalación para búsquedas: «nunez» encuentra «Núñez».</summary>
    public const string SinTildes = "Latin1_General_CI_AI";

    /// <summary>Para anular un gasto o una venta hay que decir por qué.</summary>
    public static string? ErrorMotivoAnulacion(string? motivo) =>
        string.IsNullOrWhiteSpace(motivo) ? "No se anuló: escribe el motivo de la anulación."
        : motivo.Length > 500 ? "No se anuló: el motivo no puede pasar de 500 caracteres."
        : null;

    public static readonly DateTime FechaMinima = new(2000, 1, 1);
}
