using FincaNovaGestionLotes.Web.Areas.Finanzas.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Finanzas;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Archivos;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Controllers;

[Area("Finanzas")]
[RequiereRol(Roles.Administrador, Roles.Duenio)]
public class GastosController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IWebHostEnvironment _env;

    public GastosController(AppDbContext db, IAuditService audit, IWebHostEnvironment env)
    {
        _db = db;
        _audit = audit;
        _env = env;
    }

    private string UsuarioActual => HttpContext.Session.GetString("UsuarioNombre") ?? "Administrador";

    // Los comprobantes se guardan fuera de wwwroot: solo se descargan por la acción Comprobante.
    private string CarpetaComprobantes => Path.Combine(_env.ContentRootPath, "App_Data", "comprobantes");

    // HU-19: historial de gastos con filtro por fechas y categoría, y total gastado.
    [HttpGet]
    public async Task<IActionResult> Index(GastoFiltroViewModel filtro)
    {
        // La lista también muestra los anulados, marcados; el total no los suma.
        var query = _db.Gastos.IgnoreQueryFilters().AsNoTracking();

        // Con el rango al revés no se muestran datos: solo el aviso.
        var rangoInvalido = filtro.Desde.HasValue && filtro.Hasta.HasValue && filtro.Desde > filtro.Hasta;
        if (rangoInvalido)
        {
            ModelState.AddModelError(nameof(filtro.Hasta), "La fecha final no puede ser anterior a la inicial.");
            query = query.Where(g => false);
        }

        if (filtro.Desde.HasValue)
            query = query.Where(g => g.Fecha >= filtro.Desde.Value.Date);

        if (filtro.Hasta.HasValue)
            query = query.Where(g => g.Fecha <= filtro.Hasta.Value.Date);

        if (filtro.CategoriaId.HasValue)
            query = query.Where(g => g.CategoriaGastoId == filtro.CategoriaId.Value);

        filtro.TotalGastado = await query.Where(g => !g.Anulado).SumAsync(g => (decimal?)g.Monto) ?? 0;
        filtro.Anulados = await query.CountAsync(g => g.Anulado);

        var (resultados, paginacion) = await query
            .OrderByDescending(g => g.Fecha)
            .ThenByDescending(g => g.Id)
            .Select(g => new GastoListItemViewModel
            {
                Id = g.Id,
                Fecha = g.Fecha,
                Descripcion = g.Descripcion,
                Proveedor = g.Proveedor,
                Categoria = g.CategoriaGasto.Nombre,
                Terreno = g.Terreno != null ? g.Terreno.Codigo + " · " + g.Terreno.Nombre : null,
                Monto = g.Monto,
                TieneComprobante = g.AdjuntoRuta != null,
                Anulado = g.Anulado,
                MotivoAnulacion = g.MotivoAnulacion,
                AnuladoPor = g.AnuladoPor,
                FechaAnulacion = g.FechaAnulacion
            })
            .PaginarAsync(filtro.Pagina);

        filtro.Resultados = resultados;
        filtro.Paginacion = paginacion;
        filtro.Categorias = await _db.CategoriasGasto.AsNoTracking()
            .OrderBy(c => c.Nombre)
            .Select(c => new SelectListItem(c.Nombre, c.Id.ToString()))
            .ToListAsync();
        return View(filtro);
    }

    [HttpGet]
    public async Task<IActionResult> Crear()
    {
        var model = new GastoFormViewModel();
        await CargarOpcionesAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(GastoFormViewModel model)
    {
        await ValidarAsync(model, actual: null);

        if (!ModelState.IsValid)
        {
            await CargarOpcionesAsync(model);
            return View(model);
        }

        var gasto = new Gasto
        {
            Fecha = model.Fecha!.Value.Date,
            Monto = model.Monto!.Value,
            CategoriaGastoId = model.CategoriaGastoId!.Value,
            TerrenoId = model.TerrenoId,
            PeriodoProductivoId = model.PeriodoProductivoId,
            Descripcion = model.Descripcion.Trim(),
            Proveedor = model.Proveedor?.Trim(),
            RegistradoPor = UsuarioActual,
            CreadoPor = UsuarioActual
        };

        string? archivoGuardado = null;
        if (model.Comprobante is { Length: > 0 })
            archivoGuardado = await GuardarComprobanteAsync(model.Comprobante, gasto);

        try
        {
            _db.Gastos.Add(gasto);
            await _db.SaveChangesAsync();
        }
        catch
        {
            // Si no se pudo guardar el gasto, no se deja el archivo huérfano.
            BorrarArchivo(archivoGuardado);
            throw;
        }

        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Gasto), gasto.Id.ToString(),
            $"Gasto de ₡{gasto.Monto:N2}: {gasto.Descripcion}" +
            (gasto.AdjuntoRuta is null ? "" : " (con comprobante)"),
            valorNuevo: $"CategoriaGastoId={gasto.CategoriaGastoId}; Monto={gasto.Monto:0.##}");

        TempData["Ok"] = "Gasto registrado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var gasto = await _db.Gastos.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id);
        if (gasto is null) return NotFound();

        var model = new GastoFormViewModel
        {
            Id = gasto.Id,
            Fecha = gasto.Fecha,
            Monto = gasto.Monto,
            CategoriaGastoId = gasto.CategoriaGastoId,
            TerrenoId = gasto.TerrenoId,
            PeriodoProductivoId = gasto.PeriodoProductivoId,
            Descripcion = gasto.Descripcion,
            Proveedor = gasto.Proveedor,
            ComprobanteActual = gasto.AdjuntoNombreOriginal
        };
        await CargarOpcionesAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(int id, GastoFormViewModel model)
    {
        if (id != model.Id) return NotFound();

        var gasto = await _db.Gastos.FirstOrDefaultAsync(g => g.Id == id);
        if (gasto is null) return NotFound();

        await ValidarAsync(model, gasto);

        if (!ModelState.IsValid)
        {
            model.ComprobanteActual = gasto.AdjuntoNombreOriginal;
            await CargarOpcionesAsync(model);
            return View(model);
        }

        var anterior = $"Monto={gasto.Monto:0.##}; CategoriaGastoId={gasto.CategoriaGastoId}; Descripcion={gasto.Descripcion}";
        var archivoAnterior = gasto.AdjuntoRuta;

        gasto.Fecha = model.Fecha!.Value.Date;
        gasto.Monto = model.Monto!.Value;
        gasto.CategoriaGastoId = model.CategoriaGastoId!.Value;
        gasto.TerrenoId = model.TerrenoId;
        gasto.PeriodoProductivoId = model.PeriodoProductivoId;
        gasto.Descripcion = model.Descripcion.Trim();
        gasto.Proveedor = model.Proveedor?.Trim();
        gasto.ModificadoPor = UsuarioActual;
        gasto.FechaModificacion = DateTime.Now;

        string? archivoNuevo = null;
        var reemplazaArchivo = false;

        if (model.Comprobante is { Length: > 0 })
        {
            archivoNuevo = await GuardarComprobanteAsync(model.Comprobante, gasto);
            reemplazaArchivo = true;
        }
        else if (model.QuitarComprobante && gasto.AdjuntoRuta is not null)
        {
            gasto.AdjuntoNombreOriginal = null;
            gasto.AdjuntoRuta = null;
            gasto.AdjuntoTipoContenido = null;
            gasto.AdjuntoTamanoBytes = null;
            reemplazaArchivo = true;
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch
        {
            BorrarArchivo(archivoNuevo);
            throw;
        }

        // Solo cuando el cambio ya quedó guardado se elimina el archivo anterior.
        if (reemplazaArchivo) BorrarArchivo(archivoAnterior);

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Gasto), gasto.Id.ToString(),
            $"Actualización del gasto «{gasto.Descripcion}»",
            valorAnterior: anterior,
            valorNuevo: $"Monto={gasto.Monto:0.##}; CategoriaGastoId={gasto.CategoriaGastoId}; Descripcion={gasto.Descripcion}");

        TempData["Ok"] = "Gasto actualizado correctamente.";
        return RedirectToAction(nameof(Index));
    }

    // HU-52: descarga del comprobante adjunto.
    [HttpGet]
    public async Task<IActionResult> Comprobante(int id)
    {
        // El comprobante de un gasto anulado se conserva y se puede descargar.
        var gasto = await _db.Gastos.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => new { g.AdjuntoRuta, g.AdjuntoNombreOriginal, g.AdjuntoTipoContenido })
            .FirstOrDefaultAsync();

        if (gasto?.AdjuntoRuta is null) return NotFound();

        // GetFileName evita que una ruta guardada pueda salirse de la carpeta de comprobantes.
        var ruta = Path.Combine(CarpetaComprobantes, Path.GetFileName(gasto.AdjuntoRuta));
        if (!System.IO.File.Exists(ruta)) return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(ruta, gasto.AdjuntoTipoContenido ?? "application/octet-stream",
            gasto.AdjuntoNombreOriginal);
    }

    // Reglas que no caben en las anotaciones del modelo.
    private async Task ValidarAsync(GastoFormViewModel model, Gasto? actual)
    {
        if (model.CategoriaGastoId is { } categoriaId &&
            !await _db.CategoriasGasto.AnyAsync(c => c.Id == categoriaId && c.Activo))
            ModelState.AddModelError(nameof(model.CategoriaGastoId), "La categoría seleccionada no existe.");

        if (model.TerrenoId is { } terrenoId &&
            !await _db.Terrenos.AnyAsync(t => t.Id == terrenoId && !t.Eliminado))
            ModelState.AddModelError(nameof(model.TerrenoId), "La finca o lote seleccionado no existe.");

        await ValidarPeriodoAsync(model, actual);

        var errorComprobante = await ValidadorArchivos.ValidarAsync(model.Comprobante, "El comprobante");
        if (errorComprobante is not null)
            ModelState.AddModelError(nameof(model.Comprobante), errorComprobante);
    }

    // El gasto debe calzar con su período: si no, el costo por cajuela sale mal.
    // Al editar solo se revisa lo que cambió, para poder corregir gastos viejos.
    private async Task ValidarPeriodoAsync(GastoFormViewModel model, Gasto? actual)
    {
        var mismoPeriodo = actual is not null && actual.PeriodoProductivoId == model.PeriodoProductivoId;

        // Sacar un gasto de un período cerrado también cambia sus cuentas.
        if (!mismoPeriodo && actual?.PeriodoProductivoId is { } anteriorId &&
            await _db.PeriodosProductivos.Where(p => p.Id == anteriorId && p.Cerrado).Select(p => p.Nombre).FirstOrDefaultAsync() is { } cerrado)
        {
            ModelState.AddModelError(nameof(model.PeriodoProductivoId),
                $"Este gasto es de «{cerrado}», que ya está cerrado. Reábrelo en Períodos productivos para cambiarlo.");
            return;
        }

        if (model.PeriodoProductivoId is not { } periodoId) return;

        var periodo = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => p.Id == periodoId)
            .Select(p => new { p.Nombre, p.FechaInicio, p.FechaFin, p.Cerrado })
            .FirstOrDefaultAsync();
        if (periodo is null)
        {
            ModelState.AddModelError(nameof(model.PeriodoProductivoId), "El período seleccionado no existe.");
            return;
        }

        if (!mismoPeriodo && periodo.Cerrado)
            ModelState.AddModelError(nameof(model.PeriodoProductivoId),
                $"El período «{periodo.Nombre}» está cerrado. Reábrelo en Períodos productivos, elige otro o deja el gasto sin período.");

        if (model.Fecha is { } fecha)
        {
            var mismaFecha = mismoPeriodo && fecha.Date == actual!.Fecha.Date;

            if (!mismaFecha && fecha.Date >= Validaciones.FechaMinima && fecha.Date < periodo.FechaInicio.Date)
                ModelState.AddModelError(nameof(model.Fecha),
                    $"La fecha es anterior al período «{periodo.Nombre}», que empieza el {periodo.FechaInicio:dd/MM/yyyy}.");

            if (!mismaFecha && periodo.FechaFin is { } finPeriodo && fecha.Date > finPeriodo.Date)
                ModelState.AddModelError(nameof(model.Fecha),
                    $"La fecha no puede ser posterior al cierre del período «{periodo.Nombre}» ({finPeriodo:dd/MM/yyyy}).");
        }

        // Vale el lote que participa, su finca, o cualquier lote de una finca que participa.
        if (model.TerrenoId is { } terrenoId && !(mismoPeriodo && terrenoId == actual!.TerrenoId) &&
            !await _db.PeriodosTerrenos.AnyAsync(pt => pt.PeriodoProductivoId == periodoId &&
                (pt.TerrenoId == terrenoId || pt.Terreno.FincaPadreId == terrenoId ||
                 pt.Terreno.Lotes.Any(l => l.Id == terrenoId))))
            ModelState.AddModelError(nameof(model.TerrenoId),
                $"Esa finca o lote no participa en «{periodo.Nombre}». Elige otro o deja el gasto como general.");
    }

    // Para gastos anotados por error: no se borra, queda anulado con su motivo y su comprobante.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Anular(int id, string? motivo)
    {
        var gasto = await _db.Gastos.IgnoreQueryFilters()
            .Include(g => g.PeriodoProductivo).Include(g => g.CategoriaGasto)
            .FirstOrDefaultAsync(g => g.Id == id);
        if (gasto is null) return NotFound();

        motivo = motivo?.ReplaceLineEndings(" ").Trim();
        var error = gasto.Anulado ? "Ese gasto ya estaba anulado."
            : gasto.PeriodoProductivo is { Cerrado: true } periodo
                ? $"Este gasto es de «{periodo.Nombre}», que ya está cerrado. Reábrelo en Períodos productivos para anularlo."
            : Validaciones.ErrorMotivoAnulacion(motivo);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }

        // La anulación y su registro en la bitácora se guardan juntos.
        await using var transaccion = await _db.Database.BeginTransactionAsync();
        gasto.Anular(motivo!, UsuarioActual);
        await _db.SaveChangesAsync();
        await _audit.RegistrarAsync(AccionAuditoria.Anular, nameof(Gasto), id.ToString(),
            $"Anulación del gasto «{gasto.Descripcion}» de ₡{gasto.Monto:N2}",
            valorAnterior: $"Fecha: {gasto.Fecha:dd/MM/yyyy}; Monto: ₡{gasto.Monto:N2}; Categoría: {gasto.CategoriaGasto.Nombre}; " +
                           $"Proveedor: {gasto.Proveedor ?? "—"}",
            valorNuevo: $"Anulado. Motivo: {motivo}");
        await transaccion.CommitAsync();

        TempData["Ok"] = $"Se anuló el gasto «{gasto.Descripcion}» de ₡{gasto.Monto:N2}. Ya no cuenta en los reportes.";
        return RedirectToAction(nameof(Index));
    }

    // Guarda el archivo con un nombre interno aleatorio y anota sus datos en el gasto.
    private async Task<string> GuardarComprobanteAsync(IFormFile archivo, Gasto gasto)
    {
        Directory.CreateDirectory(CarpetaComprobantes);

        var extension = Path.GetExtension(archivo.FileName).ToLowerInvariant();
        var nombreInterno = $"{Guid.NewGuid():N}{extension}";

        await using (var destino = System.IO.File.Create(Path.Combine(CarpetaComprobantes, nombreInterno)))
        {
            await archivo.CopyToAsync(destino);
        }

        var nombreOriginal = Path.GetFileName(archivo.FileName);
        gasto.AdjuntoNombreOriginal = nombreOriginal.Length > 255 ? nombreOriginal[..255] : nombreOriginal;
        gasto.AdjuntoRuta = nombreInterno;
        gasto.AdjuntoTipoContenido = ValidadorArchivos.TipoContenido(extension);
        gasto.AdjuntoTamanoBytes = archivo.Length;

        return nombreInterno;
    }

    private void BorrarArchivo(string? nombreInterno)
    {
        if (string.IsNullOrEmpty(nombreInterno)) return;

        var ruta = Path.Combine(CarpetaComprobantes, Path.GetFileName(nombreInterno));
        if (System.IO.File.Exists(ruta)) System.IO.File.Delete(ruta);
    }

    private async Task CargarOpcionesAsync(GastoFormViewModel model)
    {
        model.Categorias = await _db.CategoriasGasto.AsNoTracking()
            .Where(c => c.Activo)
            .OrderBy(c => c.Nombre)
            .Select(c => new SelectListItem(c.Nombre, c.Id.ToString()))
            .ToListAsync();

        model.Terrenos = await _db.Terrenos.AsNoTracking()
            .Where(t => !t.Eliminado)
            .OrderBy(t => t.Codigo)
            .Select(t => new SelectListItem(t.Codigo + " · " + t.Nombre, t.Id.ToString()))
            .ToListAsync();

        model.Periodos = await _db.PeriodosProductivos.AsNoTracking()
            .Where(p => !p.Cerrado || p.Id == model.PeriodoProductivoId)
            .OrderByDescending(p => p.FechaInicio)
            .Select(p => new SelectListItem(p.Nombre, p.Id.ToString()))
            .ToListAsync();
    }
}