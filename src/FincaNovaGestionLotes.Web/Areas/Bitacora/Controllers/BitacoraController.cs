using FincaNovaGestionLotes.Web.Data;
using Microsoft.AspNetCore.Mvc;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Bitacora.Controllers;

[Area("Bitacora")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class BitacoraController : Controller
{
    private readonly AppDbContext _db;

    public BitacoraController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? entidad,
        string? usuario,
        DateTime? desde,
        DateTime? hasta,
        int pagina = 1)
    {
        var query = _db.AuditLogs
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(entidad))
        {
            entidad = entidad.Trim();

            query = query.Where(x =>
                x.Entidad.Contains(entidad));
        }

        if (!string.IsNullOrWhiteSpace(usuario))
        {
            usuario = usuario.Trim();

            query = query.Where(x =>
                x.Usuario != null &&
                x.Usuario.Contains(usuario));
        }

        // Las fechas del filtro son de Costa Rica (UTC-6); FechaHora se guarda en UTC.
        // 00:00 en Costa Rica equivale a 06:00 UTC del mismo día.
        if (desde.HasValue)
        {
            var desdeUtc = desde.Value.Date.AddHours(6);
            query = query.Where(x => x.FechaHora >= desdeUtc);
        }

        if (hasta.HasValue)
        {
            var hastaUtc = hasta.Value.Date.AddDays(1).AddHours(6);
            query = query.Where(x => x.FechaHora < hastaUtc);
        }

        ViewBag.Entidad = entidad;
        ViewBag.Usuario = usuario;
        ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
        ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");

        var (registros, paginacion) = await query
            .OrderByDescending(x => x.FechaHora)
            .PaginarAsync(pagina);

        ViewBag.Paginacion = paginacion;

        return View(registros);
    }
}