using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using Microsoft.AspNetCore.Mvc;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class PeriodosController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;

    public PeriodosController(
        AppDbContext db,
        IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int pagina = 1)
    {
        var (periodos, paginacion) = await _db.PeriodosProductivos
            .AsNoTracking()
            .Include(p => p.Terrenos)
                .ThenInclude(pt => pt.Terreno)
            .OrderByDescending(p => p.FechaInicio)
            .PaginarAsync(pagina);

        ViewBag.Paginacion = paginacion;

        // Solo se ofrece eliminar los períodos que no tienen ningún registro.
        var sinRegistros = new HashSet<int>();
        foreach (var p in periodos)
            if (!await TieneRegistrosAsync(p.Id)) sinRegistros.Add(p.Id);
        ViewBag.SinRegistros = sinRegistros;

        return View(periodos);
    }

    [HttpGet]
    public async Task<IActionResult> Crear(int? terrenoId = null)
    {
        var model = new PeriodoCrearViewModel
        {
            TerrenoIds = terrenoId.HasValue ? new List<int> { terrenoId.Value } : new List<int>(),
            Terrenos = await ObtenerTerrenosAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(
        PeriodoCrearViewModel model)
    {
        model.Terrenos = await ObtenerTerrenosAsync();
        model.TerrenoIds = model.TerrenoIds.Distinct().ToList();

        model.Id = 0;
        await ValidarDatosAsync(model);
        await ValidarTerrenosAsync(model.TerrenoIds, model.FechaInicio, model.FechaFin, periodoExcluidoId: null);

        if (!ModelState.IsValid)
            return View(model);

        var periodo = new PeriodoProductivo
        {
            Nombre = model.Nombre.Trim(),
            FechaInicio = model.FechaInicio.Date,
            FechaFin = model.FechaFin?.Date,
            Observaciones = model.Observaciones?.Trim(),
            CreadoPor = NombreUsuario,
            // Un período con fecha de fin futura (ej. cosecha nov-ene) sigue abierto.
            Cerrado = model.FechaFin.HasValue && model.FechaFin.Value.Date < DateTime.Today,
            Terrenos = model.TerrenoIds
                .Select(id => new PeriodoTerreno { TerrenoId = id })
                .ToList()
        };

        _db.PeriodosProductivos.Add(periodo);

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Crear,
            nameof(PeriodoProductivo),
            periodo.Id.ToString(),
            $"Registro del período productivo «{periodo.Nombre}» con {periodo.Terrenos.Count} finca(s)/lote(s)");

        TempData["Ok"] = periodo.Cerrado
            ? $"Se registró «{periodo.Nombre}». Quedó cerrado porque su fecha de fin ya pasó; reábrelo si necesitas anotarle recolecciones."
            : $"Se registró «{periodo.Nombre}».";

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var periodo = await _db.PeriodosProductivos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();
        if (periodo.Cerrado) return AvisoCerrado(periodo);

        return View(new PeriodoCrearViewModel
        {
            Id = periodo.Id,
            Nombre = periodo.Nombre,
            FechaInicio = periodo.FechaInicio,
            FechaFin = periodo.FechaFin,
            Observaciones = periodo.Observaciones
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, PeriodoCrearViewModel model)
    {
        var periodo = await _db.PeriodosProductivos.Include(p => p.Terrenos).FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();
        if (periodo.Cerrado) return AvisoCerrado(periodo);

        model.Id = id;
        await ValidarDatosAsync(model);

        var cambioFechas = periodo.FechaInicio.Date != model.FechaInicio.Date || periodo.FechaFin?.Date != model.FechaFin?.Date;
        if (ModelState.IsValid && cambioFechas)
        {
            // Las fechas nuevas no pueden dejar por fuera recolecciones que hoy sí están dentro.
            var fuera = (await _db.Recolecciones.AsNoTracking().Where(r => r.PeriodoProductivoId == id)
                    .Select(r => r.Fecha).ToListAsync())
                .Where(f => Dentro(f, periodo.FechaInicio, periodo.FechaFin) && !Dentro(f, model.FechaInicio, model.FechaFin))
                .OrderBy(f => f).ToList();
            if (fuera.Count > 0)
                ModelState.AddModelError(fuera[0].Date < model.FechaInicio.Date ? nameof(model.FechaInicio) : nameof(model.FechaFin),
                    $"Con estas fechas {(fuera.Count == 1 ? "quedaría 1 recolección" : $"quedarían {fuera.Count} recolecciones")} fuera del período " +
                    $"(del {fuera[0]:dd/MM/yyyy}{(fuera[0].Date == fuera[^1].Date ? "" : $" al {fuera[^1]:dd/MM/yyyy}")}).");

            foreach (var cruce in await CrucesAsync(periodo.Terrenos.Select(pt => pt.TerrenoId).ToList(), model.FechaInicio, model.FechaFin, id))
                ModelState.AddModelError(nameof(model.FechaInicio), cruce);
        }

        if (!ModelState.IsValid) return View(model);

        var antes = Resumen(periodo);
        periodo.Nombre = model.Nombre.Trim();
        periodo.FechaInicio = model.FechaInicio.Date;
        periodo.FechaFin = model.FechaFin?.Date;
        periodo.Observaciones = model.Observaciones?.Trim();
        periodo.ModificadoPor = NombreUsuario;
        await _db.SaveChangesAsync();

        if (antes != Resumen(periodo))
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(PeriodoProductivo), id.ToString(),
                $"Edición del período «{periodo.Nombre}»", antes, Resumen(periodo));

        TempData["Ok"] = $"Se guardaron los cambios de «{periodo.Nombre}».";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Un período cerrado no admite recolecciones, pesos ni gastos nuevos.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cerrar(int id)
    {
        var periodo = await _db.PeriodosProductivos.FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();

        if (periodo.FechaInicio.Date > DateTime.Today)
        {
            TempData["Error"] = $"«{periodo.Nombre}» todavía no empieza; no se puede cerrar.";
        }
        else if (!periodo.Cerrado)
        {
            var antes = Resumen(periodo);
            periodo.Cerrado = true;
            // Si no tenía fin, o era una fecha que no ha llegado, termina hoy.
            if (periodo.FechaFin is null || periodo.FechaFin.Value.Date > DateTime.Today) periodo.FechaFin = DateTime.Today;
            periodo.ModificadoPor = NombreUsuario;
            await _db.SaveChangesAsync();
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(PeriodoProductivo), id.ToString(),
                $"Cierre del período «{periodo.Nombre}»", antes, Resumen(periodo));
            TempData["Ok"] = $"Se cerró «{periodo.Nombre}» con fecha de fin {periodo.FechaFin:dd/MM/yyyy}. Ya no admite registros nuevos de producción.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reabrir(int id)
    {
        var periodo = await _db.PeriodosProductivos.FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();

        if (periodo.Cerrado)
        {
            var antes = Resumen(periodo);
            periodo.Cerrado = false;
            periodo.ModificadoPor = NombreUsuario;
            await _db.SaveChangesAsync();
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(PeriodoProductivo), id.ToString(),
                $"Reapertura del período «{periodo.Nombre}»", antes, Resumen(periodo));
            TempData["Ok"] = $"Se reabrió «{periodo.Nombre}»."
                + (periodo.FechaFin is { } fin ? $" Su fecha de fin sigue siendo {fin:dd/MM/yyyy}; edítala si vas a anotar recolecciones de días posteriores"
                    + (fin.Date < DateTime.Today ? ", o elige «Sigue en curso»." : ".") : "");
        }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>La cosecha se alargó: quita la fecha de fin que ya pasó y el período queda en curso.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Continuar(int id)
    {
        var periodo = await _db.PeriodosProductivos.Include(p => p.Terrenos).FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();
        if (periodo.Cerrado) return AvisoCerrado(periodo);

        if (periodo.FechaFin?.Date < DateTime.Today)
        {
            var cruces = await CrucesAsync(periodo.Terrenos.Select(pt => pt.TerrenoId).ToList(), periodo.FechaInicio, null, id);
            if (cruces.Count > 0)
            {
                TempData["Error"] = $"«{periodo.Nombre}» no puede quedar en curso. {string.Join(" ", cruces)} Edítalo y ponle una fecha de fin anterior a ese período.";
                return RedirectToAction(nameof(Index));
            }

            var antes = Resumen(periodo);
            periodo.FechaFin = null;
            periodo.ModificadoPor = NombreUsuario;
            await _db.SaveChangesAsync();
            await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(PeriodoProductivo), id.ToString(),
                $"El período «{periodo.Nombre}» sigue en curso", antes, Resumen(periodo));
            TempData["Ok"] = $"«{periodo.Nombre}» sigue en curso, sin fecha de fin. Cuando termine la cosecha, ciérralo.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Eliminar(int id)
    {
        var periodo = await _db.PeriodosProductivos.Include(p => p.Terrenos).FirstOrDefaultAsync(p => p.Id == id);
        if (periodo is null) return NotFound();

        if (await TieneRegistrosAsync(id))
        {
            TempData["Error"] = $"«{periodo.Nombre}» ya tiene recolecciones, pesos, gastos o ventas, así que no se puede eliminar. Si terminó, ciérralo.";
            return RedirectToAction(nameof(Index));
        }

        var antes = Resumen(periodo);
        _db.PeriodosTerrenos.RemoveRange(periodo.Terrenos);
        _db.PeriodosProductivos.Remove(periodo);
        await _db.SaveChangesAsync();
        await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(PeriodoProductivo), id.ToString(),
            $"Eliminación del período «{periodo.Nombre}» (sin registros)", antes);

        TempData["Ok"] = $"Se eliminó «{periodo.Nombre}».";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Terrenos(int id)
    {
        var periodo = await _db.PeriodosProductivos
            .AsNoTracking()
            .Include(p => p.Terrenos)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (periodo is null)
            return NotFound();
        if (periodo.Cerrado) return AvisoCerrado(periodo);

        var model = new PeriodoAsignarTerrenosViewModel
        {
            PeriodoId = periodo.Id,
            Nombre = periodo.Nombre,
            FechaInicio = periodo.FechaInicio,
            FechaFin = periodo.FechaFin,
            TerrenoIds = periodo.Terrenos.Select(pt => pt.TerrenoId).ToList(),
            Terrenos = await ObtenerTerrenosAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Terrenos(PeriodoAsignarTerrenosViewModel model)
    {
        var periodo = await _db.PeriodosProductivos
            .Include(p => p.Terrenos)
            .FirstOrDefaultAsync(p => p.Id == model.PeriodoId);

        if (periodo is null)
            return NotFound();
        if (periodo.Cerrado) return AvisoCerrado(periodo);

        model.Nombre = periodo.Nombre;
        model.FechaInicio = periodo.FechaInicio;
        model.FechaFin = periodo.FechaFin;
        model.Terrenos = await ObtenerTerrenosAsync();
        model.TerrenoIds = model.TerrenoIds.Distinct().ToList();

        var actuales = periodo.Terrenos.Select(pt => pt.TerrenoId).ToList();
        var agregados = model.TerrenoIds.Except(actuales).ToList();
        var quitados = actuales.Except(model.TerrenoIds).ToList();

        await ValidarTerrenosAsync(model.TerrenoIds, periodo.FechaInicio, periodo.FechaFin, periodo.Id);

        // No se puede sacar del período un terreno que ya tiene producción o gastos en él.
        foreach (var terrenoId in quitados)
        {
            if (await TieneRegistrosEnPeriodoAsync(periodo.Id, terrenoId))
            {
                var texto = model.Terrenos.FirstOrDefault(t => t.Id == terrenoId)?.Texto ?? terrenoId.ToString();
                ModelState.AddModelError(nameof(model.TerrenoIds),
                    $"No se puede quitar {texto}: ya tiene recolecciones, pesos o gastos registrados en este período.");
            }
        }

        if (!ModelState.IsValid)
            return View(model);

        _db.PeriodosTerrenos.RemoveRange(periodo.Terrenos.Where(pt => quitados.Contains(pt.TerrenoId)));
        _db.PeriodosTerrenos.AddRange(agregados.Select(id =>
            new PeriodoTerreno { PeriodoProductivoId = periodo.Id, TerrenoId = id }));

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Modificar,
            nameof(PeriodoProductivo),
            periodo.Id.ToString(),
            $"Asignación de fincas/lotes del período «{periodo.Nombre}»",
            valorAnterior: string.Join(",", actuales.OrderBy(x => x)),
            valorNuevo: string.Join(",", model.TerrenoIds.OrderBy(x => x)));

        TempData["Ok"] = "Las fincas y lotes del período fueron actualizados.";

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Al menos un terreno, todos existentes, y ninguno con otro período cuyas
    /// fechas se crucen (un período sin fecha de fin sigue abierto).
    /// </summary>
    private async Task ValidarTerrenosAsync(
        List<int> terrenoIds, DateTime inicio, DateTime? fin, int? periodoExcluidoId)
    {
        if (terrenoIds.Count == 0)
        {
            ModelState.AddModelError(
                nameof(PeriodoCrearViewModel.TerrenoIds),
                "Selecciona al menos una finca o lote.");
            return;
        }

        var existentes = await _db.Terrenos
            .Where(t => terrenoIds.Contains(t.Id) && !t.Eliminado)
            .Select(t => new { t.Id, t.Codigo, t.Nombre })
            .ToListAsync();

        if (existentes.Count != terrenoIds.Count)
        {
            ModelState.AddModelError(
                nameof(PeriodoCrearViewModel.TerrenoIds),
                "Alguna de las fincas o lotes seleccionados no existe.");
            return;
        }

        if (fin?.Date < inicio.Date) return; // ya se avisó que las fechas están al revés

        foreach (var cruce in await CrucesAsync(terrenoIds, inicio, fin, periodoExcluidoId))
            ModelState.AddModelError(nameof(PeriodoCrearViewModel.TerrenoIds), cruce);
    }

    /// <summary>Fincas o lotes que ya están en otro período cuyas fechas se cruzan con estas.</summary>
    private async Task<List<string>> CrucesAsync(List<int> terrenoIds, DateTime inicio, DateTime? fin, int? periodoExcluidoId)
    {
        var finNuevo = fin ?? DateTime.MaxValue;
        return (await _db.PeriodosTerrenos
                .Where(pt => terrenoIds.Contains(pt.TerrenoId) &&
                             pt.PeriodoProductivoId != periodoExcluidoId &&
                             pt.PeriodoProductivo.FechaInicio <= finNuevo &&
                             (pt.PeriodoProductivo.FechaFin == null || pt.PeriodoProductivo.FechaFin >= inicio))
                .Select(pt => new { pt.Terreno.Codigo, pt.Terreno.Nombre, Periodo = pt.PeriodoProductivo.Nombre })
                .ToListAsync())
            .Select(c => $"{c.Codigo} — {c.Nombre} ya está en el período «{c.Periodo}», que se cruza con estas fechas.")
            .ToList();
    }

    private async Task ValidarDatosAsync(PeriodoCrearViewModel model)
    {
        if (model.FechaFin?.Date < model.FechaInicio.Date)
            ModelState.AddModelError(nameof(model.FechaFin), "La fecha de finalización no puede ser anterior a la fecha de inicio.");

        var nombre = model.Nombre?.Trim();
        if (!string.IsNullOrEmpty(nombre) && await _db.PeriodosProductivos.AnyAsync(p =>
                p.Id != model.Id && EF.Functions.Collate(p.Nombre, Validaciones.SinTildes) == nombre))
            ModelState.AddModelError(nameof(model.Nombre), $"Ya hay un período con el nombre «{nombre}».");
    }

    private static bool Dentro(DateTime fecha, DateTime inicio, DateTime? fin) =>
        fecha.Date >= inicio.Date && (fin is null || fecha.Date <= fin.Value.Date);

    private static string Resumen(PeriodoProductivo p) =>
        $"Nombre: {p.Nombre}; Inicio: {p.FechaInicio:dd/MM/yyyy}; Fin: {(p.FechaFin is { } f ? f.ToString("dd/MM/yyyy") : "sin definir")}; " +
        $"Estado: {(p.Cerrado ? "cerrado" : "abierto")}; Observaciones: {p.Observaciones}";

    private string? NombreUsuario => HttpContext.Session.GetString("UsuarioNombre");

    private IActionResult AvisoCerrado(PeriodoProductivo periodo)
    {
        TempData["Error"] = $"«{periodo.Nombre}» está cerrado. Reábrelo para poder cambiarlo.";
        return RedirectToAction(nameof(Index));
    }

    // Las recolecciones eliminadas y los gastos y ventas anulados siguen en la base (auditoría), por eso también cuentan.
    private async Task<bool> TieneRegistrosEnPeriodoAsync(int periodoId, int? terrenoId) =>
        await _db.Recolecciones.IgnoreQueryFilters().AnyAsync(r => r.PeriodoProductivoId == periodoId && (terrenoId == null || r.TerrenoId == terrenoId)) ||
        await _db.PesosSecado.AnyAsync(p => p.PeriodoProductivoId == periodoId && (terrenoId == null || p.TerrenoId == terrenoId)) ||
        await _db.PesosProcesado.AnyAsync(p => p.PeriodoProductivoId == periodoId && (terrenoId == null || p.TerrenoId == terrenoId)) ||
        await _db.Gastos.IgnoreQueryFilters().AnyAsync(g => g.PeriodoProductivoId == periodoId && (terrenoId == null || g.TerrenoId == terrenoId));

    private async Task<bool> TieneRegistrosAsync(int periodoId) =>
        await TieneRegistrosEnPeriodoAsync(periodoId, null) ||
        await _db.Ventas.IgnoreQueryFilters().AnyAsync(v => v.PeriodoProductivoId == periodoId);

    private async Task<IEnumerable<TerrenoOpcionViewModel>>
        ObtenerTerrenosAsync()
    {
        // Cada finca seguida de sus lotes.
        return await _db.Terrenos
            .AsNoTracking()
            .Where(l => !l.Eliminado)
            .OrderBy(l => l.FincaPadreId == null ? l.Codigo : l.FincaPadre!.Codigo)
            .ThenBy(l => l.FincaPadreId != null)
            .ThenBy(l => l.Codigo)
            .Select(l => new TerrenoOpcionViewModel
            {
                Id = l.Id,
                Texto = l.Codigo + " — " + l.Nombre,
                Tipo = l.Tipo
            })
            .ToListAsync();
    }
}
