using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Usuarios;
using FincaNovaGestionLotes.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Seguridad;

namespace FincaNovaGestionLotes.Web.Controllers;

[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class UsuariosController(AppDbContext context, IAuditService audit) : Controller
{
    private readonly AppDbContext _context = context;
    private readonly IAuditService _audit = audit;

    // Resumen de los datos de acceso de un usuario, para el antes/después de la bitácora (sin contraseñas).
    private static string Acceso(Usuario u) => $"Nombre: {u.Nombre}; Correo: {u.Email}; Rol: {u.Rol}; Activo: {(u.Activo ? "Sí" : "No")}";

    // Las cuentas de Dueño solo las maneja otro Dueño. Si todavía no hay ninguno activo,
    // un administrador puede crear el primero.
    private async Task<bool> PuedeManejarDuenosAsync() =>
        HttpContext.Session.GetString("UsuarioRol") == Roles.Duenio ||
        !await _context.Usuarios.AnyAsync(u => u.Rol == Roles.Duenio && u.Activo);

    private bool EsMiCuenta(int id) => id == HttpContext.Session.GetInt32("UsuarioId");

    private RedirectToActionResult AvisoSoloDueno()
    {
        TempData["ErrorMessage"] = "Solo un usuario con rol Dueño puede cambiar la cuenta de otro Dueño.";
        return RedirectToAction(nameof(Index));
    }

    // Método auxiliar para proteger que solo Administrador o Dueño entren
    private bool EsAdminODueno()
    {
        var rol = HttpContext.Session.GetString("UsuarioRol");
        return string.Equals(rol, "Administrador", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(rol, "Dueño", StringComparison.OrdinalIgnoreCase);
    }

    // GET: /Usuarios
    public async Task<IActionResult> Index(int pagina = 1)
    {
        var rolActual = HttpContext.Session.GetString("UsuarioRol");

        if (rolActual != "Administrador" && rolActual != "Dueño")
        {
            return RedirectToAction("AccessDenied", "Account");
        }

        var (usuarios, paginacion) = await _context.Usuarios
            .OrderBy(u => u.Nombre)
            .PaginarAsync(pagina);

        ViewBag.Paginacion = paginacion;
        ViewBag.PuedeManejarDuenos = await PuedeManejarDuenosAsync();
        return View(usuarios);
    }

    // GET: /Usuarios/Create
    public async Task<IActionResult> Create()
    {
        if (!EsAdminODueno()) return Forbid();

        ViewBag.PuedeManejarDuenos = await PuedeManejarDuenosAsync();
        return View(new UsuarioCreateViewModel());
    }

    // POST: /Usuarios/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UsuarioCreateViewModel model)
    {
        if (!EsAdminODueno()) return Forbid();

        var puedeDuenos = await PuedeManejarDuenosAsync();
        ViewBag.PuedeManejarDuenos = puedeDuenos;
        if (!Roles.EsValido(model.Rol)) ModelState.AddModelError(nameof(model.Rol), "Selecciona un rol válido.");
        else if (model.Rol == Roles.Duenio && !puedeDuenos) ModelState.AddModelError(nameof(model.Rol), "Solo un Dueño puede dar el rol Dueño.");

        if (!ModelState.IsValid) return View(model);

        var existeEmail = await _context.Usuarios
            .AnyAsync(u => u.Email.ToLower() == model.Email.ToLower());

        if (existeEmail)
        {
            ModelState.AddModelError("Email", "El correo ya está registrado en el sistema.");
            return View(model);
        }

        var usuarioActual = HttpContext.Session.GetString("UsuarioNombre") ?? "Sistema";

        var nuevoUsuario = new Usuario
        {
            Nombre = model.Nombre.Trim(),
            Email = model.Email.Trim().ToLower(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password),
            Rol = model.Rol,
            Activo = model.Activo,
            FechaCreacion = DateTime.Now,
            CreadoPor = usuarioActual
        };

        _context.Usuarios.Add(nuevoUsuario);
        await _context.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Usuario), nuevoUsuario.Id.ToString(),
            $"Creación del usuario {nuevoUsuario.Email} con rol {nuevoUsuario.Rol}",
            valorNuevo: Acceso(nuevoUsuario));

        TempData["SuccessMessage"] = $"Usuario '{nuevoUsuario.Nombre}' creado exitosamente.";
        return RedirectToAction(nameof(Index));
    }

    // GET: /Usuarios/Edit/5
    public async Task<IActionResult> Edit(int id)
    {
        if (!EsAdminODueno()) return Forbid();

        var usuario = await _context.Usuarios.FindAsync(id);
        if (usuario == null) return NotFound();

        var puedeDuenos = await PuedeManejarDuenosAsync();
        if (usuario.Rol == Roles.Duenio && !puedeDuenos) return AvisoSoloDueno();
        ViewBag.PuedeManejarDuenos = puedeDuenos;

        var model = new UsuarioEditViewModel
        {
            Id = usuario.Id,
            Nombre = usuario.Nombre,
            Email = usuario.Email,
            Rol = usuario.Rol,
            Activo = usuario.Activo
        };

        return View(model);
    }

    // POST: /Usuarios/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UsuarioEditViewModel model)
    {
        if (!EsAdminODueno()) return Forbid();

        var usuario = await _context.Usuarios.FindAsync(model.Id);
        if (usuario == null) return NotFound();

        var puedeDuenos = await PuedeManejarDuenosAsync();
        ViewBag.PuedeManejarDuenos = puedeDuenos;
        if (usuario.Rol == Roles.Duenio && !puedeDuenos) return AvisoSoloDueno();

        if (!Roles.EsValido(model.Rol)) ModelState.AddModelError(nameof(model.Rol), "Selecciona un rol válido.");
        else if (model.Rol == Roles.Duenio && !puedeDuenos) ModelState.AddModelError(nameof(model.Rol), "Solo un Dueño puede dar el rol Dueño.");

        // Así siempre queda al menos una cuenta con acceso a la administración.
        if (EsMiCuenta(usuario.Id) && model.Rol != usuario.Rol)
            ModelState.AddModelError(nameof(model.Rol), "No puedes cambiar tu propio rol. Pídeselo a otro administrador.");
        if (EsMiCuenta(usuario.Id) && !model.Activo)
            ModelState.AddModelError(nameof(model.Activo), "No puedes desactivar tu propia cuenta.");

        if (!ModelState.IsValid) return View(model);

        // Corrección de la Línea 116: Traducción compatible con EF Core a SQL LOWER()
        var emailExiste = await _context.Usuarios
            .AnyAsync(u => u.Email.ToLower() == model.Email.ToLower() && u.Id != model.Id);

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este correo ya pertenece a otro usuario.");
            return View(model);
        }

        var usuarioActual = HttpContext.Session.GetString("UsuarioNombre") ?? "Sistema";
        var antes = Acceso(usuario);

        // Actualizar datos
        usuario.Nombre = model.Nombre.Trim();
        usuario.Email = model.Email.Trim().ToLower();
        usuario.Rol = model.Rol;
        usuario.Activo = model.Activo;

        usuario.FechaModificacion = DateTime.Now;
        usuario.ModificadoPor = usuarioActual;

        if (!string.IsNullOrWhiteSpace(model.NewPassword))
        {
            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
            if (EsMiCuenta(usuario.Id)) SesionUsuario.RenovarSello(HttpContext, usuario.PasswordHash);
        }

        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        var cambioClave = !string.IsNullOrWhiteSpace(model.NewPassword);
        var despues = Acceso(usuario) + (cambioClave ? "; Contraseña: restablecida" : "");
        if (despues != antes)
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Usuario), usuario.Id.ToString(),
                $"Cambio en los datos de acceso de {usuario.Email}", antes, despues);

        TempData["SuccessMessage"] = $"Usuario '{usuario.Nombre}' actualizado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    // Las cuentas no se borran: se desactivan, para conservar el historial de quién hizo cada cosa.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleEstado(int id)
    {
        var rolActual = HttpContext.Session.GetString("UsuarioRol");
        if (rolActual != "Administrador" && rolActual != "Dueño")
        {
            return RedirectToAction("AccessDenied", "Account");
        }

        var usuario = await _context.Usuarios.FindAsync(id);
        if (usuario == null) return NotFound();
        if (usuario.Rol == Roles.Duenio && !await PuedeManejarDuenosAsync()) return AvisoSoloDueno();

        var usuarioActualId = HttpContext.Session.GetInt32("UsuarioId");
        if (usuario.Id == usuarioActualId)
        {
            TempData["ErrorMessage"] = "No puedes cambiar el estado de tu propia cuenta.";
            return RedirectToAction(nameof(Index));
        }

        usuario.Activo = !usuario.Activo;
        usuario.ModificadoPor = HttpContext.Session.GetString("UsuarioNombre");
        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();

        await _audit.RegistrarAsync(usuario.Activo ? AccionAuditoria.Modificar : AccionAuditoria.Inactivar,
            nameof(Usuario), usuario.Id.ToString(),
            $"{(usuario.Activo ? "Reactivación" : "Desactivación")} del usuario {usuario.Email}",
            $"Activo: {(usuario.Activo ? "No" : "Sí")}", $"Activo: {(usuario.Activo ? "Sí" : "No")}");

        string mensajeEstado = usuario.Activo ? "reactivado" : "desactivado";
        TempData["SuccessMessage"] = $"El usuario {usuario.Nombre} ha sido {mensajeEstado}.";

        return RedirectToAction(nameof(Index));
    }
}
