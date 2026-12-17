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
using FincaNovaGestionLotes.Web.Services.Seguridad;
using Microsoft.AspNetCore.RateLimiting;

namespace FincaNovaGestionLotes.Web.Controllers;

public class AccountController : Controller
{
    private readonly AppDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IAuditService _audit;
    private readonly PagosTrabajadoresService _pagos;
    private readonly IConfiguration _config;
    private readonly ILogger<AccountController> _logger;
    private readonly IntentosContrasena _intentos;

    // El mismo texto exista o no la cuenta, y esté o no bloqueada: así nadie averigua qué correos están registrados.
    private static readonly string MensajeAccesoFallido =
        $"Correo o contraseña incorrectos. Después de {IntentosContrasena.Maximo} intentos fallidos, la cuenta se bloquea {IntentosContrasena.Minutos} minutos; " +
        "si no recuerdas la contraseña, puedes restablecerla.";

    // Se compara contra este hash cuando la cuenta no existe, para que la respuesta tarde lo mismo.
    private static readonly string HashFicticio = BCrypt.Net.BCrypt.HashPassword(SesionUsuario.NuevoToken());

    public AccountController(AppDbContext context, IEmailService emailService, IAuditService audit, PagosTrabajadoresService pagos,
        IConfiguration config, ILogger<AccountController> logger, IntentosContrasena intentos)
    {
        _intentos = intentos;
        _config = config;
        _logger = logger;
        _context = context;
        _emailService = emailService;
        _audit = audit;
        _pagos = pagos;
    }

    #region Login
    [HttpGet]
    [PermitirSinSesion]
    public IActionResult Login(bool espera = false)
    {
        if (HttpContext.Session.GetInt32("UsuarioId") is not null)
            return RedirectToAction("Index", "Home");

        // Llega aquí quien superó el límite de intentos por minuto (Program.cs).
        if (espera)
            ModelState.AddModelError(string.Empty, "Hiciste demasiados intentos seguidos. Espera unos minutos y vuelve a probar.");

        return View();
    }

    [HttpPost]
    [PermitirSinSesion]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == model.Email.ToLower() && u.Activo);

        // 1. Verificar si el usuario existe
        if (usuario == null)
        {
            BCrypt.Net.BCrypt.Verify(model.Password, HashFicticio);
            await _audit.RegistrarAsync(AccionAuditoria.IntentoFallido, nameof(Usuario), "",
                $"Intento de inicio de sesión con un correo no registrado o inactivo: {model.Email.Trim()}",
                usuario: model.Email.Trim());
            return AccesoFallido(model);
        }

        // 2. Bloqueo temporal por intentos fallidos desde este mismo origen: se levanta solo al cumplirse el plazo
        var origen = IntentosContrasena.OrigenDe(HttpContext);
        if (_intentos.Apartar(usuario.Id, origen) is not { } intento)
        {
            BCrypt.Net.BCrypt.Verify(model.Password, HashFicticio);
            return AccesoFallido(model);
        }

        // 3. Validar la contraseña con BCrypt
        if (!BCrypt.Net.BCrypt.Verify(model.Password, usuario.PasswordHash))
        {
            await RegistrarFalloAsync(usuario, intento, "al iniciar sesión", usuario.Nombre);
            return AccesoFallido(model);
        }

        // 4. Si la contraseña es correcta, reiniciar contador de intentos fallidos
        _intentos.Acerto(usuario.Id, origen);

        SesionUsuario.Iniciar(HttpContext, usuario);

        await _audit.RegistrarAsync(AccionAuditoria.IniciarSesion, nameof(Usuario), usuario.Id.ToString(),
            $"Inicio de sesión de {usuario.Email} ({usuario.Rol})");

        return usuario.DebeCambiarPassword
            ? RedirectToAction(nameof(CambiarPasswordInicial))
            : RedirectToAction("Index", "Home");
    }

    private async Task RegistrarFalloAsync(Usuario usuario, int intento, string donde, string? nombre = null)
    {
        await _audit.RegistrarAsync(AccionAuditoria.IntentoFallido, nameof(Usuario), usuario.Id.ToString(),
            $"Contraseña incorrecta {donde} ({intento} de {IntentosContrasena.Maximo})", usuario: nombre);
        if (intento >= IntentosContrasena.Maximo)
            await _audit.RegistrarAsync(AccionAuditoria.Inactivar, nameof(Usuario), usuario.Id.ToString(),
                $"Bloqueo automático de {usuario.Email} por {IntentosContrasena.Maximo} intentos fallidos {donde}, solo desde donde se hicieron",
                "Bloqueado: No", $"Bloqueado: hasta {DateTime.Now.AddMinutes(IntentosContrasena.Minutos):dd/MM/yyyy HH:mm}", usuario: nombre);
    }

    private ViewResult AccesoFallido(LoginViewModel model)
    {
        ModelState.AddModelError(string.Empty, MensajeAccesoFallido);
        return View("Login", model);
    }
    #endregion

    #region Contraseña temporal
    // Quien entra con una contraseña temporal llega aquí desde cualquier página (RequiereSesionFilter).
    [HttpGet]
    public async Task<IActionResult> CambiarPasswordInicial()
    {
        var usuario = await _context.Usuarios.FindAsync(HttpContext.Session.GetInt32("UsuarioId"));
        if (usuario is not { DebeCambiarPassword: true }) return RedirectToAction("Index", "Home");
        return View(new CambiarPasswordInicialViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarPasswordInicial(CambiarPasswordInicialViewModel model)
    {
        var usuario = await _context.Usuarios.FindAsync(HttpContext.Session.GetInt32("UsuarioId"));
        if (usuario is not { DebeCambiarPassword: true }) return RedirectToAction("Index", "Home");

        if (ModelState.IsValid && BCrypt.Net.BCrypt.Verify(model.NewPassword, usuario.PasswordHash))
            ModelState.AddModelError(nameof(model.NewPassword), "Usa una contraseña distinta de la temporal.");
        if (!ModelState.IsValid) return View(model);

        usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
        usuario.DebeCambiarPassword = false;
        usuario.PasswordResetToken = null;
        usuario.PasswordResetTokenExpiration = null;
        usuario.ModificadoPor = usuario.Nombre;
        await _context.SaveChangesAsync();
        SesionUsuario.RenovarSello(HttpContext, usuario.PasswordHash);

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
            $"{usuario.Email} cambió su contraseña temporal", "Contraseña: temporal", "Contraseña: cambiada");

        return RedirectToAction("Index", "Home");
    }
    #endregion

    #region Olvidé mi Contraseña
    private const int MinutosEnlace = 5;

    // En producción el enlace siempre usa el dominio configurado (App:UrlBase), nunca el que mandó el navegador.
    private string EnlaceRecuperacion(string token, string email)
    {
        var valores = new { token, email };
        var urlBase = _config["App:UrlBase"]?.TrimEnd('/');
        return string.IsNullOrWhiteSpace(urlBase)
            ? Url.Action("ResetPassword", "Account", valores, Request.Scheme)!
            : urlBase + Url.Action("ResetPassword", "Account", valores);
    }

    // El correo tarda varios segundos: se envía aparte para que la respuesta demore igual en todos los casos.
    private void EnviarEnSegundoPlano(Func<IEmailService, Task> enviar)
    {
        var correo = _emailService;
        var logger = _logger;
        _ = Task.Run(async () =>
        {
            try { await enviar(correo); }
            catch (Exception ex) { logger.LogError(ex, "No se pudo enviar el correo."); }
        });
    }

    [HttpGet]
    [PermitirSinSesion]
    public IActionResult ForgotPassword()
    {
        return View();
    }

    [HttpPost]
    [PermitirSinSesion]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("recuperacion")]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Por favor, ingresa un correo electrónico.";
            return View();
        }

        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.Trim().ToLower() && u.Activo);

        // Con un enlace enviado hace menos de 2 minutos no se manda otro, para no llenarle el correo a nadie.
        var reciente = usuario?.PasswordResetTokenExpiration > DateTime.Now.AddMinutes(MinutosEnlace - 2);

        // La respuesta es la misma exista o no la cuenta: no revelamos qué correos están registrados.
        if (usuario != null && !reciente)
        {
            // En la base solo queda la huella del token; el token va únicamente en el correo.
            var token = SesionUsuario.NuevoToken();
            usuario.PasswordResetToken = SesionUsuario.Huella(token);
            usuario.PasswordResetTokenExpiration = DateTime.Now.AddMinutes(MinutosEnlace);
            await _context.SaveChangesAsync();

            var (destino, enlace) = (usuario.Email, EnlaceRecuperacion(token, usuario.Email));
            EnviarEnSegundoPlano(correo => correo.SendPasswordResetEmailAsync(destino, enlace));
        }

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

        var huella = SesionUsuario.Huella(token);
        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && u.PasswordResetToken == huella && u.Activo);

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
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var huella = SesionUsuario.Huella(model.Token);
        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == model.Email.ToLower() && u.PasswordResetToken == huella && u.Activo);

        // Validar nuevamente la expiración al procesar el formulario
        if (usuario == null || usuario.PasswordResetTokenExpiration == null || usuario.PasswordResetTokenExpiration < DateTime.Now)
        {
            TempData["ErrorMessage"] = "El plazo de 5 minutos ha expirado. Por favor solicita un nuevo enlace.";
            return RedirectToAction("Login");
        }

        // Actualizar contraseña hash (usando BCrypt)
        usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
        usuario.DebeCambiarPassword = false;

        // Invalidate/Limpiar el token para que no se vuelva a usar
        usuario.PasswordResetToken = null;
        usuario.PasswordResetTokenExpiration = null;
        usuario.ModificadoPor = usuario.Nombre;

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();
        var estabaBloqueado = _intentos.Limpiar(usuario.Id);

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
            $"Restablecimiento de contraseña de {usuario.Email} por enlace de recuperación",
            estabaBloqueado ? "Bloqueado: Sí" : null,
            "Contraseña: restablecida" + (estabaBloqueado ? "; Bloqueado: No" : ""));

        TempData["SuccessMessage"] = "Tu contraseña ha sido restablecida con éxito. Puedes iniciar sesión.";
        return RedirectToAction("Login");
    }

    #region Logout
    [HttpPost]
    [ValidateAntiForgeryToken]
    [PermitirSinSesion]
    public async Task<IActionResult> Logout()
    {
        // Se registra antes de limpiar la sesión, para saber quién salió.
        if (HttpContext.Session.GetInt32("UsuarioId") is int id)
            await _audit.RegistrarAsync(AccionAuditoria.CerrarSesion, nameof(Usuario), id.ToString(),
                $"Cierre de sesión de {HttpContext.Session.GetString("UsuarioNombre")}");
        SesionUsuario.Cerrar(HttpContext);
        return RedirectToAction("Login", "Account");
    }
    #endregion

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

        var emailLimpio = (model.Email ?? "").Trim().ToLower();
        bool emailExistente = await _context.Usuarios
            .AnyAsync(u => u.Email.ToLower() == emailLimpio && u.Id != usuarioId.Value);

        if (emailExistente)
        {
            ModelState.AddModelError("Email", "El correo ingresado ya pertenece a otra cuenta.");
        }

        bool deseaCambiarPassword = !string.IsNullOrWhiteSpace(model.NewPassword);

        bool cambiaEmail = emailLimpio != usuario.Email.ToLower();

        // Cambiar el correo permite recuperar la cuenta con él: se pide la contraseña igual que para cambiar la contraseña.
        if (deseaCambiarPassword || cambiaEmail)
        {
            if (string.IsNullOrWhiteSpace(model.CurrentPassword))
            {
                ModelState.AddModelError("CurrentPassword", "Escribe tu contraseña actual para autorizar el cambio.");
            }
            else if (_intentos.Apartar(usuario.Id, IntentosContrasena.Perfil) is not { } intento)
            {
                ModelState.AddModelError("CurrentPassword",
                    $"Fallaste la contraseña {IntentosContrasena.Maximo} veces. Espera {IntentosContrasena.Minutos} minutos y vuelve a probar.");
            }
            else if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, usuario.PasswordHash))
            {
                await RegistrarFalloAsync(usuario, intento, "en Mi perfil");
                ModelState.AddModelError("CurrentPassword", "La contraseña actual es incorrecta.");
            }
            else
            {
                _intentos.Acerto(usuario.Id, IntentosContrasena.Perfil);
            }
        }

        if (!ModelState.IsValid)
            return View(model);

        var antes = $"Nombre: {usuario.Nombre}; Correo: {usuario.Email}";
        var correoAnterior = usuario.Email;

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

        // Las demás sesiones abiertas con la contraseña anterior se cierran; esta sigue.
        if (deseaCambiarPassword)
            SesionUsuario.RenovarSello(HttpContext, usuario.PasswordHash);

        if (cambiaEmail)
            EnviarEnSegundoPlano(correo => correo.SendEmailChangedNoticeAsync(correoAnterior));

        // Actualizar el nombre en la sesión
        HttpContext.Session.SetString("UsuarioNombre", usuario.Nombre);

        TempData["SuccessMessage"] = "Tu perfil ha sido actualizado correctamente.";
        return RedirectToAction("Perfil");
    }

    // Cada persona ve solo lo suyo: el colaborador sale de la sesión, nunca de la dirección.
    [HttpGet]
    [RequiereRol(Roles.Trabajador, Roles.Capataz)]
    public async Task<IActionResult> MisRecolecciones(DateTime? desde, DateTime? hasta)
    {
        if (HttpContext.Session.GetInt32("UsuarioId") is not { } usuarioId)
            return RedirectToAction("Login");

        return View(await MisRecoleccionesAsync(usuarioId, desde, hasta));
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
        if (vm.MuestraDiasVacios && porDia.Count > 0)
        {
            // Los días sin recolección solo se listan entre el primero y el último que recolectó.
            var primero = porDia.Keys.Min();
            for (var dia = porDia.Keys.Max(); dia >= primero; dia = dia.AddDays(-1))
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