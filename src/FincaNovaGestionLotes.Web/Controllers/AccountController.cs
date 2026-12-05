using BCrypt.Net;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Usuarios;
using FincaNovaGestionLotes.Web.Models;
using FincaNovaGestionLotes.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.ViewSupport;
using FincaNovaGestionLotes.Web.Services.Pagos;

namespace FincaNovaGestionLotes.Web.Controllers;

public class AccountController : Controller
{
    private readonly AppDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IAuditService _audit;
    private readonly PagosTrabajadoresService _pagos;

    public AccountController(AppDbContext context, IEmailService emailService, IAuditService audit, PagosTrabajadoresService pagos)
    {
        _context = context;
        _emailService = emailService;
        _audit = audit;
        _pagos = pagos;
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
            await _audit.RegistrarAsync(AccionAuditoria.IntentoFallido, nameof(Usuario), "",
                $"Intento de inicio de sesión con un correo no registrado o inactivo: {model.Email.Trim()}",
                usuario: model.Email.Trim());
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
            await _audit.RegistrarAsync(AccionAuditoria.IntentoFallido, nameof(Usuario), usuario.Id.ToString(),
                $"Contraseña incorrecta al iniciar sesión ({usuario.IntentosFallidos} de 3)", usuario: usuario.Nombre);

            if (usuario.IntentosFallidos >= 3)
            {
                usuario.Bloqueado = true;
                _context.Usuarios.Update(usuario);
                await _context.SaveChangesAsync();

                await _audit.RegistrarAsync(AccionAuditoria.Inactivar, nameof(Usuario), usuario.Id.ToString(),
                    $"Bloqueo automático de {usuario.Email} por 3 intentos fallidos de inicio de sesión",
                    "Bloqueado: No", "Bloqueado: Sí", usuario: usuario.Nombre);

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

        await _audit.RegistrarAsync(AccionAuditoria.IniciarSesion, nameof(Usuario), usuario.Id.ToString(),
            $"Inicio de sesión de {usuario.Email} ({usuario.Rol})");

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
        usuario.IntentosFallidos = 0;
        usuario.FechaModificacion = DateTime.Now;
        usuario.ModificadoPor = usuario.Nombre;

        var estabaBloqueado = usuario.Bloqueado;
        usuario.Bloqueado = false;

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
            $"Restablecimiento de contraseña de {usuario.Email} por enlace de recuperación",
            estabaBloqueado ? "Bloqueado: Sí" : null,
            "Contraseña: restablecida" + (estabaBloqueado ? "; Bloqueado: No" : ""));

        TempData["SuccessMessage"] = "Tu contraseña ha sido restablecida con éxito. Puedes iniciar sesión.";
        return RedirectToAction("Login");
    }

    #region Logout
    [HttpGet]
    [PermitirSinSesion]
    public async Task<IActionResult> Logout()
    {
        // Se registra antes de limpiar la sesión, para saber quién salió.
        if (HttpContext.Session.GetInt32("UsuarioId") is int id)
            await _audit.RegistrarAsync(AccionAuditoria.CerrarSesion, nameof(Usuario), id.ToString(),
                $"Cierre de sesión de {HttpContext.Session.GetString("UsuarioNombre")}");
        HttpContext.Session.Clear();
        return RedirectToAction("Login", "Account");
    }
    #endregion

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> CambiarRol(int usuarioId, string nuevoRol)
    {
        if (!Roles.EsValido(nuevoRol))
            return BadRequest();

        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario != null && usuario.Rol != nuevoRol)
        {
            var rolAnterior = usuario.Rol;
            usuario.Rol = nuevoRol;
            await _context.SaveChangesAsync();

            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
                $"Cambio de rol de {usuario.Email}", $"Rol: {rolAnterior}", $"Rol: {nuevoRol}");
        }

        return RedirectToAction("Index", "Usuarios");
    }

    #region Mi Perfil

    [HttpGet]
    public async Task<IActionResult> Perfil(DateTime? desde, DateTime? hasta)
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

        model.MisRecolecciones = await MisRecoleccionesAsync(usuario.Id, desde, hasta);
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
            model.MisRecolecciones = await MisRecoleccionesAsync(usuario.Id, null, null);
            return View(model);
        }

        var antes = $"Nombre: {usuario.Nombre}; Correo: {usuario.Email}";

        // Actualizar datos del usuario
        usuario.Nombre = model.NombreCompleto.Trim();
        usuario.Email = emailLimpio;

        if (deseaCambiarPassword && !string.IsNullOrWhiteSpace(model.NewPassword))
        {
            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
        }

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        var despues = $"Nombre: {usuario.Nombre}; Correo: {usuario.Email}" + (deseaCambiarPassword ? "; Contraseña: cambiada" : "");
        if (despues != antes)
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
                $"{usuario.Email} actualizó su propio perfil", antes, despues);

        // Actualizar el nombre en la sesión
        HttpContext.Session.SetString("UsuarioNombre", usuario.Nombre);

        TempData["SuccessMessage"] = "Tu perfil ha sido actualizado correctamente.";
        return RedirectToAction("Perfil");
    }

    /// <summary>
    /// Si la cuenta es de un trabajador (Colaborador ligado al usuario), su historial de
    /// cajuelas día por día; por defecto las últimas dos semanas. Null si no es trabajador.
    /// </summary>
    private async Task<MisRecoleccionesViewModel?> MisRecoleccionesAsync(int usuarioId, DateTime? desde, DateTime? hasta)
    {
        var colaboradorId = await _context.Colaboradores.AsNoTracking()
            .Where(c => c.UsuarioId == usuarioId)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync();
        if (colaboradorId is null) return null;

        var fin = (hasta ?? DateTime.Today).Date;
        var inicio = (desde ?? fin.AddDays(-13)).Date;
        if (inicio > fin) (inicio, fin) = (fin, inicio);

        var lineas = (await _pagos.LineasAsync(inicio, fin, colaboradorId, incluirSinPrecio: true))
            .Where(l => l.Tipo == TipoTrabajoPago.Recoleccion)
            .ToList();

        var vm = new MisRecoleccionesViewModel
        {
            Desde = inicio,
            Hasta = fin,
            MuestraDiasVacios = (fin - inicio).TotalDays <= 62
        };
        var porDia = lineas.GroupBy(l => l.Fecha.Date).ToDictionary(g => g.Key, g => g.ToList());
        if (vm.MuestraDiasVacios)
        {
            for (var dia = fin; dia >= inicio; dia = dia.AddDays(-1))
                vm.Dias.Add((dia, porDia.GetValueOrDefault(dia) ?? new List<LineaPago>()));
        }
        else
        {
            vm.Dias = porDia.OrderByDescending(kv => kv.Key).Select(kv => (kv.Key, kv.Value)).ToList();
        }
        return vm;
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