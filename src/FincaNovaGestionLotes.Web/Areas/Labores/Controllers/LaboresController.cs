using FincaNovaGestionLotes.Web.Areas.Labores.Models;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Labores;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.Services.Labores;
using FincaNovaGestionLotes.Web.Services.Inventario;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FincaNovaGestionLotes.Web.Areas.Labores.Controllers;

[Area("Labores")]
[RequiereRol(Roles.Trabajador, Roles.Capataz, Roles.Administrador, Roles.Duenio)]
public class LaboresController : Controller
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly ParametrosJornada _jornada;
    private readonly IInventarioService _inventario;

    public LaboresController(AppDbContext db, IAuditService audit, IOptions<ParametrosJornada> jornada,
        IInventarioService inventario)
    {
        _db = db;
        _audit = audit;
        _jornada = jornada.Value;
        _inventario = inventario;
    }

    private bool EsAdmin => Roles.EsAdmin(HttpContext);

    private string? NombreUsuario => HttpContext.Session.GetString("UsuarioNombre");

    [HttpGet]
    [PermiteFechasFuturas]
    public async Task<IActionResult> Index(LaborFiltroViewModel filtro)
    {
        var miColaboradorId = await MiColaboradorIdAsync();
        filtro.TieneColaborador = miColaboradorId is not null;
        filtro.EsAdmin = EsAdmin;

        var query = _db.Labores.AsNoTracking();

        // Al elegir una finca se incluyen también las labores de sus lotes.
        if (filtro.TerrenoId is { } terrenoId)
            query = query.Where(l => l.TerrenoId == terrenoId || l.Terreno.FincaPadreId == terrenoId);

        if (filtro.Tipo is { } tipo)
            query = query.Where(l => l.Tipo == tipo);

        if (filtro.Estado is { } estado)
            query = query.Where(l => l.Estado == estado);

        if (filtro.Desde is { } desde)
            query = query.Where(l => l.Fecha >= desde.Date);

        if (filtro.Hasta is { } hasta)
        {
            var limite = hasta.Date.AddDays(1);
            query = query.Where(l => l.Fecha < limite);
        }

        if (filtro.SoloMias && miColaboradorId is { } mio)
            query = query.Where(l => l.Colaboradores.Any(c => c.ColaboradorId == mio));

        var (resultados, paginacion) = await query
            .OrderByDescending(l => l.Fecha)
            .ThenByDescending(l => l.Id)
            .Select(l => new LaborListItemViewModel
            {
                Id = l.Id,
                TerrenoId = l.TerrenoId,
                TerrenoCodigo = l.Terreno.Codigo,
                TerrenoNombre = l.Terreno.Nombre,
                Tipo = l.Tipo,
                TipoOtro = l.TipoOtro,
                Fecha = l.Fecha,
                Estado = l.Estado,
                HorasTotales = l.HorasTotales,
                CostoTotal = l.CostoTotal,
                MiMonto = l.Avances.Where(a => a.ColaboradorId == miColaboradorId).Sum(a => (decimal?)a.Costo) ?? 0,
                RegistradoPor = l.RegistradoPor,
                Colaboradores = l.Colaboradores
                    .OrderBy(c => c.Colaborador.Nombre)
                    .Select(c => c.Colaborador.Nombre)
                    .ToList(),
                EsMia = miColaboradorId != null && l.Colaboradores.Any(c => c.ColaboradorId == miColaboradorId)
            })
            .PaginarAsync(filtro.Pagina);

        filtro.Resultados = resultados;
        filtro.Paginacion = paginacion;

        filtro.Terrenos = await TerrenosAsync(soloDisponibles: false);
        if (EsAdmin)
            filtro.PorRevisar = await _db.Labores.CountAsync(l => l.Estado == EstadoLabor.EnRevision);

        return View(filtro);
    }

    [HttpGet]
    public async Task<IActionResult> Detalle(int id)
    {
        var vm = await ConstruirDetalleAsync(id);
        if (vm is null) return NotFound();
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Crear(int? terrenoId = null)
    {
        var model = new LaborFormViewModel { TerrenoId = terrenoId };
        if (!await PrepararFormularioAsync(model))
            return RedirectToAction(nameof(Index));

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(LaborFormViewModel model)
    {
        // Las horas del día se revisan y se guardan en el mismo turno: varios envíos a la vez no pueden pasar del máximo de horas por día.
        await using var transaccion = await _db.Database.BeginTransactionAsync();
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Horas);

        if (!await PrepararFormularioAsync(model))
            return RedirectToAction(nameof(Index));

        var idsColaboradores = await ResolverColaboradoresAsync(model);
        await ValidarFormularioAsync(model, idsColaboradores);

        decimal? horasTrabajo = null;
        if (model.YaRealizado)
        {
            if (model.Fecha is { } fechaTrabajo && fechaTrabajo.Date > DateTime.Today)
                ModelState.AddModelError(nameof(model.Fecha), "Si el trabajo ya se realizó, la fecha no puede ser futura.");

            if (model.ModoTrabajo == ModoRegistroAvance.JornadaCompleta)
                horasTrabajo = _jornada.HorasPorJornada;
            else if (model.ModoTrabajo == ModoRegistroAvance.PorHoras)
            {
                if (model.HorasTrabajo is null)
                    ModelState.AddModelError(nameof(model.HorasTrabajo), "Indica las horas trabajadas.");
                else if (!Validaciones.EsCuartoDeHora(model.HorasTrabajo.Value))
                    ModelState.AddModelError(nameof(model.HorasTrabajo), Validaciones.CuartoDeHoraMsg);
                else
                    horasTrabajo = model.HorasTrabajo;
            }
            else
                ModelState.AddModelError(nameof(model.ModoTrabajo), "Selecciona cómo se registra el trabajo.");

            // Si las horas solas ya pasan el máximo, basta con el mensaje del campo.
            if (horasTrabajo is { } horasNuevas && horasNuevas <= _jornada.MaximoHorasDia && model.Fecha is { } dia)
            {
                foreach (var colaboradorId in idsColaboradores)
                {
                    var horasDelDia = await HorasDelDiaAsync(colaboradorId, dia);
                    if (horasDelDia + horasNuevas > _jornada.MaximoHorasDia)
                    {
                        ModelState.AddModelError(nameof(model.HorasTrabajo),
                            MensajeTopeDiario(horasDelDia, horasNuevas, dia, "Un colaborador asignado"));
                        break;
                    }
                }
            }
        }

        if (!ModelState.IsValid)
            return View(model);

        var labor = new Labor
        {
            TerrenoId = model.TerrenoId!.Value,
            Tipo = model.Tipo!.Value,
            TipoOtro = model.Tipo == TipoLabor.Otra ? model.TipoOtro?.Trim() : null,
            Fecha = model.Fecha!.Value.Date,
            Observaciones = model.Observaciones!.Trim(),
            Estado = EstadoLabor.Pendiente,
            RegistradoPor = NombreUsuario,
            CreadoPor = NombreUsuario
        };

        foreach (var colaboradorId in idsColaboradores)
            labor.Colaboradores.Add(new LaborColaborador { ColaboradorId = colaboradorId });

        if (horasTrabajo is { } horasIniciales)
        {
            foreach (var colaboradorId in idsColaboradores)
                await AgregarAvanceAsync(labor, colaboradorId, labor.Fecha, horasIniciales, labor.Observaciones);
        }

        _db.Labores.Add(labor);
        await _db.SaveChangesAsync();
        await transaccion.CommitAsync();

        var codigoLote = await CodigoTerrenoAsync(labor.TerrenoId);
        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(Labor), labor.Id.ToString(),
            $"Registro de labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)} en el lote {codigoLote} ({idsColaboradores.Count} colaborador(es))");

        TempData["Ok"] = horasTrabajo is { } h
            ? $"Labor de {Ui.NombreLabor(labor.Tipo, labor.TipoOtro).ToLower()} registrada en «{codigoLote}» con {h:N2} h por colaborador (₡{labor.CostoTotal:N2})."
            : $"Labor de {Ui.NombreLabor(labor.Tipo, labor.TipoOtro).ToLower()} registrada en «{codigoLote}».";
        return RedirectToAction(nameof(Detalle), new { id = labor.Id });
    }

    [HttpGet]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Editar(int id)
    {
        var labor = await _db.Labores.AsNoTracking()
            .Include(l => l.Colaboradores)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var model = new LaborFormViewModel
        {
            Id = labor.Id,
            TerrenoId = labor.TerrenoId,
            Tipo = labor.Tipo,
            TipoOtro = labor.TipoOtro,
            Fecha = labor.Fecha,
            Observaciones = labor.Observaciones,
            ColaboradoresIds = labor.Colaboradores.Select(c => c.ColaboradorId).ToList()
        };
        await PrepararFormularioAsync(model);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Editar(LaborFormViewModel model)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores)
            .FirstOrDefaultAsync(l => l.Id == model.Id);
        if (labor is null) return NotFound();

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id = labor.Id });
        }

        await PrepararFormularioAsync(model);
        var idsColaboradores = await ResolverColaboradoresAsync(model);
        await ValidarFormularioAsync(model, idsColaboradores, labor.Colaboradores.Select(c => c.ColaboradorId).ToList());

        var conAvances = await _db.LaboresAvances
            .Where(a => a.LaborId == labor.Id)
            .Select(a => a.ColaboradorId)
            .Distinct()
            .ToListAsync();
        var quitados = conAvances.Except(idsColaboradores).ToList();
        if (quitados.Count > 0)
            ModelState.AddModelError(nameof(model.ColaboradoresIds),
                "No se puede quitar a un colaborador que ya registró avances en esta labor.");

        // La labor no puede empezar después del trabajo que ya tiene registrado.
        if (model.Fecha is { } nuevaFecha && nuevaFecha.Date != labor.Fecha.Date)
        {
            var primerAvance = await _db.LaboresAvances
                .Where(a => a.LaborId == labor.Id)
                .MinAsync(a => (DateTime?)a.Fecha);
            if (primerAvance is { } primero && nuevaFecha.Date > primero.Date)
                ModelState.AddModelError(nameof(model.Fecha),
                    $"La labor ya tiene horas registradas el {primero:dd/MM/yyyy}; la fecha no puede ser posterior.");
            else if (nuevaFecha.Date > DateTime.Today && await _db.LaboresInsumos.AnyAsync(i => i.LaborId == labor.Id))
                ModelState.AddModelError(nameof(model.Fecha),
                    "La labor ya tiene insumos utilizados; la fecha no puede ser futura.");
        }

        if (!ModelState.IsValid)
            return View(model);

        labor.TerrenoId = model.TerrenoId!.Value;
        labor.Tipo = model.Tipo!.Value;
        labor.TipoOtro = model.Tipo == TipoLabor.Otra ? model.TipoOtro?.Trim() : null;
        labor.Fecha = model.Fecha!.Value.Date;
        labor.Observaciones = model.Observaciones!.Trim();
        labor.ModificadoPor = NombreUsuario;

        var actuales = labor.Colaboradores.Select(c => c.ColaboradorId).ToList();
        foreach (var quitar in labor.Colaboradores.Where(c => !idsColaboradores.Contains(c.ColaboradorId)).ToList())
            labor.Colaboradores.Remove(quitar);
        foreach (var agregar in idsColaboradores.Except(actuales))
            labor.Colaboradores.Add(new LaborColaborador { ColaboradorId = agregar });

        // Si se quitó al único que faltaba por terminar, la labor ya queda lista para revisión.
        EnviarARevisionSiCorresponde(labor);

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Edición de la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)} del lote {await CodigoTerrenoAsync(labor.TerrenoId)}");

        TempData["Ok"] = "Labor actualizada.";
        return RedirectToAction(nameof(Detalle), new { id = labor.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarAvance(int id, [Bind(Prefix = "NuevoAvance")] AvanceFormViewModel avance)
    {
        // Las horas del día se revisan y se guardan en el mismo turno: varios envíos a la vez no pueden pasar del máximo de horas por día.
        await using var transaccion = await _db.Database.BeginTransactionAsync();
        await _db.Database.EsperarTurnoAsync(TurnoExclusivo.Horas);

        var labor = await _db.Labores
            .Include(l => l.Colaboradores)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        var miColaboradorId = await MiColaboradorIdAsync();
        var asignados = labor.Colaboradores.Select(c => c.ColaboradorId).ToList();

        if (!PuedeActualizar(asignados, miColaboradorId))
            return RedirectToAction("AccessDenied", "Account", new { area = "" });

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var colaboradorId = EsAdmin ? avance.ColaboradorId : miColaboradorId;
        if (colaboradorId is null || !asignados.Contains(colaboradorId.Value))
            ModelState.AddModelError("NuevoAvance.ColaboradorId", "Indica un colaborador asignado a esta labor.");
        else if (labor.Colaboradores.First(c => c.ColaboradorId == colaboradorId).ParteTerminada)
            ModelState.AddModelError("NuevoAvance.ColaboradorId",
                "Esta parte ya se marcó como terminada. Reábrela para registrar más horas.");
        else if (!await _db.Colaboradores.AnyAsync(c => c.Id == colaboradorId && c.Activo))
            ModelState.AddModelError("NuevoAvance.ColaboradorId",
                "Ese colaborador está inactivo. Actívalo en Colaboradores para registrarle horas.");

        if (avance.Fecha is { } fecha)
        {
            if (fecha.Date > DateTime.Today)
                ModelState.AddModelError("NuevoAvance.Fecha", "La fecha del avance no puede ser futura.");
            else if (fecha.Date < labor.Fecha.Date)
                ModelState.AddModelError("NuevoAvance.Fecha",
                    $"La fecha del avance no puede ser anterior al inicio de la labor ({labor.Fecha:dd/MM/yyyy}).");
        }

        decimal? horasRegistro = null;
        if (avance.Modo == ModoRegistroAvance.JornadaCompleta)
            horasRegistro = _jornada.HorasPorJornada;
        else if (avance.Modo == ModoRegistroAvance.PorHoras)
        {
            if (avance.Horas is null)
                ModelState.AddModelError("NuevoAvance.Horas", "Indica las horas trabajadas.");
            else if (!Validaciones.EsCuartoDeHora(avance.Horas.Value))
                ModelState.AddModelError("NuevoAvance.Horas", Validaciones.CuartoDeHoraMsg);
            else
                horasRegistro = avance.Horas;
        }
        else
            ModelState.AddModelError("NuevoAvance.Modo", "Selecciona cómo se registra el trabajo.");

        if (colaboradorId is { } idColaborador && avance.Fecha is { } dia && horasRegistro is { } horasNuevas
            && horasNuevas <= _jornada.MaximoHorasDia)
        {
            var horasDelDia = await HorasDelDiaAsync(idColaborador, dia);
            if (horasDelDia + horasNuevas > _jornada.MaximoHorasDia)
                ModelState.AddModelError("NuevoAvance.Horas",
                    MensajeTopeDiario(horasDelDia, horasNuevas, dia, "El colaborador"));
        }

        if (!ModelState.IsValid)
        {
            var vm = await ConstruirDetalleAsync(id);
            if (vm is null) return NotFound();
            vm.NuevoAvance = avance;
            return View(nameof(Detalle), vm);
        }

        var horas = horasRegistro!.Value;
        var horasPorJornada = _jornada.HorasPorJornada;
        var costo = await AgregarAvanceAsync(labor, colaboradorId!.Value, avance.Fecha!.Value, horas, avance.Comentario!);

        await _db.SaveChangesAsync();
        await transaccion.CommitAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Avance de {horas:N2} h registrado en la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)}");

        TempData["Ok"] = $"Avance de {horas:N2} h registrado ({horas / horasPorJornada:N2} jornada(s), ₡{costo:N2}).";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    // HU-24 esc. 2: los insumos usados en la labor se rebajan del inventario.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarInsumo(int id, [Bind(Prefix = "NuevoInsumo")] LaborInsumoFormViewModel form)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores)
            .Include(l => l.Insumos)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (!PuedeActualizar(labor.Colaboradores.Select(c => c.ColaboradorId).ToList(), await MiColaboradorIdAsync()))
            return RedirectToAction("AccessDenied", "Account", new { area = "" });

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        if (labor.Fecha.Date > DateTime.Today)
        {
            TempData["Error"] = $"La labor está programada para el {labor.Fecha:dd/MM/yyyy}; los insumos se registran a partir de ese día.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var insumo = form.InsumoId is { } insumoId
            ? await _db.Insumos.Include(i => i.UnidadMedida).FirstOrDefaultAsync(i => i.Id == insumoId && i.Activo)
            : null;
        if (form.InsumoId is not null && insumo is null)
            ModelState.AddModelError("NuevoInsumo.InsumoId", "El insumo seleccionado no está disponible.");

        if (ModelState.IsValid)
        {
            // Si el insumo ya se usó en esta labor, se acumula en la misma línea.
            var linea = labor.Insumos.FirstOrDefault(li => li.InsumoId == insumo!.Id);
            if (linea is null)
            {
                linea = new LaborInsumo { InsumoId = insumo!.Id, CreadoPor = NombreUsuario };
                labor.Insumos.Add(linea);
            }
            linea.Cantidad += form.Cantidad!.Value;

            try
            {
                await _inventario.RegistrarSalidaAsync(insumo!, form.Cantidad.Value, DateTime.Today,
                    $"Labor de {Ui.NombreLabor(labor.Tipo, labor.TipoOtro).ToLower()}", laborInsumo: linea);
            }
            catch (InventarioInsuficienteException ex)
            {
                _db.ChangeTracker.Clear();
                ModelState.AddModelError("NuevoInsumo.Cantidad",
                    $"No hay suficiente {insumo!.Nombre} en el inventario. Existencias actuales: {ex.Existencias}.");
            }
        }

        if (!ModelState.IsValid)
        {
            var vm = await ConstruirDetalleAsync(id);
            if (vm is null) return NotFound();
            vm.NuevoInsumo = form;
            return View(nameof(Detalle), vm);
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = InventarioService.MensajeConcurrencia;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var usado = Ui.CantidadConUnidad(form.Cantidad!.Value, insumo!.UnidadMedida.Nombre);
        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Uso de {usado} de {insumo.Nombre} en la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)}");

        TempData["Ok"] = $"Se registró el uso de {usado} de {insumo.Nombre} y se rebajó del inventario " +
                         $"(quedan {Ui.CantidadConUnidad(insumo.StockActual, insumo.UnidadMedida.Nombre)})." +
                         ((await _inventario.VencimientosAsync()).TryGetValue(insumo.Id, out var vence) && vence.Vencido
                             ? " Ojo: en el inventario hay producto vencido de este insumo." : "");
        return RedirectToAction(nameof(Detalle), new { id });
    }

    // Corrige un insumo anotado por error: se quita de la labor y vuelve al inventario.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuitarInsumo(int id, int laborInsumoId)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores)
            .Include(l => l.Terreno)
            .Include(l => l.Insumos).ThenInclude(i => i.Insumo).ThenInclude(i => i.UnidadMedida)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (!PuedeActualizar(labor.Colaboradores.Select(c => c.ColaboradorId).ToList(), await MiColaboradorIdAsync()))
            return RedirectToAction("AccessDenied", "Account", new { area = "" });

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var linea = labor.Insumos.FirstOrDefault(i => i.Id == laborInsumoId);
        if (linea is null)
        {
            TempData["Error"] = "Ese insumo ya no está registrado en la labor.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var insumo = linea.Insumo;
        var devuelto = Ui.CantidadConUnidad(linea.Cantidad, insumo.UnidadMedida.Nombre);
        await DevolverInsumoAsync(labor, linea);
        _db.LaboresInsumos.Remove(linea);
        labor.ModificadoPor = NombreUsuario;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = InventarioService.MensajeConcurrencia;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Se quitó {insumo.Nombre} de la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)} y se devolvió al inventario ({devuelto})");

        TempData["Ok"] = $"Se quitó {insumo.Nombre} de la labor y volvió al inventario ({devuelto}).";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    private Task DevolverInsumoAsync(Labor labor, LaborInsumo linea) =>
        _inventario.RegistrarEntradaAsync(linea.Insumo, linea.Cantidad, DateTime.Today, null,
            $"Devolución de la labor de {Ui.NombreLabor(labor.Tipo, labor.TipoOtro).ToLower()} en {labor.Terreno.Codigo}");

    // Para labores creadas por error. Solo mientras está abierta y nada se ha pagado;
    // sus insumos vuelven al inventario y la eliminación queda en la bitácora.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Eliminar(int id)
    {
        var labor = await _db.Labores
            .Include(l => l.Terreno)
            .Include(l => l.Insumos).ThenInclude(i => i.Insumo)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = labor.Estado == EstadoLabor.EnRevision
                ? "La labor está en revisión. Devuélvela primero si necesitas eliminarla."
                : "Una labor finalizada no se puede eliminar.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        if (await _db.PagoDetalles.AnyAsync(d => d.LaborAvance != null && d.LaborAvance.LaborId == id))
        {
            TempData["Error"] = "La labor tiene horas que ya se pagaron y no se puede eliminar.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var nombre = Ui.NombreLabor(labor.Tipo, labor.TipoOtro);
        var fecha = labor.Fecha;
        var resumen = $"{nombre} en {labor.Terreno.Codigo} del {fecha:dd/MM/yyyy}";
        var conInsumos = labor.Insumos.Count > 0;
        var detalle = $"Horas: {labor.HorasTotales:N2}; Costo: ₡{labor.CostoTotal:N2}; Insumos: " +
                      (conInsumos
                          ? string.Join(", ", labor.Insumos.Select(i => $"{i.Insumo.Nombre} {i.Cantidad:0.##}"))
                          : "ninguno");

        foreach (var linea in labor.Insumos)
            await DevolverInsumoAsync(labor, linea);

        _db.Labores.Remove(labor);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = InventarioService.MensajeConcurrencia;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(Labor), id.ToString(),
            $"Eliminación de la labor {resumen}", valorAnterior: detalle);

        TempData["Ok"] = $"Se eliminó la labor de {nombre.ToLower()} del {fecha:dd/MM/yyyy}." +
                         (conInsumos ? " Sus insumos volvieron al inventario." : "");
        return RedirectToAction(nameof(Index));
    }

    // Cada colaborador confirma su parte; solo con horas registradas. Cuando todos
    // confirman, la labor pasa a revisión del administrador o dueño (no se cierra sola).
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TerminarParte(int id, [Bind(Prefix = "TerminarParte")] TerminarParteFormViewModel form)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores).ThenInclude(c => c.Colaborador)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        var miColaboradorId = await MiColaboradorIdAsync();
        if (!PuedeActualizar(labor.Colaboradores.Select(c => c.ColaboradorId).ToList(), miColaboradorId))
            return RedirectToAction("AccessDenied", "Account", new { area = "" });

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        // El colaborador marca su propia parte; el administrador puede marcar la de
        // alguien que no tiene usuario en el sistema.
        var colaboradorId = EsAdmin && form.ColaboradorId is not null ? form.ColaboradorId : miColaboradorId;
        var parte = labor.Colaboradores.FirstOrDefault(c => c.ColaboradorId == colaboradorId);
        if (parte is null)
        {
            TempData["Error"] = "Solo los colaboradores asignados pueden terminar su parte de la labor.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var horas = await _db.LaboresAvances
            .Where(a => a.LaborId == id && a.ColaboradorId == parte.ColaboradorId)
            .SumAsync(a => (decimal?)a.Horas) ?? 0;
        if (horas <= 0)
        {
            TempData["Error"] = $"{parte.Colaborador.Nombre} no tiene horas registradas en esta labor. " +
                                "Registra al menos un avance antes de terminar la parte.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        parte.ParteTerminada = true;
        parte.FechaParteTerminada = DateTime.UtcNow;
        parte.ParteTerminadaPor = NombreUsuario;
        parte.ComentarioParte = string.IsNullOrWhiteSpace(form.Comentario) ? null : form.Comentario.Trim();
        labor.ModificadoPor = NombreUsuario;

        var enviada = EnviarARevisionSiCorresponde(labor);
        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"{parte.Colaborador.Nombre} terminó su parte ({horas:N2} h) en la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)}" +
            (enviada ? "; la labor pasó a revisión" : ""));

        var pendientes = labor.Colaboradores.Count(c => !c.ParteTerminada);
        TempData["Ok"] = enviada
            ? "Parte terminada. Todos los colaboradores terminaron: la labor quedó en revisión del administrador."
            : $"Parte terminada. Faltan {pendientes} colaborador(es) por terminar su parte.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReabrirParte(int id, int? colaboradorId)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores).ThenInclude(c => c.Colaborador)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        var miColaboradorId = await MiColaboradorIdAsync();
        if (!PuedeActualizar(labor.Colaboradores.Select(c => c.ColaboradorId).ToList(), miColaboradorId))
            return RedirectToAction("AccessDenied", "Account", new { area = "" });

        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision)
        {
            TempData["Error"] = MensajeNoEditable(labor.Estado);
            return RedirectToAction(nameof(Detalle), new { id });
        }

        var objetivo = EsAdmin && colaboradorId is not null ? colaboradorId : miColaboradorId;
        var parte = labor.Colaboradores.FirstOrDefault(c => c.ColaboradorId == objetivo && c.ParteTerminada);
        if (parte is null) return RedirectToAction(nameof(Detalle), new { id });

        parte.ParteTerminada = false;
        parte.FechaParteTerminada = null;
        parte.ParteTerminadaPor = null;
        labor.ModificadoPor = NombreUsuario;
        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Se reabrió la parte de {parte.Colaborador.Nombre} en la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)}");

        TempData["Ok"] = "Parte reabierta: ya se pueden registrar más horas.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    // Revisión: solo el administrador o el dueño cierran definitivamente la labor.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Aprobar(int id, [Bind(Prefix = "Cierre")] CierreFormViewModel cierre)
    {
        var labor = await _db.Labores.FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (labor.Estado != EstadoLabor.EnRevision)
        {
            TempData["Error"] = "Solo se pueden aprobar labores en revisión (todos los colaboradores terminaron su parte).";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        if (!cierre.Confirmo)
            ModelState.AddModelError("Cierre.Confirmo", "Confirma que verificaste en campo que el trabajo se realizó.");

        if (!ModelState.IsValid)
        {
            var vm = await ConstruirDetalleAsync(id);
            if (vm is null) return NotFound();
            vm.Cierre = cierre;
            return View(nameof(Detalle), vm);
        }

        labor.Estado = EstadoLabor.Finalizada;
        labor.FechaCierre = DateTime.UtcNow;
        labor.CerradaPor = NombreUsuario;
        labor.ComentarioCierre = cierre.ComentarioCierre!.Trim();
        labor.ModificadoPor = NombreUsuario;

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Aprobación y cierre de la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)} con {labor.HorasTotales:N2} h acumuladas",
            valorAnterior: Ui.EstadoLaborTexto(EstadoLabor.EnRevision),
            valorNuevo: Ui.EstadoLaborTexto(EstadoLabor.Finalizada));

        TempData["Ok"] = $"Labor aprobada y finalizada con {labor.HorasTotales:N2} horas acumuladas.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequiereRol(Roles.Administrador, Roles.Duenio)]
    public async Task<IActionResult> Devolver(int id, [Bind(Prefix = "Devolucion")] DevolucionFormViewModel devolucion)
    {
        var labor = await _db.Labores
            .Include(l => l.Colaboradores)
            .FirstOrDefaultAsync(l => l.Id == id);
        if (labor is null) return NotFound();

        if (labor.Estado != EstadoLabor.EnRevision)
        {
            TempData["Error"] = "Solo se pueden devolver labores que están en revisión.";
            return RedirectToAction(nameof(Detalle), new { id });
        }

        if (!ModelState.IsValid)
        {
            var vm = await ConstruirDetalleAsync(id);
            if (vm is null) return NotFound();
            vm.Devolucion = devolucion;
            return View(nameof(Detalle), vm);
        }

        // Vuelve a los colaboradores: cada uno debe confirmar de nuevo su parte.
        labor.Estado = EstadoLabor.EnProceso;
        labor.FechaEnvioRevision = null;
        labor.FechaDevolucion = DateTime.UtcNow;
        labor.DevueltaPor = NombreUsuario;
        labor.MotivoDevolucion = devolucion.Motivo!.Trim();
        labor.ModificadoPor = NombreUsuario;
        foreach (var parte in labor.Colaboradores)
        {
            parte.ParteTerminada = false;
            parte.FechaParteTerminada = null;
            parte.ParteTerminadaPor = null;
        }

        await _db.SaveChangesAsync();

        await _audit.RegistrarAsync(AccionAuditoria.Modificar, nameof(Labor), labor.Id.ToString(),
            $"Devolución de la labor {Ui.NombreLabor(labor.Tipo, labor.TipoOtro)}: {labor.MotivoDevolucion}",
            valorAnterior: Ui.EstadoLaborTexto(EstadoLabor.EnRevision),
            valorNuevo: Ui.EstadoLaborTexto(EstadoLabor.EnProceso));

        TempData["Ok"] = "La labor se devolvió a los colaboradores para que la completen.";
        return RedirectToAction(nameof(Detalle), new { id });
    }

    /// <summary>Si todos los asignados terminaron su parte, la labor pasa a revisión.</summary>
    private static bool EnviarARevisionSiCorresponde(Labor labor)
    {
        if (labor.Estado is EstadoLabor.Finalizada or EstadoLabor.EnRevision) return false;
        if (labor.Colaboradores.Count == 0 || labor.Colaboradores.Any(c => !c.ParteTerminada)) return false;

        labor.Estado = EstadoLabor.EnRevision;
        labor.FechaEnvioRevision = DateTime.UtcNow;
        return true;
    }

    private static string MensajeNoEditable(EstadoLabor estado) => estado == EstadoLabor.EnRevision
        ? "La labor está en revisión del administrador; no admite cambios hasta que se apruebe o se devuelva."
        : "La labor ya está finalizada y no admite cambios.";

    /// <summary>Mensaje cuando un registro haría que el colaborador pase el máximo de horas por día.</summary>
    private string MensajeTopeDiario(decimal horasDelDia, decimal horasNuevas, DateTime dia, string quien)
    {
        var maximo = _jornada.MaximoHorasDia;
        var disponibles = Math.Max(0, maximo - horasDelDia);
        return $"{quien} ya tiene {horasDelDia:0.##} h registradas el {dia:dd/MM/yyyy} en todas sus labores; " +
               $"con {horasNuevas:0.##} h más pasaría el máximo de {maximo:0.##} h por día. " +
               (disponibles > 0 ? $"Puedes registrar hasta {disponibles:0.##} h más ese día." : "Ese día ya no admite más horas.");
    }

    private async Task<decimal> HorasDelDiaAsync(int colaboradorId, DateTime fecha) =>
        await _db.LaboresAvances
            .Where(a => a.ColaboradorId == colaboradorId && a.Fecha == fecha.Date)
            .SumAsync(a => (decimal?)a.Horas) ?? 0;

    private async Task<decimal> AgregarAvanceAsync(Labor labor, int colaboradorId, DateTime fecha, decimal horas, string comentario)
    {
        var tarifa = await _db.Colaboradores
            .Where(c => c.Id == colaboradorId)
            .Select(c => c.TarifaJornada)
            .FirstAsync();
        var horasPorJornada = _jornada.HorasPorJornada;
        var costo = Math.Round(horas / horasPorJornada * tarifa, 2);

        labor.Avances.Add(new LaborAvance
        {
            ColaboradorId = colaboradorId,
            Fecha = fecha.Date,
            Horas = horas,
            HorasPorJornada = horasPorJornada,
            TarifaJornada = tarifa,
            Costo = costo,
            Comentario = comentario.Trim(),
            RegistradoPor = NombreUsuario,
            CreadoPor = NombreUsuario
        });

        labor.HorasTotales += horas;
        labor.CostoTotal += costo;
        labor.Estado = EstadoLabor.EnProceso;
        labor.ModificadoPor = NombreUsuario;

        return costo;
    }

    private bool PuedeActualizar(IReadOnlyCollection<int> asignados, int? miColaboradorId) =>
        EsAdmin || (miColaboradorId is { } mio && asignados.Contains(mio));

    private async Task<int?> MiColaboradorIdAsync()
    {
        var usuarioId = HttpContext.Session.GetInt32("UsuarioId");
        if (usuarioId is null) return null;

        return await _db.Colaboradores.AsNoTracking()
            .Where(c => c.UsuarioId == usuarioId && c.Activo)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync();
    }

    private async Task<LaborDetalleViewModel?> ConstruirDetalleAsync(int id)
    {
        var vm = await _db.Labores.AsNoTracking()
            .Where(l => l.Id == id)
            .Select(l => new LaborDetalleViewModel
            {
                Id = l.Id,
                TerrenoId = l.TerrenoId,
                TerrenoCodigo = l.Terreno.Codigo,
                TerrenoNombre = l.Terreno.Nombre,
                FincaPadre = l.Terreno.FincaPadre != null
                    ? l.Terreno.FincaPadre.Codigo + " — " + l.Terreno.FincaPadre.Nombre
                    : null,
                Ubicacion = l.Terreno.Ubicacion ?? (l.Terreno.FincaPadre != null ? l.Terreno.FincaPadre.Ubicacion : null),
                Tipo = l.Tipo,
                TipoOtro = l.TipoOtro,
                Fecha = l.Fecha,
                Observaciones = l.Observaciones,
                RegistradoPor = l.RegistradoPor,
                Estado = l.Estado,
                HorasTotales = l.HorasTotales,
                CostoTotal = l.CostoTotal,
                FechaCierre = l.FechaCierre,
                CerradaPor = l.CerradaPor,
                ComentarioCierre = l.ComentarioCierre,
                FechaEnvioRevision = l.FechaEnvioRevision,
                FechaDevolucion = l.FechaDevolucion,
                DevueltaPor = l.DevueltaPor,
                MotivoDevolucion = l.MotivoDevolucion,
                Colaboradores = l.Colaboradores
                    .OrderBy(c => c.Colaborador.Nombre)
                    .Select(c => new ColaboradorLaborViewModel
                    {
                        Id = c.ColaboradorId,
                        Nombre = c.Colaborador.Nombre,
                        Cargo = c.Colaborador.Cargo,
                        Activo = c.Colaborador.Activo,
                        TarifaJornada = c.Colaborador.TarifaJornada,
                        Dias = l.Avances.Where(a => a.ColaboradorId == c.ColaboradorId)
                            .Select(a => a.Fecha).Distinct().Count(),
                        Horas = l.Avances.Where(a => a.ColaboradorId == c.ColaboradorId).Sum(a => a.Horas),
                        Jornadas = l.Avances.Where(a => a.ColaboradorId == c.ColaboradorId)
                            .Sum(a => a.HorasPorJornada > 0 ? a.Horas / a.HorasPorJornada : 0),
                        Costo = l.Avances.Where(a => a.ColaboradorId == c.ColaboradorId).Sum(a => a.Costo),
                        ParteTerminada = c.ParteTerminada,
                        FechaParteTerminada = c.FechaParteTerminada,
                        ParteTerminadaPor = c.ParteTerminadaPor,
                        ComentarioParte = c.ComentarioParte
                    })
                    .ToList(),
                Avances = l.Avances
                    .OrderByDescending(a => a.Fecha)
                    .ThenByDescending(a => a.Id)
                    .Select(a => new AvanceItemViewModel
                    {
                        Fecha = a.Fecha,
                        ColaboradorId = a.ColaboradorId,
                        Colaborador = a.Colaborador.Nombre,
                        Horas = a.Horas,
                        Jornadas = a.HorasPorJornada > 0 ? a.Horas / a.HorasPorJornada : 0,
                        TarifaJornada = a.TarifaJornada,
                        Costo = a.Costo,
                        Comentario = a.Comentario,
                        RegistradoPor = a.RegistradoPor
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync();

        if (vm is null) return null;

        vm.HorasPorJornada = _jornada.HorasPorJornada;
        vm.EsAdmin = EsAdmin;
        vm.MiColaboradorId = await MiColaboradorIdAsync();
        vm.PuedeActualizar = vm.Abierta &&
                             PuedeActualizar(vm.Colaboradores.Select(c => c.Id).ToList(), vm.MiColaboradorId);

        vm.Insumos = await _db.LaboresInsumos.AsNoTracking()
            .Where(li => li.LaborId == id)
            .OrderBy(li => li.Insumo.Nombre)
            .Select(li => new LaborInsumoItemViewModel
            {
                Id = li.Id,
                Insumo = li.Insumo.Nombre,
                Cantidad = li.Cantidad,
                Unidad = li.Insumo.UnidadMedida.Nombre
            })
            .ToListAsync();

        if (vm.PuedeActualizar)
        {
            var vencimientos = await _inventario.VencimientosAsync();
            vm.InsumosDisponibles = (await _db.Insumos.AsNoTracking()
                    .Where(i => i.Activo)
                    .OrderBy(i => i.Nombre)
                    .Select(i => new { i.Id, i.Nombre, i.StockActual, Unidad = i.UnidadMedida.Nombre })
                    .ToListAsync())
                .Select(i => new OpcionViewModel
                {
                    Id = i.Id,
                    Texto = $"{i.Nombre} — hay {Ui.CantidadConUnidad(i.StockActual, i.Unidad)}" +
                            (vencimientos.TryGetValue(i.Id, out var v) && v.Vencido ? " · VENCIDO" : "")
                })
                .ToList();
        }
        return vm;
    }

    private async Task<bool> PrepararFormularioAsync(LaborFormViewModel model)
    {
        model.Terrenos = await TerrenosAsync(soloDisponibles: true);
        model.PuedeElegirColaboradores = EsAdmin;
        model.HorasPorJornada = _jornada.HorasPorJornada;

        if (EsAdmin)
        {
            model.ColaboradoresDisponibles = await _db.Colaboradores.AsNoTracking()
                .Where(c => c.Activo || model.ColaboradoresIds.Contains(c.Id))
                .OrderBy(c => c.Nombre)
                .Select(c => new OpcionViewModel { Id = c.Id, Texto = c.Nombre, Detalle = c.Cargo })
                .ToListAsync();
            return true;
        }

        var usuarioId = HttpContext.Session.GetInt32("UsuarioId");
        var propio = await _db.Colaboradores.AsNoTracking()
            .Where(c => c.UsuarioId == usuarioId && c.Activo)
            .Select(c => c.Nombre + " — " + c.Cargo)
            .FirstOrDefaultAsync();

        if (propio is null)
        {
            TempData["Error"] = "Tu usuario no está vinculado a un colaborador activo. Pide al administrador que lo vincule para poder registrar labores.";
            return false;
        }

        model.ColaboradorPropio = propio;
        return true;
    }

    private async Task<List<int>> ResolverColaboradoresAsync(LaborFormViewModel model)
    {
        if (EsAdmin)
            return model.ColaboradoresIds.Distinct().ToList();

        var mio = await MiColaboradorIdAsync();
        return mio is null ? new List<int>() : new List<int> { mio.Value };
    }

    private async Task ValidarFormularioAsync(LaborFormViewModel model, List<int> idsColaboradores, IReadOnlyCollection<int>? yaAsignados = null)
    {
        yaAsignados ??= Array.Empty<int>();

        if (model.TerrenoId is { } terrenoId)
        {
            var loteValido = await _db.Terrenos.AnyAsync(l =>
                l.Id == terrenoId && !l.Eliminado && l.Estado != EstadoTerreno.Inactivo);
            if (!loteValido)
                ModelState.AddModelError(nameof(model.TerrenoId), "La finca o el lote seleccionado no existe o está inactivo.");
        }

        if (model.Tipo is { } tipo && !Enum.IsDefined(tipo))
            ModelState.AddModelError(nameof(model.Tipo), "El tipo de labor no es válido.");

        if (model.Fecha is { } fechaLabor)
        {
            if (fechaLabor.Date < Validaciones.FechaMinima)
                ModelState.AddModelError(nameof(model.Fecha),
                    $"La fecha no puede ser anterior al {Validaciones.FechaMinima:dd/MM/yyyy}.");
            else if (fechaLabor.Date > DateTime.Today.AddYears(1))
                ModelState.AddModelError(nameof(model.Fecha), "La fecha no puede ser mayor a un año en el futuro.");
        }

        var tipoOtro = model.TipoOtro?.Trim();
        if (model.Tipo == TipoLabor.Otra && string.IsNullOrWhiteSpace(tipoOtro))
            ModelState.AddModelError(nameof(model.TipoOtro), "Escribe qué labor se realizó (por ejemplo: Siembra o Caños).");

        if (model.TerrenoId is { } idTerreno && model.Tipo is { } tipoLabor &&
            (tipoLabor != TipoLabor.Otra || !string.IsNullOrWhiteSpace(tipoOtro)))
        {
            var abiertas = _db.Labores.AsNoTracking()
                .Where(l => l.TerrenoId == idTerreno && l.Tipo == tipoLabor &&
                            l.Estado != EstadoLabor.Finalizada && l.Id != model.Id);

            if (tipoLabor == TipoLabor.Otra)
                abiertas = abiertas.Where(l => l.TipoOtro != null && l.TipoOtro.ToLower() == tipoOtro!.ToLower());

            var abierta = await abiertas
                .Select(l => new { l.Id, l.Fecha, l.Estado, Codigo = l.Terreno.Codigo })
                .FirstOrDefaultAsync();

            if (abierta is not null)
            {
                model.LaborAbiertaId = abierta.Id;
                ModelState.AddModelError(nameof(model.Tipo),
                    $"Ya existe una labor de {Ui.NombreLabor(tipoLabor, tipoOtro).ToLower()} sin finalizar en «{abierta.Codigo}» " +
                    $"(del {abierta.Fecha:dd/MM/yyyy}, {Ui.EstadoLaborTexto(abierta.Estado).ToLower()}). " +
                    "Registra los avances en esa labor o ciérrala antes de crear otra.");
            }
        }

        if (idsColaboradores.Count == 0)
        {
            ModelState.AddModelError(nameof(model.ColaboradoresIds), "Asigna al menos un colaborador a la labor.");
            return;
        }

        var validos = await _db.Colaboradores
            .CountAsync(c => idsColaboradores.Contains(c.Id) && (c.Activo || yaAsignados.Contains(c.Id)));
        if (validos != idsColaboradores.Count)
            ModelState.AddModelError(nameof(model.ColaboradoresIds), "Uno o más colaboradores seleccionados no existen o están inactivos.");
    }

    private async Task<string> CodigoTerrenoAsync(int terrenoId) =>
        await _db.Terrenos.Where(l => l.Id == terrenoId).Select(l => l.Codigo).FirstAsync();

    private async Task<IEnumerable<OpcionViewModel>> TerrenosAsync(bool soloDisponibles)
    {
        var query = _db.Terrenos.AsNoTracking().Where(l => !l.Eliminado);

        if (soloDisponibles)
            query = query.Where(l => l.Estado != EstadoTerreno.Inactivo);

        return await query
            .OrderBy(l => l.FincaPadreId == null ? l.Codigo : l.FincaPadre!.Codigo)
            .ThenBy(l => l.FincaPadreId != null)
            .ThenBy(l => l.Codigo)
            .Select(l => new OpcionViewModel
            {
                Id = l.Id,
                Texto = l.Codigo + " — " + l.Nombre,
                FincaId = l.FincaPadreId ?? l.Id,
                EsFinca = l.FincaPadreId == null,
                Ubicacion = l.Ubicacion
            })
            .ToListAsync();
    }
}
