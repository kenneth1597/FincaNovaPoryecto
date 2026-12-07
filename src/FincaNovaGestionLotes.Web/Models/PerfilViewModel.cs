using FincaNovaGestionLotes.Web.ViewSupport;
using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Services.Seguridad;

namespace FincaNovaGestionLotes.Web.Models
{
    public class PerfilViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "El nombre completo es obligatorio.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        [RegularExpression(Validaciones.Titulo, ErrorMessage = Validaciones.TituloMsg)]
        [Display(Name = "Nombre Completo")]
        public string NombreCompleto { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [StringLength(150, ErrorMessage = "El correo no puede superar los 150 caracteres.")]
        [RegularExpression(Validaciones.Correo, ErrorMessage = Validaciones.CorreoMsg)]
        [Display(Name = "Correo Electrónico")]
        public string Email { get; set; } = string.Empty;

        public string RolNombre { get; set; } = string.Empty;

        /// <summary>Solo para usuarios ligados a un trabajador: sus cajuelas recolectadas.</summary>
        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public MisRecoleccionesViewModel? MisRecolecciones { get; set; }

        // Campos opcionales para cambio de contraseña desde el perfil
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña Actual")]
        public string? CurrentPassword { get; set; }

        [RegularExpression(PoliticaContrasena.Patron, ErrorMessage = PoliticaContrasena.Mensaje)]
        [DataType(DataType.Password)]
        [Display(Name = "Nueva Contraseña")]
        public string? NewPassword { get; set; }

        [DataType(DataType.Password)]
        [Compare("NewPassword", ErrorMessage = "Las contraseñas no coinciden.")]
        [Display(Name = "Confirmar Nueva Contraseña")]
        public string? ConfirmPassword { get; set; }




    }
}