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
            // Se busca por el nombre guardado y por el que se ve en pantalla.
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
            // La bitácora guarda la hora en UTC; el filtro se escribe en días de Costa Rica.
            var desdeUtc = desde.Value.Date.ToUniversalTime();
            query = query.Where(x =>
                x.FechaHora >= desdeUtc);
        }

        if (hasta.HasValue)
        {
            var fechaHasta =
                hasta.Value.Date.AddDays(1).ToUniversalTime();

            query = query.Where(x =>
                x.FechaHora < fechaHasta);
        }

        ViewBag.Entidad = entidad;
        ViewBag.Usuario = usuario;
        ViewBag.Desde = desde?.ToString("yyyy-MM-dd");
        ViewBag.Hasta = hasta?.ToString("yyyy-MM-dd");

        var (registros, paginacion) = await query
            .OrderByDescending(x => x.FechaHora)
            .PaginarAsync(pagina);

        // Los registros viejos guardaron números internos: se muestran con nombres, sin tocar la bitácora.
        await _nombres.TraducirAsync(registros);

        ViewBag.Paginacion = paginacion;

        return View(registros);
    }
}