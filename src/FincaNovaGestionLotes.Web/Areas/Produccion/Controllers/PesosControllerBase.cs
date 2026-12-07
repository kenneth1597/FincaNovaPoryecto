using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Produccion;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

/// <summary>
/// Registro, edición y eliminación de pesos de café. El peso después del secado y el del
/// café procesado funcionan igual; cambian los textos y la tabla (vistas en Views/Shared).
/// </summary>
[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public abstract class PesosControllerBase<T> : Controller where T : PesoCafe, new()
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly ControlProduccionService _control;

    protected PesosControllerBase(AppDbContext db, IAuditService audit, ControlProduccionService control)
    {
        _db = db;
        _audit = audit;
        _control = control;
    }

    protected abstract TextosPeso Textos { get; }

    private string? NombreUsuario => HttpContext.Session.GetString("UsuarioNombre");

    private static string Resumen(PesoCafe p) =>
        $"Fecha: {p.Fecha:dd/MM/yyyy}; Terreno: {p.TerrenoId}; Período: {p.PeriodoProductivoId}; Peso: {p.PesoKg:N2} kg"
        + (p is PesoProcesado { HumedadPorcentaje: { } h } ? $"; Humedad: {h:0.##} %" : "");

    [HttpGet]
    public async Task<IActionResult> Index(int? periodoId)
    {
        var lista = await _db.Set<T>().AsNoTracking()
            .Include(p => p.Terreno)
            .Include(p => p.PeriodoProductivo)
            .Where(p => periodoId == null || p.PeriodoProductivoId == periodoId)
            .OrderByDescending(p => p.Fecha)
            .ThenByDescending(p => p.Id)
            .ToListAsync();

        ViewBag.Textos = Textos;
        ViewBag.PeriodoId = periodoId;
        ViewBag.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new OpcionSelectViewModel { Id = p.Id, Texto = p.Nombre })
            .ToListAsync();

        return View("PesosIndex", lista.Select(p => new PesoItemViewModel
        {
            Id = p.Id,
            Fecha = p.Fecha,
            TerrenoCodigo = p.Terreno.Codigo,
            TerrenoNombre = p.Terreno.Nombre,
            PeriodoNombre = p.PeriodoProductivo.Nombre,
            PesoKg = p.PesoKg,
            HumedadPorcentaje = (p as PesoProcesado)?.HumedadPorcentaje,
            Observaciones = p.Observaciones,
            RegistradoPor = p.RegistradoPor
        }).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Crear(int? periodoId = null, int? terrenoId = null)
    {
        var model = new PesoFormViewModel { PeriodoProductivoId = periodoId, TerrenoId = terrenoId, Fecha = DateTime.Today };
        await CargarListasAsync(model);
        if (model.PeriodoProductivoId is null && model.Periodos.Count == 1)
            model.PeriodoProductivoId = model.Periodos[0].Id;
        return View("PesosForm", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(PesoFormViewModel model)
    {
        model.Id = 0;
        await ValidarAsync(model, actual: null);
        if (ModelState.IsValid)
        {
            var peso = new T { RegistradoPor = NombreUsuario, CreadoPor = NombreUsuario };
            Copiar(model, peso);
            _db.Set<T>().Add(peso);
            if (await _control.GuardarAsync(new[] { (peso.PeriodoProductivoId, peso.TerrenoId) }) is not { } problema)
            {
                await _audit.RegistrarAsync(AccionAuditoria.Crear, typeof(T).Name, peso.Id.ToString(),
                    $"Registro de {Textos.Nombre} ({peso.PesoKg:N2} kg)", valorNuevo: Resumen(peso));
                TempData["Ok"] = $"Se guardó el {Textos.Nombre}: {peso.PesoKg:N2} kg.";
                return RedirectToAction("Index", new { periodoId = peso.PeriodoProductivoId });
            }
            ModelState.AddModelError(nameof(model.PesoKg), problema);
        }

        await CargarListasAsync(model);
        return View("PesosForm", model);
    }

    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var peso = await _db.Set<T>().AsNoTracking().Include(p => p.PeriodoProductivo).FirstOrDefaultAsync(p => p.Id == id);
        if (peso is null) return NotFound();
        if (peso.PeriodoProductivo.Cerrado) return AvisoCerrado(peso);

        var model = new PesoFormViewModel
        {
            Id = peso.Id,
            PeriodoProductivoId = peso.PeriodoProductivoId,
            TerrenoId = peso.TerrenoId,
            Fecha = peso.Fecha,
            PesoKg = peso.PesoKg,
            HumedadPorcentaje = (peso as PesoProcesado)?.HumedadPorcentaje,
            Observaciones = peso.Observaciones
        };
        await CargarListasAsync(model, peso);
        return View("PesosForm", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, PesoFormViewModel model)
    {
        var peso = await _db.Set<T>().Include(p => p.PeriodoProductivo).FirstOrDefaultAsync(p => p.Id == id);
        if (peso is null) return NotFound();
        if (peso.PeriodoProductivo.Cerrado) return AvisoCerrado(peso);

        model.Id = id;
        var (periodoAntes, terrenoAntes, antes) = (peso.PeriodoProductivoId, peso.TerrenoId, Resumen(peso));
        await ValidarAsync(model, peso);
        if (ModelState.IsValid)
        {
            Copiar(model, peso);
            peso.ModificadoPor = NombreUsuario;
            if (await _control.GuardarAsync(new[] { (periodoAntes, terrenoAntes), (peso.PeriodoProductivoId, peso.TerrenoId) }) is not { } problema)
            {
                if (antes != Resumen(peso))
                    await _audit.RegistrarAsync(AccionAuditoria.Modificar, typeof(T).Name, id.ToString(),
                        $"Modificación de {Textos.Nombre}", antes, Resumen(peso));
                TempData["Ok"] = $"Cambios guardados: {peso.PesoKg:N2} kg.";
                return RedirectToAction("Index", new { periodoId = peso.PeriodoProductivoId });
            }
            ModelState.AddModelError(nameof(model.PesoKg), problema);
        }

        await CargarListasAsync(model, await _db.Set<T>().AsNoTracking().FirstAsync(p => p.Id == id));
        return View("PesosForm", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Eliminar(int id)
    {
        var peso = await _db.Set<T>().Include(p => p.PeriodoProductivo).FirstOrDefaultAsync(p => p.Id == id);
        if (peso is null) return NotFound();
        if (peso.PeriodoProductivo.Cerrado) return AvisoCerrado(peso);

        var antes = Resumen(peso);
        var periodoId = peso.PeriodoProductivoId;
        _db.Set<T>().Remove(peso);
        if (await _control.GuardarAsync(new[] { (periodoId, peso.TerrenoId) }) is { } problema)
        {
            TempData["Error"] = problema;
        }
        else
        {
            await _audit.RegistrarAsync(AccionAuditoria.Eliminar, typeof(T).Name, id.ToString(), $"Eliminación de {Textos.Nombre}", antes);
            TempData["Ok"] = $"Se eliminó el {Textos.Nombre}.";
        }
        return RedirectToAction("Index", new { periodoId });
    }

    private IActionResult AvisoCerrado(T peso)
    {
        TempData["Error"] = $"El período «{peso.PeriodoProductivo.Nombre}» está cerrado. Reábrelo en Períodos productivos para cambiar este peso.";
        return RedirectToAction("Index", new { periodoId = peso.PeriodoProductivoId });
    }

    private async Task ValidarAsync(PesoFormViewModel model, T? actual)
    {
        if (model.PeriodoProductivoId is not { } periodoId) return;
        var periodo = (await _control.PeriodosAsync(incluirId: periodoId)).FirstOrDefault(p => p.Id == periodoId);
        if (periodo is null)
        {
            ModelState.AddModelError(nameof(model.PeriodoProductivoId), "El período elegido no existe.");
            return;
        }
        if (periodo.Cerrado)
            ModelState.AddModelError(nameof(model.PeriodoProductivoId),
                $"El período «{periodo.Nombre}» está cerrado. Reábrelo en Períodos productivos o elige otro.");

        // El café se seca y se trilla después de recogerlo: puede pesarse pasado el fin del período.
        if (model.Fecha is { } fecha && fecha.Date >= Validaciones.FechaMinima && fecha.Date < periodo.Inicio.Date)
            ModelState.AddModelError(nameof(model.Fecha),
                $"La fecha es anterior al período «{periodo.Nombre}», que empieza el {periodo.Inicio:dd/MM/yyyy}.");

        if (model.TerrenoId is { } terrenoId && (terrenoId != actual?.TerrenoId || periodoId != actual.PeriodoProductivoId)
            && await _control.ProblemaLoteAsync(terrenoId, periodo) is { } problema)
            ModelState.AddModelError(nameof(model.TerrenoId), problema);
    }

    private static void Copiar(PesoFormViewModel model, T peso)
    {
        peso.PeriodoProductivoId = model.PeriodoProductivoId!.Value;
        peso.TerrenoId = model.TerrenoId!.Value;
        peso.Fecha = model.Fecha!.Value.Date;
        peso.PesoKg = Math.Round(model.PesoKg!.Value, 2);
        peso.Observaciones = string.IsNullOrWhiteSpace(model.Observaciones) ? null : model.Observaciones.Trim();
        if (peso is PesoProcesado procesado)
            procesado.HumedadPorcentaje = model.HumedadPorcentaje is { } h ? Math.Round(h, 2) : null;
    }

    private async Task CargarListasAsync(PesoFormViewModel model, T? actual = null)
    {
        ViewBag.Textos = Textos;
        ViewBag.ConHumedad = typeof(T) == typeof(PesoProcesado);
        model.Periodos = await _control.PeriodosAsync(actual?.PeriodoProductivoId);
        model.Lotes = await _control.LotesAsync(actual?.TerrenoId);
    }
}
