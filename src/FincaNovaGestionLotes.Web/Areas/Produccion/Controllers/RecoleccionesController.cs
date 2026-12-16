using FincaNovaGestionLotes.Web.Areas.Produccion.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain.Produccion;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Produccion;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FincaNovaGestionLotes.Web.Areas.Produccion.Controllers;

[Area("Produccion")]
// El capataz registra y consulta; corregir, eliminar y ver totales es del administrador y el dueño.
[RequiereRol(Roles.Administrador, Roles.Duenio, Roles.Capataz)]
public class RecoleccionesController : Controller
{
    private readonly AppDbContext _context;
    private readonly IAuditService _audit;
    private readonly ControlProduccionService _control;
    private readonly ParametrosRecoleccion _parametros;

    public RecoleccionesController(AppDbContext context, IAuditService audit, ControlProduccionService control,
        IOptions<ParametrosRecoleccion> parametros)
    {
        _context = context;
        _audit = audit;
        _control = control;
        _parametros = parametros.Value;
    }

    // Datos de la recolección para el antes/después de la bitácora.
    private static string Resumen(Recoleccion r) =>
        $"Fecha: {r.Fecha:dd/MM/yyyy}{(r.Hora is { } h ? $" {h:HH:mm}" : "")}; Colaborador: {r.ColaboradorId}; Terreno: {r.TerrenoId}; Período: {r.PeriodoProductivoId}; Cajuelas: {r.Cajuelas:N2}; Precio por cajuela: ₡{r.TarifaCajuela:N2}";

    // GET: Produccion/Recolecciones
    public async Task<IActionResult> Index()
    {
        var recolecciones = await _context.Recolecciones
            .Include(r => r.Colaborador)
            .Include(r => r.Terreno)
            .Include(r => r.PeriodoProductivo)
            .OrderByDescending(r => r.Fecha)
            .ThenByDescending(r => r.Hora)
            .ThenByDescending(r => r.Id)
            .ToListAsync();
        return View(recolecciones);
    }

    // GET: Produccion/Recolecciones/Crear
    public async Task<IActionResult> Crear()
    {
        // Se propone el último precio usado; el usuario lo cambia si ese día se paga distinto.
        var ultimaTarifa = await _context.Recolecciones.AsNoTracking()
            .Where(r => r.TarifaCajuela > 0)
            .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id)
            .Select(r => (decimal?)r.TarifaCajuela)
            .FirstOrDefaultAsync();
        var form = new RecoleccionFormViewModel
        {
            Fecha = DateTime.Today,
            Hora = TimeOnly.FromDateTime(DateTime.Now),
            TarifaCajuela = ultimaTarifa
        };
        await CargarListasAsync(form);
        if (form.Periodos.Count == 1) form.PeriodoProductivoId = form.Periodos[0].Id;
        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(RecoleccionFormViewModel form)
    {
        await ValidarAsync(form, actual: null);

        if (ModelState.IsValid)
        {
            var usuario = HttpContext.Session.GetString("UsuarioNombre");
            var recoleccion = new Recoleccion { KgPorCajuela = 12.5m, CreadoPor = usuario, RegistradoPor = usuario ?? "Administrador" };
            form.CopiarA(recoleccion);
            _context.Add(recoleccion);

            if (await GuardarAsync((recoleccion.PeriodoProductivoId, recoleccion.TerrenoId)))
            {
                await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Recoleccion), recoleccion.Id.ToString(),
                    $"Registro de recolección de {Cajuelas(recoleccion.Cajuelas)}", valorNuevo: Resumen(recoleccion));

                TempData["Ok"] = $"Recolección guardada: {await DetalleAsync(recoleccion)}.";
                return RedirectToAction(nameof(Index));
            }
        }

        await CargarListasAsync(form);
        return View(form);
    }

    // GET: Produccion/Recolecciones/Editar/5
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Editar(int id)
    {
        if (await YaPagadaAsync(id)) return AvisoPagada();

        var recoleccion = await _context.Recolecciones.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (recoleccion is null) return NotFound();

        var form = RecoleccionFormViewModel.Desde(recoleccion);
        await CargarListasAsync(form, recoleccion);
        return View(form);
    }

    // POST: Produccion/Recolecciones/Editar/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Editar(int id, RecoleccionFormViewModel form)
    {
        if (id != form.Id) return NotFound();
        if (await YaPagadaAsync(id)) return AvisoPagada();

        var recoleccion = await _context.Recolecciones.FirstOrDefaultAsync(r => r.Id == id);
        if (recoleccion is null) return NotFound();

        await ValidarAsync(form, recoleccion);

        if (ModelState.IsValid)
        {
            var antes = Resumen(recoleccion);
            var claveAntes = (recoleccion.PeriodoProductivoId, recoleccion.TerrenoId);
            form.CopiarA(recoleccion);
            recoleccion.ModificadoPor = HttpContext.Session.GetString("UsuarioNombre");

            if (await GuardarAsync(claveAntes, (recoleccion.PeriodoProductivoId, recoleccion.TerrenoId)))
            {
                if (antes != Resumen(recoleccion))
                    await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Recoleccion), recoleccion.Id.ToString(),
                        "Modificación de una recolección", antes, Resumen(recoleccion));

                TempData["Ok"] = $"Cambios guardados: {await DetalleAsync(recoleccion)}.";
                return RedirectToAction(nameof(Index));
            }
        }

        await CargarListasAsync(form, await _context.Recolecciones.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id));
        return View(form);
    }

    // GET: Produccion/Recolecciones/Eliminar/5
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Eliminar(int? id)
    {
        if (id == null)
        {
            return NotFound();
        }

        if (await YaPagadaAsync(id.Value)) return AvisoPagada();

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
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> EliminarConfirmed(int id)
    {
        if (await YaPagadaAsync(id)) return AvisoPagada();

        var recoleccion = await _context.Recolecciones
            .Include(r => r.PeriodoProductivo)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (recoleccion != null)
        {
            if (recoleccion.PeriodoProductivo.Cerrado)
            {
                TempData["Error"] = $"El período «{recoleccion.PeriodoProductivo.Nombre}» está cerrado. Reábrelo en Períodos productivos para eliminar esta recolección.";
                return RedirectToAction(nameof(Index));
            }

            var antes = Resumen(recoleccion);
            // Eliminación lógica: queda en la base para la auditoría.
            recoleccion.Eliminado = true;
            recoleccion.ModificadoPor = HttpContext.Session.GetString("UsuarioNombre");
            if (await _control.GuardarAsync(new[] { (recoleccion.PeriodoProductivoId, recoleccion.TerrenoId) }) is { } problema)
            {
                TempData["Error"] = problema;
                return RedirectToAction(nameof(Index));
            }
            await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(Recoleccion), id.ToString(),
                "Eliminación de una recolección", antes);
            TempData["Ok"] = "Recolección eliminada correctamente.";
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Reglas de la recolección. Al editar, el período, la fecha, el lote y el colaborador solo se
    /// revisan si cambiaron: los registros antiguos se pueden completar (por ejemplo, con su precio).
    /// </summary>
    private async Task ValidarAsync(RecoleccionFormViewModel form, Recoleccion? actual)
    {
        if (form.Hora is null && (actual is null || actual.Hora is not null) && !ConErrores(nameof(form.Hora)))
            ModelState.AddModelError(nameof(form.Hora), "Indica la hora en que se entregó el café.");
        else if (form.Hora is { } hora && form.Fecha?.Date == DateTime.Today && hora > TimeOnly.FromDateTime(DateTime.Now.AddMinutes(5)) && DateTime.Now.AddMinutes(5).Date == DateTime.Today)
            ModelState.AddModelError(nameof(form.Hora), "La hora no puede ser futura.");

        if (form.ColaboradorId is { } colaboradorId && colaboradorId != actual?.ColaboradorId)
        {
            var colaborador = await _context.Colaboradores.AsNoTracking().Where(c => c.Id == colaboradorId)
                .Select(c => new { c.Nombre, c.Activo }).FirstOrDefaultAsync();
            if (colaborador is null)
                ModelState.AddModelError(nameof(form.ColaboradorId), "El colaborador elegido no existe.");
            else if (!colaborador.Activo)
                ModelState.AddModelError(nameof(form.ColaboradorId), $"{colaborador.Nombre} está inactivo; actívalo en Colaboradores o elige a otra persona.");
        }

        var periodo = form.PeriodoProductivoId is { } periodoId
            ? (await _control.PeriodosAsync(incluirId: periodoId)).FirstOrDefault(p => p.Id == periodoId)
            : null;
        if (form.PeriodoProductivoId is not null && periodo is null)
            ModelState.AddModelError(nameof(form.PeriodoProductivoId), "El período elegido no existe.");

        if (periodo is not null)
        {
            var cambioPeriodo = periodo.Id != actual?.PeriodoProductivoId;
            var cambioFecha = form.Fecha?.Date != actual?.Fecha.Date;
            var cambioLote = form.TerrenoId != actual?.TerrenoId;
            var cambioCafe = cambioPeriodo || cambioFecha || cambioLote
                             || form.ColaboradorId != actual?.ColaboradorId || form.Cajuelas != actual?.Cajuelas;

            if (periodo.Cerrado && cambioCafe)
                ModelState.AddModelError(nameof(form.PeriodoProductivoId),
                    $"El período «{periodo.Nombre}» está cerrado. Reábrelo en Períodos productivos o elige otro.");

            if ((cambioPeriodo || cambioFecha) && form.Fecha is { } fecha && !ConErrores(nameof(form.Fecha))
                && (fecha.Date < periodo.Inicio.Date || fecha.Date > periodo.Fin?.Date))
                ModelState.AddModelError(nameof(form.Fecha),
                    $"La fecha queda fuera del período «{periodo.Nombre}», que {periodo.Fechas}. Cambia la fecha, elige otro período o corrige las fechas del período.");

            if ((cambioPeriodo || cambioLote) && form.TerrenoId is { } terrenoId
                && await _control.ProblemaLoteAsync(terrenoId, periodo) is { } problema)
                ModelState.AddModelError(nameof(form.TerrenoId), problema);
        }

        // Tope diario por colaborador: evita cantidades imposibles (ej. 500 cajuelas de una persona en un día).
        if (form.ColaboradorId is { } idColaborador && form.Fecha is { } dia && form.Cajuelas is { } nuevas
            && !ConErrores(nameof(form.Cajuelas)))
        {
            var delDia = await _context.Recolecciones.AsNoTracking()
                .Where(r => r.Id != form.Id && r.ColaboradorId == idColaborador && r.Fecha == dia.Date)
                .SumAsync(r => (decimal?)r.Cajuelas) ?? 0;
            var maximo = _parametros.MaximoCajuelasDia;
            if (delDia + nuevas > maximo)
            {
                var disponibles = Math.Max(0, maximo - delDia);
                ModelState.AddModelError(nameof(form.Cajuelas),
                    (delDia > 0 ? $"Este colaborador ya entregó {delDia:0.##} cajuelas el {dia:dd/MM/yyyy}. " : "") +
                    $"Una persona no puede pasar de {maximo:0.##} cajuelas en un día; revisa la cantidad. " +
                    (disponibles > 0 ? $"Puedes registrar hasta {disponibles:0.##} más ese día." : "Ese día ya no admite más cajuelas."));
            }
        }

        if (ModelState.IsValid && form.Hora is { } h)
        {
            var cantidad = Math.Round(form.Cajuelas!.Value, 2);
            var momento = new TimeOnly(h.Hour, h.Minute);
            if (await _context.Recolecciones.AnyAsync(r => r.Id != form.Id && r.ColaboradorId == form.ColaboradorId
                    && r.Fecha == form.Fecha!.Value.Date && r.Hora == momento && r.Cajuelas == cantidad))
                ModelState.AddModelError(string.Empty, Duplicada);
        }
    }

    private const string Duplicada =
        "Esta recolección ya está registrada: el mismo colaborador ya tiene esa cantidad de cajuelas en la misma fecha y hora. Si es otra entrega, cambia la hora.";

    private bool ConErrores(string campo) => ModelState.TryGetValue(campo, out var e) && e.Errors.Count > 0;

    // Guarda si las cuentas de café cuadran; si no, deja el motivo en el formulario.
    private async Task<bool> GuardarAsync(params (int PeriodoId, int TerrenoId)[] afectados)
    {
        try
        {
            if (await _control.GuardarAsync(afectados) is not { } problema) return true;
            ModelState.AddModelError(string.Empty, problema);
        }
        catch (DbUpdateException ex)
        {
            // Dos envíos al mismo tiempo: el índice único de la base rechaza el segundo.
            ModelState.AddModelError(string.Empty, ex.InnerException?.Message.Contains("UX_Recolecciones_MismaEntrega") == true
                ? Duplicada
                : "No se pudo guardar la recolección. Revisa los datos e intenta de nuevo.");
        }
        return false;
    }

    private static string Cajuelas(decimal cantidad) => $"{cantidad:0.##} {(cantidad == 1 ? "cajuela" : "cajuelas")}";

    // Texto corto para el mensaje de confirmación: "12 cajuelas de Pepe el 03/12/2026 · ₡30 000 a pagar".
    private async Task<string> DetalleAsync(Recoleccion r)
    {
        var nombre = await _context.Colaboradores.Where(c => c.Id == r.ColaboradorId)
            .Select(c => c.Nombre).FirstOrDefaultAsync() ?? "el colaborador";
        return $"{Cajuelas(r.Cajuelas)} de {nombre} el {r.Fecha:dd/MM/yyyy} · ₡{r.Cajuelas * r.TarifaCajuela:N0} a pagar";
    }

    // Listas del formulario; al editar se incluyen los datos que ya tenía aunque estén inactivos o cerrados.
    private async Task CargarListasAsync(RecoleccionFormViewModel form, Recoleccion? actual = null)
    {
        ViewData["Colaboradores"] = new SelectList(
            (await _context.Colaboradores.AsNoTracking()
                .Where(c => c.Activo || c.Id == (actual == null ? 0 : actual.ColaboradorId))
                .OrderBy(c => c.Nombre).ToListAsync())
            .Select(c => new { c.Id, Nombre = c.Activo ? c.Nombre : c.Nombre + " (inactivo)" }),
            "Id", "Nombre", form.ColaboradorId);
        form.Periodos = await _control.PeriodosAsync(actual?.PeriodoProductivoId);
        form.Lotes = await _control.LotesAsync(actual?.TerrenoId);
    }

    // GET: Produccion/Recolecciones/ConsultaPeriodo
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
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



    // Una recolección que ya se le pagó al trabajador no se cambia ni se borra:
    // primero hay que anular el pago en Finanzas → Pagos a trabajadores.
    private Task<bool> YaPagadaAsync(int id) =>
        _context.PagoDetalles.AnyAsync(pd => pd.RecoleccionId == id);

    private IActionResult AvisoPagada()
    {
        TempData["Error"] = "Esa recolección ya se le pagó al trabajador. Para cambiarla o eliminarla, primero anula el pago en Finanzas → Pagos a trabajadores.";
        return RedirectToAction(nameof(Index));
    }

    // GET: Produccion/Recolecciones/CalcularPagos
    // El pago a trabajadores ahora está en Finanzas (recolección y labores, con registro de pagos).
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public IActionResult CalcularPagos(DateTime? fechaInicio, DateTime? fechaFin) =>
        RedirectToAction("Index", "PagosTrabajadores", new
        {
            area = "Finanzas",
            desde = fechaInicio?.ToString("yyyy-MM-dd"),
            hasta = fechaFin?.ToString("yyyy-MM-dd")
        });
}
