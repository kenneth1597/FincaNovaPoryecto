using FincaNovaGestionLotes.Web.Areas.Enfermedades.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Enfermedades;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Inventario;
using Microsoft.AspNetCore.Mvc;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Areas.Enfermedades.Controllers;

[Area("Enfermedades")]
public class EnfermedadesController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IInventarioService _inventario;

    public EnfermedadesController(
        AppDbContext db,
        IAuditService audit,
        IInventarioService inventario)
    {
        _db = db;
        _audit = audit;
        _inventario = inventario;
    }

    private string? NombreUsuario => HttpContext.Session.GetString("UsuarioNombre");

    /// <summary>Casos que repiten una enfermedad ya registrada antes en el mismo lote (en todo el historial).</summary>
    private async Task<HashSet<int>> RecurrentesAsync(int? terrenoId = null)
    {
        var casos = await _db.Enfermedades.AsNoTracking()
            .Where(e => terrenoId == null || e.TerrenoId == terrenoId)
            .Select(e => new { e.Id, e.TerrenoId, e.Nombre, e.FechaDeteccion })
            .ToListAsync();

        return casos
            .GroupBy(e => (e.TerrenoId, Nombre: e.Nombre.Trim().ToLowerInvariant()))
            .SelectMany(g => g.OrderBy(e => e.FechaDeteccion).ThenBy(e => e.Id).Skip(1))
            .Select(e => e.Id)
            .ToHashSet();
    }

    private void ValidarSeveridad(string? severidad, string? anterior = null)
    {
        if (!string.IsNullOrWhiteSpace(severidad) && severidad != anterior && !CatalogoEnfermedades.Severidades.Contains(severidad))
            ModelState.AddModelError("Severidad", "Elige la severidad: Leve, Moderada o Grave.");
    }

    private async Task<List<InsumoTratamientoOpcion>> InsumosDisponiblesAsync()
    {
        var insumos = await _db.Insumos.AsNoTracking()
            .Where(i => i.Activo)
            .OrderBy(i => i.Nombre)
            .Select(i => new InsumoTratamientoOpcion
            {
                Id = i.Id,
                Nombre = i.Nombre,
                Unidad = i.UnidadMedida.Nombre,
                StockActual = i.StockActual
            })
            .ToListAsync();

        var vencimientos = await _inventario.VencimientosAsync();
        foreach (var i in insumos)
            i.Vencido = vencimientos.TryGetValue(i.Id, out var v) && v.Vencido;
        return insumos;
    }


    [HttpGet]
    public async Task<IActionResult> Index(EnfermedadFiltroViewModel filtro)
    {
        var query = _db.Enfermedades
            .AsNoTracking()
            .Include(e => e.Terreno)
            .AsQueryable();

        if (filtro.TerrenoId.HasValue)
            query = query.Where(e => e.TerrenoId == filtro.TerrenoId.Value);

        if (!string.IsNullOrWhiteSpace(filtro.Nombre))
        {
            var nombre = filtro.Nombre.Trim();

            query = query.Where(e =>
                EF.Functions.Collate(e.Nombre, Validaciones.SinTildes).Contains(nombre));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Severidad))
        {
            query = query.Where(e =>
                e.Severidad == filtro.Severidad);
        }

        if (filtro.Estado == "Abiertas")
            query = query.Where(e => e.Estado != EstadoEnfermedad.Cerrada);
        else if (filtro.Estado == "Cerradas")
            query = query.Where(e => e.Estado == EstadoEnfermedad.Cerrada);

        if (filtro.Desde.HasValue)
        {
            query = query.Where(e =>
                e.FechaDeteccion >= filtro.Desde.Value);
        }

        if (filtro.Hasta.HasValue)
        {
            var hasta = filtro.Hasta.Value.Date.AddDays(1);

            query = query.Where(e =>
                e.FechaDeteccion < hasta);
        }

        var enfermedades = await query
            .OrderByDescending(e => e.FechaDeteccion)
            .ToListAsync();

        // Sobre todo el historial, no sobre lo filtrado: si no, al filtrar por fechas desaparecían las recurrencias.
        var recurrentes = await RecurrentesAsync();

        filtro.Resultados = enfermedades
            .Select(e => new EnfermedadListaViewModel
            {
                Id = e.Id,
                TerrenoId = e.TerrenoId,
                TerrenoCodigo = e.Terreno.Codigo,
                Nombre = e.Nombre,
                FechaDeteccion = e.FechaDeteccion,
                Severidad = e.Severidad,
                Descripcion = e.Descripcion,
                Atendida = e.Atendida,
                EsRecurrencia = recurrentes.Contains(e.Id),
                Estado = e.Estado
            })
            .ToList();

        var (paginaEnfermedades, infoEnfermedades) = filtro.Resultados.Paginar(filtro.Pagina);
        filtro.Resultados = paginaEnfermedades;
        filtro.Paginacion = infoEnfermedades;

        filtro.Terrenos = await ObtenerTerrenosAsync();

        return View(filtro);
    }


    [HttpGet]
    public async Task<IActionResult> Crear(int? terrenoId = null)
    {
        var model = new EnfermedadCrearViewModel
        {
            TerrenoId = terrenoId ?? 0,
            Terrenos = await ObtenerTerrenosAsync()
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(EnfermedadCrearViewModel model)
    {
        model.Terrenos = await ObtenerTerrenosAsync();

        ValidarSeveridad(model.Severidad);

        if (ModelState[nameof(model.TerrenoId)]?.Errors.Count is null or 0 && !await _db.Terrenos.AnyAsync(
                l => l.Id == model.TerrenoId && !l.Eliminado))
        {
            ModelState.AddModelError(
                nameof(model.TerrenoId),
                model.TerrenoId == 0 ? "Selecciona la finca o el lote." : "La finca o el lote seleccionado no existe.");
        }

        if (!string.IsNullOrWhiteSpace(model.Nombre) && !CatalogoEnfermedades.Existe(model.Nombre))
        {
            ModelState.AddModelError(
                nameof(model.Nombre),
                "Selecciona una enfermedad de la lista.");
        }

        if (!ModelState.IsValid)
            return View(model);

        var enfermedad = new Enfermedad
        {
            TerrenoId = model.TerrenoId,
            Nombre = model.Nombre!.Trim(),
            FechaDeteccion = model.FechaDeteccion,
            Severidad = model.Severidad.Trim(),
            Descripcion = model.Descripcion.Trim(),
            Observaciones = model.Observaciones?.Trim(),
            Atendida = false,
            FechaAtendida = null,
            AtendidaPor = null
        };

        _db.Enfermedades.Add(enfermedad);

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Crear,
            nameof(Enfermedad),
            enfermedad.Id.ToString(),
            $"Registro de enfermedad {enfermedad.Nombre} en el lote {enfermedad.TerrenoId}");

        TempData["Ok"] =
            "La enfermedad fue registrada correctamente.";

        return RedirectToAction(
            nameof(Detalle),
            new { id = enfermedad.Id });
    }
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        var enfermedad = await _db.Enfermedades
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id);

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad está cerrada y ya no se puede editar.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var model = new EnfermedadEditarViewModel
        {
            Id = enfermedad.Id,
            TerrenoId = enfermedad.TerrenoId,
            Nombre = enfermedad.Nombre,
            FechaDeteccion = enfermedad.FechaDeteccion,
            Severidad = enfermedad.Severidad,
            Descripcion = enfermedad.Descripcion,
            Observaciones = enfermedad.Observaciones,
            Terrenos = await ObtenerTerrenosAsync()
        };

        return View(model);
    }

    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(
        EnfermedadEditarViewModel model)
    {
        model.Terrenos = await ObtenerTerrenosAsync();

        var enfermedad = await _db.Enfermedades
            .FirstOrDefaultAsync(e => e.Id == model.Id);

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad está cerrada y ya no se puede editar.";
            return RedirectToAction(nameof(Detalle), new { id = enfermedad.Id });
        }

        var loteExiste = await _db.Terrenos.AnyAsync(
            l => l.Id == model.TerrenoId &&
                 !l.Eliminado);

        if (!loteExiste)
        {
            ModelState.AddModelError(
                nameof(model.TerrenoId),
                "La finca o el lote seleccionado no existe.");
        }

        ValidarSeveridad(model.Severidad, enfermedad.Severidad);

        var primerTratamiento = await _db.TratamientosEnfermedad
            .Where(t => t.EnfermedadId == enfermedad.Id)
            .MinAsync(t => (DateTime?)t.FechaAplicacion);
        if (primerTratamiento is { } primero && model.FechaDeteccion.Date > primero.Date && model.FechaDeteccion.Date != enfermedad.FechaDeteccion.Date)
            ModelState.AddModelError(nameof(model.FechaDeteccion),
                $"Ya hay un tratamiento del {primero:dd/MM/yyyy}: la detección no puede ser posterior.");

        var nombreSinCambio = string.Equals(model.Nombre?.Trim(), enfermedad.Nombre, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(model.Nombre) && !nombreSinCambio && !CatalogoEnfermedades.Existe(model.Nombre))
        {
            ModelState.AddModelError(
                nameof(model.Nombre),
                "Selecciona una enfermedad de la lista.");
        }

        if (!ModelState.IsValid)
            return View(model);

        enfermedad.TerrenoId = model.TerrenoId;
        enfermedad.Nombre = model.Nombre!.Trim();
        enfermedad.FechaDeteccion = model.FechaDeteccion;
        enfermedad.Severidad = model.Severidad.Trim();
        enfermedad.Descripcion = model.Descripcion.Trim();
        enfermedad.Observaciones = model.Observaciones?.Trim();

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Modificar,
            nameof(Enfermedad),
            enfermedad.Id.ToString(),
            $"Modificación de la enfermedad {enfermedad.Nombre}");

        TempData["Ok"] =
            "La información de la enfermedad fue actualizada correctamente.";

        return RedirectToAction(
            nameof(Detalle),
            new { id = enfermedad.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Detalle(int id)
    {
        var enfermedad = await _db.Enfermedades
            .AsNoTracking()
            .Include(e => e.Terreno)
            .Include(e => e.Tratamientos)
                .ThenInclude(t => t.Productos)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (enfermedad is null)
            return NotFound();

        return View(enfermedad);
    }

    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cerrar(int id, [Bind(Prefix = "Cierre")] CierreEnfermedadViewModel cierre)
    {
        var enfermedad = await _db.Enfermedades
            .Include(e => e.Tratamientos)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad ya estaba cerrada.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var errores = new List<string>();

        if (!enfermedad.Tratamientos.Any())
            errores.Add("No se puede cerrar una enfermedad sin haber aplicado al menos un tratamiento.");

        if (cierre.ResultadoCierre is not { } resultado || !Enum.IsDefined(resultado))
            errores.Add("Selecciona el resultado final.");

        if (string.IsNullOrWhiteSpace(cierre.ComentarioCierre))
            errores.Add("El comentario de cierre es obligatorio.");
        else if (cierre.ComentarioCierre.Trim().Length > 500)
            errores.Add("El comentario de cierre no puede superar 500 caracteres.");

        if (cierre.TratamientoEfectivoId is { } tratamientoId &&
            enfermedad.Tratamientos.All(t => t.Id != tratamientoId))
            errores.Add("El tratamiento seleccionado no pertenece a esta enfermedad.");

        if (!cierre.Confirmo)
            errores.Add("Confirma que verificaste en campo que la enfermedad está controlada.");

        if (errores.Count > 0)
        {
            TempData["ErroresCierre"] = string.Join("|", errores);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var usuario = HttpContext.Session.GetString("UsuarioNombre");

        enfermedad.Estado = EstadoEnfermedad.Cerrada;
        enfermedad.FechaCierre = DateTime.UtcNow;
        enfermedad.CerradaPor = usuario;
        enfermedad.ResultadoCierre = cierre.ResultadoCierre;
        enfermedad.ComentarioCierre = cierre.ComentarioCierre!.Trim();
        enfermedad.TratamientoEfectivoId = cierre.TratamientoEfectivoId;
        enfermedad.ModificadoPor = usuario;

        // Un caso cerrado ya no tiene nada pendiente: su alerta de recurrencia queda atendida.
        if (!enfermedad.Atendida)
        {
            enfermedad.Atendida = true;
            enfermedad.FechaAtendida = enfermedad.FechaCierre;
            enfermedad.AtendidaPor = usuario;
        }

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Modificar,
            nameof(Enfermedad),
            enfermedad.Id.ToString(),
            $"Cierre de la enfermedad {enfermedad.Nombre}: {Ui.ResultadoCierreTexto(cierre.ResultadoCierre!.Value)}");

        TempData["Ok"] = "La enfermedad fue cerrada y quedó en el histórico.";

        return RedirectToAction(nameof(Detalle), new { id });
    }


    // Un tratamiento rebaja el inventario: lo registra quien dirige el trabajo, no cualquier trabajador.
    [RequiereRol(Roles.Administrador, Roles.Duenio, Roles.Capataz)]
    [HttpGet]
    public async Task<IActionResult> CrearTratamiento(int enfermedadId)
    {
        var enfermedad = await _db.Enfermedades
            .Where(e => e.Id == enfermedadId)
            .Select(e => new { e.Estado, e.FechaDeteccion })
            .FirstOrDefaultAsync();

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad está cerrada; ya no admite tratamientos.";
            return RedirectToAction(nameof(Detalle), new { id = enfermedadId });
        }

        var model = new TratamientoCrearViewModel
        {
            EnfermedadId = enfermedadId,
            FechaDeteccion = enfermedad.FechaDeteccion,
            Productos = new List<ProductoViewModel>
            {
                new ProductoViewModel()
            },
            Insumos = await InsumosDisponiblesAsync()
        };

        return View(model);
    }

    [RequiereRol(Roles.Administrador, Roles.Duenio, Roles.Capataz)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CrearTratamiento(
        TratamientoCrearViewModel model)
    {
        var enfermedad = await _db.Enfermedades
            .FirstOrDefaultAsync(e => e.Id == model.EnfermedadId);

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad está cerrada; ya no admite tratamientos.";
            return RedirectToAction(nameof(Detalle), new { id = enfermedad.Id });
        }

        model.FechaDeteccion = enfermedad.FechaDeteccion;
        if (model.FechaAplicacion.Date >= Validaciones.FechaMinima && model.FechaAplicacion.Date < enfermedad.FechaDeteccion.Date)
        {
            ModelState.AddModelError(
                nameof(model.FechaAplicacion),
                $"El tratamiento no puede ser anterior a la detección ({enfermedad.FechaDeteccion:dd/MM/yyyy}).");
        }

        if (model.Efectividad is { } efectividad && !Enum.IsDefined(efectividad))
        {
            ModelState.AddModelError(
                nameof(model.Efectividad),
                "La efectividad indicada no es válida.");
        }

        // Las filas que el usuario agregó y dejó en blanco no cuentan.
        for (var i = model.Productos.Count - 1; i >= 0; i--)
        {
            if (model.Productos[i].EstaVacio && model.Productos.Count > 1)
            {
                foreach (var clave in ModelState.Keys.Where(k => k.StartsWith($"Productos[{i}]")).ToList())
                    ModelState.Remove(clave);
                model.Productos.RemoveAt(i);
            }
        }

        if (model.Productos.Count == 0 || model.Productos.All(p => p.EstaVacio))
        {
            ModelState.AddModelError(
                nameof(model.Productos),
                "Registra al menos un producto utilizado.");
        }

        // Cada producto viene del inventario o se describe a mano (nombre y unidad).
        var insumos = new Dictionary<int, Domain.Inventario.Insumo>();
        for (var i = 0; i < model.Productos.Count; i++)
        {
            var producto = model.Productos[i];
            if (producto.InsumoId is { } insumoId)
            {
                var insumo = await _db.Insumos.Include(x => x.UnidadMedida)
                    .FirstOrDefaultAsync(x => x.Id == insumoId && x.Activo);
                if (insumo is null)
                    ModelState.AddModelError($"Productos[{i}].InsumoId", "El insumo seleccionado no está disponible.");
                else
                    insumos[insumoId] = insumo;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(producto.NombreProducto))
                    ModelState.AddModelError($"Productos[{i}].NombreProducto", "El nombre del producto es obligatorio.");
                if (string.IsNullOrWhiteSpace(producto.Unidad))
                    ModelState.AddModelError($"Productos[{i}].Unidad", "La unidad es obligatoria.");
            }
        }

        if (!ModelState.IsValid)
        {
            model.Insumos = await InsumosDisponiblesAsync();
            return View(model);
        }

        var tratamiento = new TratamientoEnfermedad
        {
            EnfermedadId = model.EnfermedadId,
            Tratamiento = model.Tratamiento.Trim(),
            FechaAplicacion = model.FechaAplicacion,
            Responsable = model.Responsable?.Trim(),
            Resultado = model.Resultado?.Trim(),
            Efectividad = model.Efectividad,
            Observaciones = model.Observaciones?.Trim()
        };

        if (enfermedad.Estado == EstadoEnfermedad.Activa)
            enfermedad.Estado = EstadoEnfermedad.EnTratamiento;

        var rebajados = new List<string>();
        try
        {
            foreach (var producto in model.Productos)
            {
                var insumo = producto.InsumoId is { } id ? insumos[id] : null;
                var productoTratamiento = new ProductoTratamiento
                {
                    NombreProducto = insumo?.Nombre ?? producto.NombreProducto!.Trim(),
                    Cantidad = producto.Cantidad,
                    Unidad = insumo?.UnidadMedida.Nombre ?? producto.Unidad!.Trim(),
                    Insumo = insumo
                };
                tratamiento.Productos.Add(productoTratamiento);

                // HU-24 esc. 1: el inventario se rebaja junto con el tratamiento, sin doble digitación.
                if (insumo is not null)
                {
                    await _inventario.RegistrarSalidaAsync(insumo, producto.Cantidad, model.FechaAplicacion,
                        $"Tratamiento de {enfermedad.Nombre}", productoTratamiento: productoTratamiento);
                    rebajados.Add(Ui.CantidadConUnidad(producto.Cantidad, insumo.UnidadMedida.Nombre) + " de " + insumo.Nombre);
                }
            }
        }
        catch (InventarioInsuficienteException ex)
        {
            // Nada se guardó todavía: se descartan el tratamiento y los rebajos preparados.
            _db.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty,
                $"No es posible registrar el tratamiento: Inventario insuficiente de {ex.Insumo.Nombre}. " +
                $"Existencias actuales: {ex.Existencias}");
            model.Insumos = await InsumosDisponiblesAsync();
            return View(model);
        }

        var vencimientos = await _inventario.VencimientosAsync();
        var vencidos = insumos.Values
            .Where(i => vencimientos.TryGetValue(i.Id, out var v) && v.Vencido)
            .Select(i => i.Nombre).ToList();

        _db.TratamientosEnfermedad.Add(tratamiento);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty, InventarioService.MensajeConcurrencia);
            model.Insumos = await InsumosDisponiblesAsync();
            return View(model);
        }

        await _audit.RegistrarAsync(
            AccionAuditoria.Crear,
            nameof(TratamientoEnfermedad),
            tratamiento.Id.ToString(),
            $"Tratamiento registrado para la enfermedad {enfermedad.Nombre}");

        TempData["Ok"] = rebajados.Count == 0
            ? "El tratamiento y los productos utilizados fueron registrados."
            : "El tratamiento fue registrado y se rebajó del inventario: " + string.Join(", ", rebajados) + ".";
        if (vencidos.Count > 0)
            TempData["Aviso"] = $"Ojo: en el inventario hay producto vencido de {string.Join(", ", vencidos)}. Revisa la etiqueta de lo que se aplicó.";

        return RedirectToAction(
            nameof(Detalle),
            new { id = model.EnfermedadId });
    }

    // Para tratamientos anotados por error: se quita y lo que salió del inventario vuelve.
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnularTratamiento(int id)
    {
        var tratamiento = await _db.TratamientosEnfermedad
            .Include(t => t.Enfermedad)
            .Include(t => t.Productos).ThenInclude(p => p.Insumo!).ThenInclude(i => i.UnidadMedida)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (tratamiento is null)
            return NotFound();

        var enfermedad = tratamiento.Enfermedad;
        if (enfermedad.Estado == EstadoEnfermedad.Cerrada)
        {
            TempData["Error"] = "La enfermedad está cerrada; sus tratamientos ya no se pueden anular.";
            return RedirectToAction(nameof(Detalle), new { id = enfermedad.Id });
        }

        var devueltos = new List<string>();
        foreach (var producto in tratamiento.Productos)
        {
            if (producto.Insumo is not { } insumo) continue;
            await _inventario.RegistrarEntradaAsync(insumo, producto.Cantidad, DateTime.Today, null,
                $"Devolución por tratamiento anulado de {enfermedad.Nombre}");
            devueltos.Add(Ui.CantidadConUnidad(producto.Cantidad, insumo.UnidadMedida.Nombre) + " de " + insumo.Nombre);
        }

        var detalle = $"{tratamiento.Tratamiento}; {tratamiento.FechaAplicacion:dd/MM/yyyy}; Productos: " +
                      string.Join(", ", tratamiento.Productos.Select(p => $"{p.NombreProducto} {p.Cantidad:0.##} {p.Unidad}"));

        _db.TratamientosEnfermedad.Remove(tratamiento);
        if (!await _db.TratamientosEnfermedad.AnyAsync(t => t.EnfermedadId == enfermedad.Id && t.Id != id))
            enfermedad.Estado = EstadoEnfermedad.Activa;
        enfermedad.ModificadoPor = NombreUsuario;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = InventarioService.MensajeConcurrencia;
            return RedirectToAction(nameof(Detalle), new { id = enfermedad.Id });
        }

        await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(TratamientoEnfermedad), id.ToString(),
            $"Tratamiento anulado de la enfermedad {enfermedad.Nombre}", valorAnterior: detalle);

        TempData["Ok"] = devueltos.Count == 0
            ? "El tratamiento fue anulado."
            : "El tratamiento fue anulado y volvió al inventario: " + string.Join(", ", devueltos) + ".";
        return RedirectToAction(nameof(Detalle), new { id = enfermedad.Id });
    }


    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpGet]
    public async Task<IActionResult> Alertas(int pagina = 1)
    {
        var recurrentes = (await RecurrentesAsync()).ToList();
        var alertas = await _db.Enfermedades
            .AsNoTracking()
            .Include(e => e.Terreno)
            .Include(e => e.Tratamientos)
                .ThenInclude(t => t.Productos)
            .Where(e => recurrentes.Contains(e.Id))
            .OrderByDescending(e => e.FechaDeteccion)
            .ThenByDescending(e => e.Id)
            .ToListAsync();

        var (paginaAlertas, infoAlertas) = alertas.Paginar(pagina);
        ViewBag.Paginacion = infoAlertas;

        return View(paginaAlertas);
    }

    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarcarAtendida(int id)
    {
        var enfermedad = await _db.Enfermedades
            .FirstOrDefaultAsync(e => e.Id == id);

        if (enfermedad is null)
            return NotFound();

        if (enfermedad.Atendida || !(await RecurrentesAsync(enfermedad.TerrenoId)).Contains(id))
        {
            TempData["Error"] = enfermedad.Atendida
                ? "Esa alerta ya estaba atendida."
                : "Esa enfermedad no es recurrente: no tiene ninguna alerta que atender.";
            return RedirectToAction(nameof(Index));
        }

        enfermedad.Atendida = true;
        enfermedad.FechaAtendida = DateTime.UtcNow;
        enfermedad.AtendidaPor = NombreUsuario;

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(
            AccionAuditoria.Modificar,
            nameof(Enfermedad),
            enfermedad.Id.ToString(),
            $"Alerta de recurrencia marcada como atendida: {enfermedad.Nombre}");

        TempData["Ok"] =
            "La alerta fue marcada como atendida.";

        return RedirectToAction(nameof(Alertas));
    }

    private async Task<IEnumerable<TerrenoOpcionViewModel>>
        ObtenerTerrenosAsync()
    {
        return await _db.Terrenos
            .AsNoTracking()
            .Where(l => !l.Eliminado)
            .OrderBy(l => l.Codigo)
            .Select(l => new TerrenoOpcionViewModel
            {
                Id = l.Id,
                Texto = l.Codigo + " — " + l.Nombre
            })
            .ToListAsync();
    }
}