using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Seguridad;
using FincaNovaGestionLotes.Web.ViewSupport;


namespace FincaNovaGestionLotes.Web.Models;

public class UsuarioCreateViewModel
{
    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
    [RegularExpression(Validaciones.Titulo, ErrorMessage = Validaciones.TituloMsg)]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo es obligatorio.")]
    [StringLength(150, ErrorMessage = "El correo no puede superar los 150 caracteres.")]
    [RegularExpression(Validaciones.Correo, ErrorMessage = Validaciones.CorreoMsg)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [RegularExpression(PoliticaContrasena.Patron, ErrorMessage = PoliticaContrasena.Mensaje)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Selecciona un rol.")]
    public string Rol { get; set; } = "Trabajador";

    public bool Activo { get; set; } = true;
}

public class UsuarioEditViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio.")]
    [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
    [RegularExpression(Validaciones.Titulo, ErrorMessage = Validaciones.TituloMsg)]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo es obligatorio.")]
    [StringLength(150, ErrorMessage = "El correo no puede superar los 150 caracteres.")]
    [RegularExpression(Validaciones.Correo, ErrorMessage = Validaciones.CorreoMsg)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Selecciona un rol.")]
    public string Rol { get; set; } = string.Empty;

    public bool Activo { get; set; }

    [RegularExpression(PoliticaContrasena.Patron, ErrorMessage = PoliticaContrasena.Mensaje)]
    [Display(Name = "Nueva contraseña (opcional)")]
    public string? NewPassword { get; set; }
}