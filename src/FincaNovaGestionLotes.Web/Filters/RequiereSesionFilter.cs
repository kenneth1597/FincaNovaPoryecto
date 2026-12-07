using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Services.Seguridad;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Filters;

/// <summary>
/// Exige sesión en toda la app, salvo en las acciones con [PermitirSinSesion]. En cada petición
/// revisa en la base que la cuenta siga activa y con la misma contraseña, y toma el rol vigente:
/// así desactivar a alguien o cambiarle el rol se aplica de inmediato.
/// </summary>
public class RequiereSesionFilter(AppDbContext db) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var esPublica = context.ActionDescriptor.EndpointMetadata
            .OfType<PermitirSinSesionAttribute>()
            .Any();

        if (!esPublica && !await SesionVigenteAsync(context.HttpContext))
        {
            SesionUsuario.Cerrar(context.HttpContext);
            context.Result = new RedirectToActionResult("Login", "Account", new { area = "" });
            return;
        }

        await next();
    }

    private async Task<bool> SesionVigenteAsync(HttpContext http)
    {
        if (http.Session.GetInt32("UsuarioId") is not int id)
            return false;

        var usuario = await db.Usuarios.AsNoTracking()
            .Where(u => u.Id == id && u.Activo)
            .Select(u => new { u.Nombre, u.Rol, u.PasswordHash })
            .FirstOrDefaultAsync();

        if (usuario is null || !SesionUsuario.EsValida(http, usuario.PasswordHash))
            return false;

        if (http.Session.GetString("UsuarioRol") != usuario.Rol)
            http.Session.SetString("UsuarioRol", usuario.Rol);
        if (http.Session.GetString("UsuarioNombre") != usuario.Nombre)
            http.Session.SetString("UsuarioNombre", usuario.Nombre);
        return true;
    }
}
