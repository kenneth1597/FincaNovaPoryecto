using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Models;
using FincaNovaGestionLotes.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Controllers;

public class AccountController : Controller
{
    private readonly AppDbContext _context;
    private readonly IEmailService _emailService;

    public AccountController(AppDbContext context, IEmailService emailService)
    {
        _context = context;
        _emailService = emailService;
    }

    #region Login
    [HttpGet]
    [PermitirSinSesion]
    public IActionResult Login()
    {
        if (HttpContext.Session.GetInt32("UsuarioId") is not null)
            return RedirectToAction("Index", "Home");

        return View();
    }

    [HttpPost]
    [PermitirSinSesion]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == model.Email.ToLower() && u.Activo);

        // 1. Verificar si el usuario existe
        if (usuario == null)
        {
            ModelState.AddModelError(string.Empty, "Credenciales incorrectas.");
            return View(model);
        }

        // 2. Verificar si la cuenta ya está bloqueada por intentos fallidos
        if (usuario.Bloqueado)
        {
            TempData["ErrorMessage"] = "Tu cuenta ha sido bloqueada por superar el límite de intentos fallidos. Por favor, restablece tu contraseña para desbloquearla.";
            return RedirectToAction("ForgotPassword");
        }

        // 3. Validar la contraseña con BCrypt
        if (!BCrypt.Net.BCrypt.Verify(model.Password, usuario.PasswordHash))
        {
            // Incrementar el contador de intentos fallidos
            usuario.IntentosFallidos++;

            if (usuario.IntentosFallidos >= 3)
            {
                usuario.Bloqueado = true;
                _context.Usuarios.Update(usuario);
                await _context.SaveChangesAsync();

                TempData["ErrorMessage"] = "Has superado el límite de 3 intentos fallidos. Tu cuenta ha sido bloqueada; restablece tu contraseña para recuperar el acceso.";
                return RedirectToAction("ForgotPassword");
            }

            _context.Usuarios.Update(usuario);
            await _context.SaveChangesAsync();

            int intentosRestantes = 3 - usuario.IntentosFallidos;
            ModelState.AddModelError(string.Empty, $"Credenciales incorrectas. Te quedan {intentosRestantes} intento(s) antes de bloquear la cuenta.");
            return View(model);
        }

        // 4. Si la contraseña es correcta, reiniciar contador de intentos fallidos
        if (usuario.IntentosFallidos > 0)
        {
            usuario.IntentosFallidos = 0;
            _context.Usuarios.Update(usuario);
            await _context.SaveChangesAsync();
        }


        HttpContext.Session.SetString("UsuarioNombre", usuario.Nombre);
        HttpContext.Session.SetInt32("UsuarioId", usuario.Id);
        HttpContext.Session.SetString("UsuarioRol", usuario.Rol);

        if (usuario.DebeCambiarPassword)
        {
            HttpContext.Session.SetString("DebeCambiarPassword", "1");
            return RedirectToAction(nameof(CambiarPasswordInicial));
        }

        return RedirectToAction("Index", "Home");
    }
    #endregion

    #region Olvidé mi Contraseña
    [HttpGet]
    [PermitirSinSesion]
    public IActionResult ForgotPassword()
    {
        return View();
    }

    [HttpPost]
    [PermitirSinSesion]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Por favor, ingresa un correo electrónico.";
            return View();
        }

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.Trim().ToLower());

        if (usuario == null)
        {
            // Por seguridad, no revelamos si el correo existe o no
            TempData["SuccessMessage"] = "Si el correo existe en nuestro sistema, hemos enviado un enlace de recuperación.";
            return RedirectToAction("Login");
        }

        // 1. Generar token único
        string token = Guid.NewGuid().ToString("N");

        // 2. Definir expiración a 5 minutos a partir de este instante
        usuario.PasswordResetToken = token;
        usuario.PasswordResetTokenExpiration = DateTime.Now.AddMinutes(5);

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();


        // 3. Generar URL Restablecer Contraseña
        var resetLink = Url.Action("ResetPassword", "Account",
            new { token = token, email = usuario.Email },
            protocol: Request.Scheme) ?? string.Empty;

        // 4. Enviar el correo usando SmtpEmailService
        await _emailService.SendPasswordResetEmailAsync(usuario.Email, resetLink);

        TempData["SuccessMessage"] = "Si el correo existe en nuestro sistema, hemos enviado un enlace de recuperación.";
        return RedirectToAction("Login");
    }


    // GET: Token de vencimiento de pasword
    [HttpGet]
    [PermitirSinSesion]


    [HttpGet]
    public IActionResult CambiarPasswordInicial()
    {
        if (HttpContext.Session.GetString("DebeCambiarPassword") != "1")
            return RedirectToAction("Index", "Home");

        return View(new CambiarPasswordInicialViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarPasswordInicial(CambiarPasswordInicialViewModel model)
    {
        var usuarioId = HttpContext.Session.GetInt32("UsuarioId");
        if (usuarioId == null) return RedirectToAction("Login");

        if (HttpContext.Session.GetString("DebeCambiarPassword") != "1")
            return RedirectToAction("Index", "Home");

        var usuario = await _context.Usuarios.FindAsync(usuarioId.Value);
        if (usuario == null) return RedirectToAction("Login");

        if (!ModelState.IsValid) return View(model);

        if (BCrypt.Net.BCrypt.Verify(model.NewPassword, usuario.PasswordHash))
        {
            ModelState.AddModelError(nameof(model.NewPassword),
                "La nueva contraseña debe ser distinta de la temporal.");
            return View(model);
        }

        usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
        usuario.DebeCambiarPassword = false;
        usuario.ModificadoPor = usuario.Nombre;
        await _context.SaveChangesAsync();

        HttpContext.Session.Remove("DebeCambiarPassword");

        TempData["SuccessMessage"] = "Contraseña actualizada. Ya puede usar el sistema.";
        return RedirectToAction("Index", "Home");
    }
    public async Task<IActionResult> ResetPassword(string token, string email)
    {



        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(email))
        {
            TempData["ErrorMessage"] = "El enlace de recuperación no es válido.";
            return RedirectToAction("Login");
        }

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && u.PasswordResetToken == token);

        // Validar si el usuario/token existe y si aún NO ha expirado
        if (usuario == null || usuario.PasswordResetTokenExpiration == null || usuario.PasswordResetTokenExpiration < DateTime.Now)
        {
            TempData["ErrorMessage"] = "El enlace de recuperación ha expirado o ya no es válido. Solicita uno nuevo.";
            return RedirectToAction("Login");
        }

        var model = new ResetPasswordViewModel
        {
            Token = token,
            Email = email
        };

        return View(model);
    }

    [HttpPost]
    [PermitirSinSesion]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == model.Email.ToLower() && u.PasswordResetToken == model.Token);

        // Validar nuevamente la expiración al procesar el formulario
        if (usuario == null || usuario.PasswordResetTokenExpiration == null || usuario.PasswordResetTokenExpiration < DateTime.Now)
        {
            TempData["ErrorMessage"] = "El plazo de 5 minutos ha expirado. Por favor solicita un nuevo enlace.";
            return RedirectToAction("Login");
        }

        // Actualizar contraseña hash (usando BCrypt)
        usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);

        // Invalidate/Limpiar el token para que no se vuelva a usar
        usuario.PasswordResetToken = null;
        usuario.PasswordResetTokenExpiration = null;
        usuario.Bloqueado = false;
        usuario.IntentosFallidos = 0;
        usuario.FechaModificacion = DateTime.Now;
        usuario.ModificadoPor = usuario.Nombre;

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        TempData["SuccessMessage"] = "Tu contraseña ha sido restablecida con éxito. Puedes iniciar sesión.";
        return RedirectToAction("Login");
    }

    #region Logout
    [HttpGet]
    [PermitirSinSesion]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Login", "Account");
    }
    #endregion

    [HttpPost]
    public async Task<IActionResult> CambiarRol(int usuarioId, string nuevoRol)
    {
        var rolActual = HttpContext.Session.GetString("UsuarioRol");
        if (rolActual != "Administrador" && rolActual != "Dueño")
        {
            return Forbid();
        }

        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario != null)
        {
            usuario.Rol = nuevoRol;
            await _context.SaveChangesAsync();
        }

        return RedirectToAction("Index", "Usuarios");
    }

    #region Mi Perfil

    [HttpGet]
    public async Task<IActionResult> Perfil()
    {
        // Obtener el ID del usuario desde la Sesión
        var usuarioId = HttpContext.Session.GetInt32("UsuarioId");
        if (usuarioId == null)
        {
            return RedirectToAction("Login");
        }

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Id == usuarioId.Value);

        if (usuario == null)
        {
            return NotFound();
        }

        var model = new PerfilViewModel
        {
            Id = usuario.Id,
            NombreCompleto = usuario.Nombre, // Se asigna la propiedad Nombre
            Email = usuario.Email,
            RolNombre = string.IsNullOrEmpty(usuario.Rol) ? "Sin Rol" : usuario.Rol
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Perfil(PerfilViewModel model)
    {
        var usuarioId = HttpContext.Session.GetInt32("UsuarioId");
        if (usuarioId == null || usuarioId.Value != model.Id)
        {
            return RedirectToAction("Login");
        }

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Id == usuarioId.Value);

        if (usuario == null)
        {
            return NotFound();
        }

        model.RolNombre = string.IsNullOrEmpty(usuario.Rol) ? "Sin Rol" : usuario.Rol;

        var emailLimpio = model.Email.Trim().ToLower();
        bool emailExistente = await _context.Usuarios
            .AnyAsync(u => u.Email.ToLower() == emailLimpio && u.Id != usuarioId.Value);

        if (emailExistente)
        {
            ModelState.AddModelError("Email", "El correo ingresado ya pertenece a otra cuenta.");
        }

        bool deseaCambiarPassword = !string.IsNullOrWhiteSpace(model.NewPassword);

        if (deseaCambiarPassword)
        {
            if (string.IsNullOrWhiteSpace(model.CurrentPassword))
            {
                ModelState.AddModelError("CurrentPassword", "Debe ingresar su contraseña actual para autorizar el cambio.");
            }
            else if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, usuario.PasswordHash))
            {
                ModelState.AddModelError("CurrentPassword", "La contraseña actual es incorrecta.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Actualizar datos del usuario
        usuario.Nombre = model.NombreCompleto.Trim();
        usuario.Email = emailLimpio;

        if (deseaCambiarPassword && !string.IsNullOrWhiteSpace(model.NewPassword))
        {
            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
        }

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        // Actualizar el nombre en la sesión
        HttpContext.Session.SetString("UsuarioNombre", usuario.Nombre);

        TempData["SuccessMessage"] = "Tu perfil ha sido actualizado correctamente.";
        return RedirectToAction("Perfil");
    }

    #endregion
    [HttpGet]
    [PermitirSinSesion]
    public IActionResult AccessDenied()
    {
        return View();
    }
    #endregion
}