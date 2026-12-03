using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class RecoleccionesController : Controller
{
    private readonly AppDbContext _context;
    private readonly IAuditService _audit;

    public RecoleccionesController(AppDbContext context, IAuditService audit)
    {
        _context = context;
        _audit = audit;
    }

    // Datos de la recolección para el antes/después de la bitácora.
    private static string Resumen(Recoleccion r) =>
        $"Fecha: {r.Fecha:dd/MM/yyyy}; Colaborador: {r.ColaboradorId}; Terreno: {r.TerrenoId}; Período: {r.PeriodoProductivoId}; Cajuelas: {r.Cajuelas:N2}; Precio por cajuela: ₡{r.TarifaCajuela:N2}";

    // GET: Produccion/Recolecciones
    public async Task<IActionResult> Index()
    {
        var recolecciones = await _context.Recolecciones
            .Include(r => r.Colaborador)
            .Include(r => r.Terreno)
            .Include(r => r.PeriodoProductivo)
            .OrderByDescending(r => r.Fecha)
            .ThenByDescending(r => r.Id)
            .ToListAsync();
        return View(recolecciones);
    }

    // GET: Produccion/Recolecciones/Crear
    public async Task<IActionResult> Crear()
    {
        await CargarListasAsync();
        // Se propone el último precio usado; el usuario lo cambia si ese día se paga distinto.
        var ultimaTarifa = await _context.Recolecciones.AsNoTracking()
            .Where(r => r.TarifaCajuela > 0)
            .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id)
            .Select(r => r.TarifaCajuela)
            .FirstOrDefaultAsync();
        return View(new Recoleccion { Fecha = DateTime.Today, TarifaCajuela = ultimaTarifa });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(Recoleccion recoleccion)
    {
        ModelState.Remove(nameof(Recoleccion.Colaborador));
        ModelState.Remove(nameof(Recoleccion.Terreno));
        ModelState.Remove(nameof(Recoleccion.PeriodoProductivo));
        ModelState.Remove(nameof(Recoleccion.PeriodoTerreno));
        ValidarFecha(recoleccion);
        ValidarTarifa(recoleccion);

        if (ModelState.IsValid)
        {
            try
            {
                recoleccion.KgPorCajuela = 12.5m;
                recoleccion.RegistradoPor = HttpContext.Session.GetString("UsuarioNombre")
                                ?? User.Identity?.Name
                                ?? "Administrador";

                _context.Add(recoleccion);
                await _context.SaveChangesAsync();

                await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Recoleccion), recoleccion.Id.ToString(),
                    $"Registro de recolección de {recoleccion.Cajuelas:N2} cajuelas", valorNuevo: Resumen(recoleccion));

                TempData["Ok"] = $"Recolección guardada: {await DetalleAsync(recoleccion)}.";
                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateException)
            {
                // Capturamos el error de base de datos (como el conflicto de PeriodoTerreno) y mostramos advertencia amigable
                ModelState.AddModelError(string.Empty, "Error al guardar: El terreno seleccionado no está asociado al período productivo seleccionado. Por favor, verifique la asignación.");
            }
        }

        await CargarListasAsync(recoleccion);
        return View(recoleccion);
    }

    // GET: Produccion/Recolecciones/Editar/5
    public async Task<IActionResult> Editar(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var recoleccion = await _context.Recolecciones.FindAsync(id);
        if (recoleccion == null)
        {
            return NotFound();
        }

        await CargarListasAsync(recoleccion);
        return View(recoleccion);
    }

    // POST: Produccion/Recolecciones/Editar/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, Recoleccion recoleccion)
    {
        if (id != recoleccion.Id)
        {
            return NotFound();
        }

        ModelState.Remove(nameof(Recoleccion.Colaborador));
        ModelState.Remove(nameof(Recoleccion.Terreno));
        ModelState.Remove(nameof(Recoleccion.PeriodoProductivo));
        ModelState.Remove(nameof(Recoleccion.PeriodoTerreno));
        ValidarFecha(recoleccion);
        ValidarTarifa(recoleccion);

        if (ModelState.IsValid)
        {
            try
            {
                recoleccion.KgPorCajuela = 12.5m;

                var anterior = await _context.Recolecciones.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
                if (anterior is null) return NotFound();
                // El registro original conserva quién lo hizo; el formulario no lo envía.
                recoleccion.RegistradoPor = anterior.RegistradoPor;

                _context.Update(recoleccion);
                await _context.SaveChangesAsync();

                if (Resumen(anterior) != Resumen(recoleccion))
                    await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Recoleccion), recoleccion.Id.ToString(),
                        "Modificación de una recolección", Resumen(anterior), Resumen(recoleccion));

                TempData["Ok"] = $"Cambios guardados: {await DetalleAsync(recoleccion)}.";
                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!_context.Recolecciones.Any(e => e.Id == recoleccion.Id))
                {
                    return NotFound();
                }
                else
                {
                    throw;
                }
            }
            catch (DbUpdateException)
            {
                // Capturamos el error de base de datos también en la edición
                ModelState.AddModelError(string.Empty, "Error al actualizar: El terreno seleccionado no está asociado al período productivo seleccionado. Por favor, verifique la asignación.");
            }
        }

        await CargarListasAsync(recoleccion);
        return View(recoleccion);
    }


    // GET: Produccion/Recolecciones/Eliminar/5
    public async Task<IActionResult> Eliminar(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        var recoleccion = await _context.Recolecciones
            .Include(r => r.Colaborador)
            .Include(r => r.Terreno)
            .Include(r => r.PeriodoProductivo)
            .FirstOrDefaultAsync(m => m.Id == id);

        if (recoleccion == null)
        {
            return NotFound();
        }

        return View(recoleccion);
    }

    // POST: Produccion/Recolecciones/Eliminar/5
    [HttpPost, ActionName("Eliminar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarConfirmed(int id)
    {
        var recoleccion = await _context.Recolecciones.FindAsync(id);
        if (recoleccion != null)
        {
            var antes = Resumen(recoleccion);
            _context.Recolecciones.Remove(recoleccion);
            await _context.SaveChangesAsync();
            await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(Recoleccion), id.ToString(),
                "Eliminación de una recolección", antes);
            TempData["Ok"] = "Recolección eliminada correctamente.";
        }

        return RedirectToAction(nameof(Index));
    }

    // Una recolección no puede tener fecha futura.
    private void ValidarFecha(Recoleccion recoleccion)
    {
        if (recoleccion.Fecha.Date > DateTime.Today)
            ModelState.AddModelError(nameof(Recoleccion.Fecha), "La fecha de la recolección no puede ser futura.");
    }

    // Texto corto para el mensaje de confirmación: "12 cajuelas de Pepe el 03/12/2026 · ₡30 000 a pagar".
    private async Task<string> DetalleAsync(Recoleccion r)
    {
        var nombre = await _context.Colaboradores.Where(c => c.Id == r.ColaboradorId)
            .Select(c => c.Nombre).FirstOrDefaultAsync() ?? "el colaborador";
        return $"{r.Cajuelas:0.##} cajuelas de {nombre} el {r.Fecha:dd/MM/yyyy} · ₡{r.Cajuelas * r.TarifaCajuela:N0} a pagar";
    }

    // Toda recolección nueva o editada debe llevar el precio pagado por cajuela.
    private void ValidarTarifa(Recoleccion recoleccion)
    {
        if (recoleccion.TarifaCajuela <= 0)
            ModelState.AddModelError(nameof(Recoleccion.TarifaCajuela), "Escribe el precio que se paga por cajuela; debe ser mayor a cero.");
    }

    // Carga las listas desplegables del formulario; con la recolección, deja marcada la opción elegida.
    private async Task CargarListasAsync(Recoleccion? r = null)
    {
        ViewData["Colaboradores"] = new SelectList(
            await _context.Colaboradores.Where(c => c.Activo).OrderBy(c => c.Nombre).ToListAsync(),
            "Id", "Nombre", r?.ColaboradorId);

        ViewData["Terrenos"] = new SelectList(
            await _context.Terrenos.Where(t => t.Eliminado == false).OrderBy(t => t.Nombre).ToListAsync(),
            "Id", "Nombre", r?.TerrenoId);

        // Se muestra el nombre del período, no su número.
        ViewData["PeriodosProductivos"] = new SelectList(
            await _context.PeriodosProductivos.OrderByDescending(p => p.FechaInicio).ToListAsync(),
            "Id", "Nombre", r?.PeriodoProductivoId);
    }

    // GET: Produccion/Recolecciones/ConsultaPeriodo
    public async Task<IActionResult> ConsultaPeriodo(int? periodoId)
    {
        // Cargamos los períodos para el selector de filtro (se muestra el nombre, no el número)
        ViewData["PeriodosProductivos"] = new SelectList(
            await _context.PeriodosProductivos.OrderByDescending(p => p.FechaInicio).ToListAsync(),
            "Id", "Nombre", periodoId);

        var query = _context.Recolecciones
            .Include(r => r.Colaborador)
            .Include(r => r.Terreno)
            .Include(r => r.PeriodoProductivo)
            .AsQueryable();

        // Si el usuario seleccionó un período específico en el filtro, lo aplicamos
        if (periodoId.HasValue)
        {
            query = query.Where(r => r.PeriodoProductivoId == periodoId.Value);
        }

        var listaRecolecciones = await query.OrderByDescending(r => r.Fecha).ToListAsync();

        // Calculamos totales rápidos para mostrar en tarjetas resumen
        ViewBag.TotalCajuelas = listaRecolecciones.Sum(r => r.Cajuelas);
        ViewBag.TotalKilos = listaRecolecciones.Sum(r => r.PesoEstimadoKg);

        return View(listaRecolecciones);
    }



    // GET: Produccion/Recolecciones/CalcularPagos
    // Cada recolección se paga con el precio por cajuela que se anotó al registrarla.
    public async Task<IActionResult> CalcularPagos(DateTime? fechaInicio, DateTime? fechaFin)
    {
        // Sin fechas se muestra la semana en curso (de lunes a hoy).
        var hoy = DateTime.Today;
        var lunes = hoy.AddDays(-(((int)hoy.DayOfWeek + 6) % 7));
        var inicio = (fechaInicio ?? lunes).Date;
        var fin = (fechaFin ?? hoy).Date;
        if (fin < inicio) (inicio, fin) = (fin, inicio);
        var finExclusivo = fin.AddDays(1);

        var recolecciones = await _context.Recolecciones.AsNoTracking()
            .Where(r => r.Fecha >= inicio && r.Fecha < finExclusivo)
            .Select(r => new
            {
                r.ColaboradorId,
                Nombre = r.Colaborador.Nombre,
                r.Cajuelas,
                r.PesoEstimadoKg,
                r.TarifaCajuela,
                r.MontoPago
            })
            .ToListAsync();

        var model = new PagoRecoleccionesViewModel
        {
            FechaInicio = inicio,
            FechaFin = fin,
            Filas = recolecciones
                .GroupBy(r => new { r.ColaboradorId, r.Nombre })
                .Select(g =>
                {
                    var conPrecio = g.Where(r => r.TarifaCajuela > 0).ToList();
                    var cajuelasConPrecio = conPrecio.Sum(r => r.Cajuelas);
                    var monto = conPrecio.Sum(r => r.MontoPago);
                    return new PagoColaboradorFila
                    {
                        ColaboradorId = g.Key.ColaboradorId,
                        Nombre = g.Key.Nombre,
                        Recolecciones = g.Count(),
                        Cajuelas = g.Sum(r => r.Cajuelas),
                        Kilos = g.Sum(r => r.PesoEstimadoKg),
                        Monto = monto,
                        TarifaMinima = conPrecio.Count > 0 ? conPrecio.Min(r => r.TarifaCajuela) : 0,
                        TarifaMaxima = conPrecio.Count > 0 ? conPrecio.Max(r => r.TarifaCajuela) : 0,
                        TarifaPromedio = cajuelasConPrecio > 0 ? Math.Round(monto / cajuelasConPrecio, 2) : null,
                        SinPrecio = g.Count() - conPrecio.Count
                    };
                })
                .OrderBy(f => f.Nombre)
                .ToList()
        };

        return View(model);
    }
}
