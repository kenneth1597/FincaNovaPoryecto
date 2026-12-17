using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Seguridad;

namespace FincaNovaGestionLotes.Web.Models;

public class CambiarPasswordInicialViewModel
{
    [Required(ErrorMessage = "La nueva contraseña es obligatoria.")]
    [RegularExpression(PoliticaContrasena.Patron, ErrorMessage = PoliticaContrasena.Mensaje)]
    [DataType(DataType.Password)]
    [Display(Name = "Nueva contraseña")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirma la nueva contraseña.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Las contraseñas no coinciden.")]
    [Display(Name = "Confirmar nueva contraseña")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
