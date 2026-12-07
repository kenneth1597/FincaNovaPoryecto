using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Seguridad;

namespace FincaNovaGestionLotes.Web.Models;

public class ResetPasswordViewModel
{
    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La nueva contraseña es obligatoria.")]
    [RegularExpression(PoliticaContrasena.Patron, ErrorMessage = PoliticaContrasena.Mensaje)]
    [DataType(DataType.Password)]
    [Display(Name = "Nueva Contraseña")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirma la nueva contraseña.")]
    [DataType(DataType.Password)]
    [Compare("NewPassword", ErrorMessage = "Las contraseñas no coinciden.")]
    [Display(Name = "Confirmar Nueva Contraseña")]
    public string ConfirmPassword { get; set; } = string.Empty;
}