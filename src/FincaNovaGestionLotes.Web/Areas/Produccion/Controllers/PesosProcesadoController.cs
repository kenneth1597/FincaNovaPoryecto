using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class PesosProcesadoController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;

    public PesosProcesadoController(AppDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    private string? NombreUsuario => HttpContext.Session.GetString("UsuarioNombre");

    [HttpGet]
    public async Task<IActionResult> Index(int? periodoId)
    {
        var query = _db.PesosProcesado
            .AsNoTracking()
            .Include(p => p.Terreno)
            .Include(p => p.PeriodoProductivo)
            .AsQueryable();

        if (periodoId.HasValue)
            query = query.Where(p => p.PeriodoProductivoId == periodoId.Value);

        var lista = await query
            .OrderByDescending(p => p.Fecha)
            .ThenByDescending(p => p.Id)
            .Select(p => new PesoProcesadoItemViewModel
            {
                Id = p.Id,
                Fecha = p.Fecha,
                TerrenoCodigo = p.Terreno.Codigo,
                TerrenoNombre = p.Terreno.Nombre,
                PeriodoNombre = p.PeriodoProductivo.Nombre,
                PesoKg = p.PesoKg,
                Observaciones = p.Observaciones,
                RegistradoPor = p.RegistradoPor
            })
            .ToListAsync();

        ViewBag.PeriodoId = periodoId;
        ViewBag.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new OpcionSelectViewModel { Id = p.Id, Texto = p.Nombre })
            .ToListAsync();

        return View(lista);
    }

    [HttpGet]
    public async Task<IActionResult> Crear(int? periodoId = null, int? terrenoId = null)
    {
        var model = new PesoProcesadoFormViewModel
        {
            PeriodoProductivoId = periodoId ?? 0,
            TerrenoId = terrenoId ?? 0,
            Fecha = DateTime.Today
        };
        await CargarListasAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(PesoProcesadoFormViewModel model)
    {
        var asignado = await _db.PeriodosTerrenos.AsNoTracking()
            .AnyAsync(pt => pt.PeriodoProductivoId == model.PeriodoProductivoId && pt.TerrenoId == model.TerrenoId);

        if (!asignado)
            ModelState.AddModelError(nameof(model.TerrenoId), "El terreno seleccionado no está asignado al período productivo elegido.");

        var cerrado = await _db.PeriodosProductivos.AsNoTracking()
            .AnyAsync(p => p.Id == model.PeriodoProductivoId && p.Cerrado);
        if (cerrado)
            ModelState.AddModelError(nameof(model.PeriodoProductivoId), "El período productivo está cerrado; no admite registros nuevos.");

        if (model.Fecha.Date > DateTime.Today)
            ModelState.AddModelError(nameof(model.Fecha), "La fecha no puede ser futura.");

        if (!ModelState.IsValid)
        {
            await CargarListasAsync(model);
            return View(model);
        }

        var entidad = new PesoProcesado
        {
            PeriodoProductivoId = model.PeriodoProductivoId,
            TerrenoId = model.TerrenoId,
            Fecha = model.Fecha,
            PesoKg = model.PesoKg,
            Observaciones = model.Observaciones?.Trim(),
            RegistradoPor = NombreUsuario
        };

        _db.PesosProcesado.Add(entidad);
        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(PesoProcesado), entidad.Id.ToString(),
            $"Registro de peso procesado ({entidad.PesoKg:N2} kg) en terreno {entidad.TerrenoId}");

        TempData["Ok"] = "Peso del café procesado registrado correctamente.";
        return RedirectToAction(nameof(Index), new { periodoId = model.PeriodoProductivoId });
    }

    private async Task CargarListasAsync(PesoProcesadoFormViewModel model)
    {
        model.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => !p.Cerrado)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new OpcionSelectViewModel { Id = p.Id, Texto = p.Nombre })
            .ToListAsync();

        model.Terrenos = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado)
            .OrderBy(t => t.Codigo)
            .Select(t => new OpcionSelectViewModel { Id = t.Id, Texto = $"{t.Codigo} — {t.Nombre}" })
            .ToListAsync();
    }
}