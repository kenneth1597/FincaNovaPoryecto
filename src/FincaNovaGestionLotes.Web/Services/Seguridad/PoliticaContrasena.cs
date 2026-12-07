namespace FincaNovaGestionLotes.Web.Services.Seguridad;

/// <summary>Regla única de contraseñas: crear y editar usuario, perfil y recuperación.</summary>
public static class PoliticaContrasena
{
    // BCrypt solo toma en cuenta los primeros 72 bytes.
    public const string Patron = @"^(?=.*[A-ZÁÉÍÓÚÑ])(?=.*[\W_]).{10,72}$";
    public const string Mensaje = "La contraseña debe tener al menos 10 caracteres, una letra mayúscula y un carácter especial.";
    public const string Ayuda = "Mínimo 10 caracteres, con una mayúscula y un carácter especial.";
}
