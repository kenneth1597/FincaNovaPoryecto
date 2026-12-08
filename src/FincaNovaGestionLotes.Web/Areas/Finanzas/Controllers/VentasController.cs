using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Finanzas;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Ventas;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Controllers;

[Area("Finanzas")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class VentasController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly DisponibilidadCafeService _disponible;

    public VentasController(AppDbContext db, IAuditService audit, DisponibilidadCafeService disponible)
    {
        _db = db;
        _audit = audit;
        _disponible = disponible;
    }

    private string UsuarioActual => HttpContext.Session.GetString("UsuarioNombre") ?? "Administrador";

    // HU-20: historial de ventas de café con filtro por fechas y total vendido.
    [HttpGet]
    public async Task<IActionResult> Index(VentaFiltroViewModel filtro)
    {
        var query = _db.Ventas.IgnoreQueryFilters().AsNoTracking();

        var rangoInvalido = filtro.Desde.HasValue && filtro.Hasta.HasValue && filtro.Desde > filtro.Hasta;
        if (rangoInvalido)
        {
            ModelState.AddModelError(nameof(filtro.Hasta), "La fecha final no puede ser anterior a la inicial.");
            query = query.Where(v => false);
        }

        if (filtro.Desde.HasValue)
            query = query.Where(v => v.Fecha >= filtro.Desde.Value.Date);

        if (filtro.Hasta.HasValue)
            query = query.Where(v => v.Fecha <= filtro.Hasta.Value.Date);

        var totalActivas = await query.Where(v => !v.Anulado).SumAsync(v => (decimal?)v.Total) ?? 0;
        filtro.TotalVendido = Math.Max(0m, totalActivas);
        filtro.Anuladas = await query.CountAsync(v => v.Anulado);

        var (resultados, paginacion) = await query
            .OrderByDescending(v => v.Fecha)
            .ThenByDescending(v => v.Id)
            .Select(v => new VentaListItemViewModel
            {
                Id = v.Id,
                Fecha = v.Fecha,
                Comprador = v.Comprador,
                Cantidad = v.Cantidad,
                Unidad = v.Unidad,
                TipoCafe = v.TipoCafe,
                PrecioUnitario = v.PrecioUnitario,
                Total = v.Total < 0 ? 0 : v.Total,
                Periodo = v.PeriodoProductivo != null ? v.PeriodoProductivo.Nombre : null,
                Anulado = v.Anulado,
                MotivoAnulacion = v.MotivoAnulacion,
                AnuladoPor = v.AnuladoPor,
                FechaAnulacion = v.FechaAnulacion
            })
            .PaginarAsync(filtro.Pagina);

        filtro.Resultados = resultados;
        filtro.Paginacion = paginacion;
        return View(filtro);
    }

    [HttpGet]
    public async Task<IActionResult> Crear()
    {
        var model = new VentaFormViewModel();
        await CargarPeriodosAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(VentaFormViewModel model)
    {
        await using var transaccion = await _db.Database.BeginTransactionAsync();
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Cafe);

        await ValidarAsync(model, actual: null);

        if (!ModelState.IsValid)
        {
            await CargarPeriodosAsync(model);
            return View(model);
        }

        var venta = new Venta
        {
            Fecha = model.Fecha!.Value.Date,
            Comprador = model.Comprador.Trim(),
            Cantidad = model.Cantidad!.Value,
            Unidad = model.Unidad,
            TipoCafe = model.TipoCafe,
            PrecioUnitario = model.PrecioUnitario!.Value,
            PeriodoProductivoId = model.PeriodoProductivoId,
            Observaciones = model.Observaciones?.Trim(),
            RegistradoPor = UsuarioActual,
            CreadoPor = UsuarioActual
        };

        _db.Ventas.Add(venta);
        await _db.SaveChangesAsync();
        await transaccion.CommitAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Venta), venta.Id.ToString(),
            $"Venta de {venta.Cantidad:0.##} {venta.Unidad.ToString().ToLower()}(s) de café a {venta.Comprador}",
            valorNuevo: $"PrecioUnitario={venta.PrecioUnitario:0.##}");

        TempData["Ok"] = $"Venta a {venta.Comprador} registrada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var venta = await _db.Ventas.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);
        if (venta is null) return NotFound();

        var model = new VentaFormViewModel
        {
            Id = venta.Id,
            Fecha = venta.Fecha,
            Comprador = venta.Comprador,
            Cantidad = venta.Cantidad,
            Unidad = venta.Unidad,
            TipoCafe = venta.TipoCafe,
            PrecioUnitario = venta.PrecioUnitario,
            PeriodoProductivoId = venta.PeriodoProductivoId,
            Observaciones = venta.Observaciones
        };
        await CargarPeriodosAsync(model, venta.PeriodoProductivoId);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, VentaFormViewModel model)
    {
        if (id != model.Id) return NotFound();

        await using var transaccion = await _db.Database.BeginTransactionAsync();
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Cafe);

        var venta = await _db.Ventas.FirstOrDefaultAsync(v => v.Id == id);
        if (venta is null) return NotFound();

        await ValidarAsync(model, venta);

        if (!ModelState.IsValid)
        {
            await CargarPeriodosAsync(model, venta.PeriodoProductivoId);
            return View(model);
        }

        var anterior = $"Cantidad={venta.Cantidad:0.##}; PrecioUnitario={venta.PrecioUnitario:0.##}; Comprador={venta.Comprador}";

        venta.Fecha = model.Fecha!.Value.Date;
        venta.Comprador = model.Comprador.Trim();
        venta.Cantidad = model.Cantidad!.Value;
        venta.Unidad = model.Unidad;
        venta.TipoCafe = model.TipoCafe;
        venta.PrecioUnitario = model.PrecioUnitario!.Value;
        venta.PeriodoProductivoId = model.PeriodoProductivoId;
        venta.Observaciones = model.Observaciones?.Trim();
        venta.ModificadoPor = UsuarioActual;
        venta.FechaModificacion = DateTime.Now;

        await _db.SaveChangesAsync();
        await transaccion.CommitAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Venta), venta.Id.ToString(),
            $"Actualización de la venta a {venta.Comprador}",
            valorAnterior: anterior,
            valorNuevo: $"Cantidad={venta.Cantidad:0.##}; PrecioUnitario={venta.PrecioUnitario:0.##}; Comprador={venta.Comprador}");

        TempData["Ok"] = "Venta actualizada correctamente.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidarAsync(VentaFormViewModel model, Venta? actual)
    {
        if (model.Cantidad is < 0)
            ModelState.AddModelError(nameof(model.Cantidad), "La cantidad no puede ser negativa.");

        if (model.PrecioUnitario is < 0)
            ModelState.AddModelError(nameof(model.PrecioUnitario), "El precio unitario no puede ser negativo.");

        await ValidarDisponibleAsync(model);

        if (model.PeriodoProductivoId is not { } periodoId) return;

        var periodo = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => p.Id == periodoId)
            .Select(p => new { p.Nombre, p.FechaInicio, p.Cerrado })
            .FirstOrDefaultAsync();

        if (periodo is null)
        {
            ModelState.AddModelError(nameof(model.PeriodoProductivoId), "El período seleccionado no existe.");
            return;
        }

        var cambioPeriodo = periodoId != actual?.PeriodoProductivoId;
        if (periodo.Cerrado && cambioPeriodo)
        {
            ModelState.AddModelError(nameof(model.PeriodoProductivoId),
                $"El período «{periodo.Nombre}» está cerrado y no admite ventas nuevas en él.");
            return;
        }

        if (model.Fecha is { } fecha && fecha.Date >= Validaciones.FechaMinima && fecha.Date < periodo.FechaInicio.Date &&
            !(periodoId == actual?.PeriodoProductivoId && fecha.Date == actual.Fecha.Date))
        {
            ModelState.AddModelError(nameof(model.Fecha),
                $"No se puede vender café de «{periodo.Nombre}» antes de que empiece ({periodo.FechaInicio:dd/MM/yyyy}).");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Anular(int id, string? motivo)
    {
        await using var transaccion = await _db.Database.BeginTransactionAsync();
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Cafe);

        var venta = await _db.Ventas.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == id);
        if (venta is null) return NotFound();

        motivo = motivo?.ReplaceLineEndings(" ").Trim();
        if ((venta.Anulado ? "Esa venta ya estaba anulada." : Validaciones.ErrorMotivoAnulacion(motivo)) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }

        venta.Anular(motivo!, UsuarioActual);
        await _db.SaveChangesAsync();
        await _audit.RegistrarAsync(AccionAuditoria.Anular, nameof(Venta), id.ToString(),
            $"Anulación de la venta a {venta.Comprador} por ₡{Math.Max(0m, venta.Total):N2}",
            valorAnterior: $"Fecha: {venta.Fecha:dd/MM/yyyy}; Comprador: {venta.Comprador}; Cantidad: {venta.Cantidad:0.##} {venta.Unidad}; " +
                           $"Tipo: {Ui.TipoCafeTexto(venta.TipoCafe)}; Precio: ₡{venta.PrecioUnitario:N2}; Total: ₡{Math.Max(0m, venta.Total):N2}",
            valorNuevo: $"Anulada. Motivo: {motivo}");
        await transaccion.CommitAsync();

        TempData["Ok"] = $"Se anuló la venta a {venta.Comprador} del {venta.Fecha:dd/MM/yyyy}. Ese café vuelve a quedar disponible.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidarDisponibleAsync(VentaFormViewModel model)
    {
        if (model.Fecha is null || model.Cantidad is not { } cantidad || cantidad <= 0) return;

        var d = await _disponible.CalcularAsync(model.TipoCafe, model.Unidad, model.PeriodoProductivoId, model.Fecha.Value, model.Id);
        if (d.Error is not null)
        {
            ModelState.AddModelError(nameof(model.Unidad), d.Error);
            return;
        }
        if (cantidad > d.Disponible)
        {
            ModelState.AddModelError(nameof(model.Cantidad), d.Disponible <= 0
                ? $"No hay café para vender. {d.Resumen}"
                : $"No puedes vender más de {d.Disponible:#,##0.##} {d.Unidad}. {d.Resumen}");
            return;
        }

        model.PeriodoProductivoId ??= d.PeriodoId;
    }

    [HttpGet]
    public async Task<IActionResult> Disponible(TipoCafeVenta tipo, UnidadVentaCafe unidad, int? periodoId, DateTime? fecha, int id = 0)
    {
        var d = await _disponible.CalcularAsync(tipo, unidad, periodoId, fecha ?? DateTime.Today, id);
        var disponibleSeguro = Math.Max(0m, d.Disponible);
        return Json(new { disponible = disponibleSeguro, unidad = d.Unidad, texto = d.Error ?? d.Resumen, error = d.Error is not null });
    }

    private async Task CargarPeriodosAsync(VentaFormViewModel model, int? incluirId = null)
    {
        model.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => !p.Cerrado || p.Id == incluirId)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new SelectListItem(p.Nombre, p.Id.ToString()))
            .ToListAsync();
    }
}