using FincaNovaGestionLotes.Web.Data;
using Microsoft.AspNetCore.Mvc;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Bitacora.Controllers;

[Area("Bitacora")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class BitacoraController : Controller
{
    private readonly AppDbContext _db;
    private readonly NombresAuditoria _nombres;

    public BitacoraController(AppDbContext db, NombresAuditoria nombres)
    {
        _db = db;
        _nombres = nombres;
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
            var porNombre = NombresAuditoria.EntidadesQueContienen(entidad);

            query = query.Where(x =>
                EF.Functions.Collate(x.Entidad, Validaciones.SinTildes).Contains(entidad) ||
                porNombre.Contains(x.Entidad));
        }

        if (!string.IsNullOrWhiteSpace(usuario))
        {
            usuario = usuario.Trim();

            query = query.Where(x =>
                x.Usuario != null &&
                EF.Functions.Collate(x.Usuario, Validaciones.SinTildes).Contains(usuario));
        }

        if (desde.HasValue)
        {
            var desdeLocal = desde.Value.Date;
            query = query.Where(x => x.FechaHora >= desdeLocal);
        }

        if (hasta.HasValue)
        {
            var hastaLocal = hasta.Value.Date.AddDays(1);
            query = query.Where(x => x.FechaHora < hastaLocal);
        }

        ViewBag.Entidad = entidad;
        ViewBag.Usuario = usuario;
        ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
        ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");

        var (registros, paginacion) = await query
            .OrderByDescending(x => x.FechaHora)
            .PaginarAsync(pagina);

        await _nombres.TraducirAsync(registros);

        ViewBag.Paginacion = paginacion;

        return View(registros);
    }
}