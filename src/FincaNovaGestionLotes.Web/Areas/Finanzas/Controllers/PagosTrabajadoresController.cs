using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Pagos;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Controllers;

/// <summary>
/// HU-34: lo que se le debe a cada trabajador día por día (recolección y labores)
/// y el registro de lo que ya se pagó.
/// </summary>
[Area("Finanzas")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class PagosTrabajadoresController : Controller
{
    private readonly AppDbContext _db;
    private readonly PagosTrabajadoresService _pagos;

    public PagosTrabajadoresController(AppDbContext db, PagosTrabajadoresService pagos)
    {
        _db = db;
        _pagos = pagos;
    }

    private string UsuarioActual => HttpContext.Session.GetString("UsuarioNombre") ?? "Administrador";

    [HttpGet]
    public async Task<IActionResult> Index(DateTime? desde, DateTime? hasta, int? colaboradorId, string? mostrar)
    {
        var rangoInvertido = desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date;
        if (rangoInvertido)
        {
            ModelState.AddModelError(nameof(hasta), "La fecha final no puede ser menor que la fecha inicial.");
            TempData["ErrorMessage"] = "La fecha final no puede ser menor que la fecha inicial.";
        }

        var vm = new PagosTrabajadoresViewModel
        {
            Desde = desde?.Date,
            Hasta = rangoInvertido ? desde?.Date : (hasta ?? DateTime.Today).Date,
            ColaboradorId = colaboradorId,
            Mostrar = mostrar is "pagados" or "todos" ? mostrar : "pendientes"
        };

        if (!rangoInvertido && vm.Hasta.HasValue)
        {
            var lineas = await _pagos.LineasAsync(vm.Desde, vm.Hasta, colaboradorId);
            lineas = vm.Mostrar switch
            {
                "pendientes" => lineas.Where(l => !l.Pagado).ToList(),
                "pagados" => lineas.Where(l => l.Pagado).ToList(),
                _ => lineas
            };

            vm.Grupos = lineas
                .GroupBy(l => new { l.ColaboradorId, l.Trabajador })
                .Select(g => new PagoTrabajadorGrupo
                {
                    ColaboradorId = g.Key.ColaboradorId,
                    Trabajador = g.Key.Trabajador,
                    Lineas = g.OrderBy(l => l.Fecha).ThenBy(l => l.Tipo).ToList()
                })
                .OrderBy(g => g.Trabajador)
                .ToList();

            var hastaExcl = vm.Hasta.Value.AddDays(1);
            vm.SinPrecio = await _db.Recolecciones.CountAsync(r => r.MontoPago <= 0
                && (vm.Desde == null || r.Fecha >= vm.Desde) && r.Fecha < hastaExcl
                && (colaboradorId == null || r.ColaboradorId == colaboradorId));

            vm.Pagos = await _pagos.PagosAsync(vm.Desde, vm.Hasta, colaboradorId);
        }

        vm.Trabajadores = (await _db.Colaboradores.AsNoTracking()
                .OrderBy(c => c.Nombre)
                .Select(c => new { c.Id, c.Nombre })
                .ToListAsync())
            .Select(c => (c.Id, c.Nombre))
            .ToList();

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarPago(int colaboradorId, string[]? claves, string? observaciones,
        DateTime? desde, DateTime? hasta, string? mostrar, int? filtroColaboradorId)
    {
        if (desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date)
        {
            TempData["ErrorMessage"] = "La fecha final no puede ser menor que la fecha inicial.";
            return RedirectToAction(nameof(Index), new
            {
                desde = desde.Value.ToString("yyyy-MM-dd"),
                hasta = hasta.Value.ToString("yyyy-MM-dd"),
                mostrar,
                colaboradorId = filtroColaboradorId
            });
        }

        var (pago, error) = await _pagos.RegistrarPagoAsync(colaboradorId, claves ?? Array.Empty<string>(), UsuarioActual, observaciones);
        if (error is not null)
            TempData["ErrorMessage"] = error;
        else
            TempData["SuccessMessage"] = $"Pago registrado: ₡{Math.Max(0m, pago!.MontoTotal):N2}. Esos trabajos ya aparecen como pagados.";

        return RedirectToAction(nameof(Index), new
        {
            desde = desde?.ToString("yyyy-MM-dd"),
            hasta = hasta?.ToString("yyyy-MM-dd"),
            mostrar,
            colaboradorId = filtroColaboradorId
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Anular(int id, DateTime? desde, DateTime? hasta, string? mostrar, int? filtroColaboradorId)
    {
        var error = await _pagos.AnularPagoAsync(id);
        if (error is not null)
            TempData["ErrorMessage"] = error;
        else
            TempData["SuccessMessage"] = "Pago anulado. Sus trabajos volvieron a «Por pagar».";

        return RedirectToAction(nameof(Index), new
        {
            desde = desde?.ToString("yyyy-MM-dd"),
            hasta = hasta?.ToString("yyyy-MM-dd"),
            mostrar,
            colaboradorId = filtroColaboradorId
        });
    }
}