using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Models;
using FincaNovaGestionLotes.Web.Services.Pagos;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.ViewSupport;

namespace FincaNovaGestionLotes.Web.Controllers;

public class HomeController : Controller
{
    private const int SemanasDelGrafico = 8;
    private const int SemanasDelCalendario = 26;

    private readonly AppDbContext _db;
    private readonly CostoProduccionService _costos;
    private readonly MovimientosFinancierosService _movimientos;
    private readonly PagosTrabajadoresService _pagos;

    public HomeController(AppDbContext db, CostoProduccionService costos, MovimientosFinancierosService movimientos,
        PagosTrabajadoresService pagos)
    {
        _pagos = pagos;
        _movimientos = movimientos;
        _db = db;
        _costos = costos;
    }

    // Inicio: resumen de la finca para el administrador y el dueño.
    // El resto de roles sigue entrando directo a sus labores.
    public async Task<IActionResult> Index()
    {
        if (!Roles.EsAdmin(HttpContext))
            return RedirectToAction("Index", "Labores", new { area = "Labores" });

        var model = new InicioViewModel();

        // La cosecha en curso; si no hay, la última que empezó; y si ninguna ha empezado, la próxima.
        var hoy = DateTime.Today;
        var periodo = await _db.PeriodosProductivos.AsNoTracking()
            .OrderBy(p => p.FechaInicio > hoy)
            .ThenBy(p => p.FechaInicio > hoy ? p.FechaInicio : DateTime.MinValue)
            .ThenBy(p => p.Cerrado)
            .ThenBy(p => p.FechaFin != null && p.FechaFin < hoy)
            .ThenByDescending(p => p.FechaInicio)
            .FirstOrDefaultAsync();

        if (periodo is not null)
        {
            model.Periodo = periodo.Nombre;
            model.PeriodoInicio = periodo.FechaInicio;
            model.PeriodoFin = periodo.FechaFin;
            model.PeriodoCerrado = periodo.Cerrado;

            var hasta = periodo.FechaFin is { } fin && fin < DateTime.Today ? fin : DateTime.Today;
            model.DiasDeCosecha = Math.Max(0, (hasta.Date - periodo.FechaInicio.Date).Days + 1);

            var recolecciones = await _db.Recolecciones.AsNoTracking()
                .Where(r => r.PeriodoProductivoId == periodo.Id)
                .Select(r => new { r.Fecha, r.Cajuelas, r.PesoEstimadoKg })
                .ToListAsync();

            model.Recolecciones = recolecciones.Count;
            var lunesDeHoy = InicioDeSemana(DateTime.Today);
            model.CajuelasEstaSemana = recolecciones.Where(r => r.Fecha.Date >= lunesDeHoy).Sum(r => r.Cajuelas);
            model.VentasCosecha = await _db.Ventas.CountAsync(v => v.PeriodoProductivoId == periodo.Id);
            model.Cajuelas = recolecciones.Sum(r => r.Cajuelas);
            model.PesoKg = recolecciones.Sum(r => r.PesoEstimadoKg);

            // Las mismas cuentas de Control financiero.
            var movimientos = await _movimientos.ObtenerAsync(null, null, periodo.Id);
            model.Ingresos = movimientos.Where(m => m.EsIngreso).Sum(m => m.Monto);
            model.Egresos = movimientos.Where(m => !m.EsIngreso).Sum(m => m.Monto);

            model.CostoPorCajuela = (await _costos.GenerarAsync(periodo.Id, null)).FirstOrDefault()?.CostoPorCajuela;

            // Últimas semanas de la cosecha (lunes a domingo), terminando en la semana más reciente con datos o en la actual.
            var referencia = recolecciones.Count > 0 ? recolecciones.Max(r => r.Fecha) : hasta;
            var ultimaSemana = InicioDeSemana(referencia);
            model.Semanas = Enumerable.Range(0, SemanasDelGrafico)
                .Select(i => ultimaSemana.AddDays(-7 * (SemanasDelGrafico - 1 - i)))
                .Select(inicio => new SemanaCajuelasViewModel
                {
                    Inicio = inicio,
                    Cajuelas = recolecciones.Where(r => r.Fecha.Date >= inicio && r.Fecha.Date < inicio.AddDays(7)).Sum(r => r.Cajuelas)
                })
                .ToList();

            // Calendario de recolección: hasta 26 semanas, de lunes a domingo, desde el inicio de la cosecha.
            var porDia = recolecciones
                .GroupBy(r => r.Fecha.Date)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.Cajuelas));
            model.DiasConRecoleccion = porDia.Count;

            // Llega hasta el final del mes que se muestra. Los días que faltan dentro de la cosecha son «por venir»;
            // una cosecha abierta sin fecha final sigue, y una cerrada ya no tiene días por venir.
            var finCosecha = periodo.Cerrado ? hasta.Date : periodo.FechaFin?.Date ?? DateTime.MaxValue;
            var finCalendario = new DateTime(hasta.Year, hasta.Month, 1).AddMonths(1).AddDays(-1);
            var inicioCalendario = InicioDeSemana(periodo.FechaInicio);
            if ((finCalendario - inicioCalendario).Days / 7 + 1 > SemanasDelCalendario)
                inicioCalendario = InicioDeSemana(finCalendario).AddDays(-7 * (SemanasDelCalendario - 1));

            model.Dias = Enumerable.Range(0, Math.Max(0, (finCalendario - inicioCalendario).Days + 1))
                .Select(d => inicioCalendario.AddDays(d))
                .Select(f => new DiaCajuelasViewModel
                {
                    Fecha = f,
                    Cajuelas = porDia.GetValueOrDefault(f),
                    FueraDeRango = f < periodo.FechaInicio.Date || f > finCosecha,
                    PorVenir = f > hoy && f >= periodo.FechaInicio.Date && f <= finCosecha
                })
                .ToList();
        }

        model.AlertasStock = await _db.AlertasStock.CountAsync(a => a.Activa);
        model.InsumosEnMinimo = await _db.AlertasStock.AsNoTracking()
            .Where(a => a.Activa)
            .OrderByDescending(a => a.FechaAlerta)
            .Select(a => a.Insumo.Nombre)
            .Take(3)
            .ToListAsync();

        model.LaboresEnRevision = await _db.Labores.CountAsync(l => l.Estado == EstadoLabor.EnRevision);
        model.EnfermedadesAbiertas = await _db.Enfermedades.CountAsync(e => e.Estado != EstadoEnfermedad.Cerrada);
        model.GastosSinPeriodo = await _db.Gastos.AsNoTracking()
            .Where(g => g.PeriodoProductivoId == null)
            .SumAsync(g => (decimal?)g.Monto) ?? 0;

        // Las mismas cuentas de Pagos a trabajadores: todo lo pendiente hasta hoy.
        var manana = hoy.AddDays(1);
        model.RecoleccionesSinPrecio = await _db.Recolecciones.CountAsync(r => r.MontoPago <= 0 && r.Fecha < manana);
        var porPagar = (await _pagos.LineasAsync(null, hoy, null)).Where(l => !l.Pagado).ToList();
        model.PorPagar = porPagar.Sum(l => l.Monto);
        model.TrabajadoresPorPagar = porPagar.Select(l => l.ColaboradorId).Distinct().Count();

        // Datos de los accesos por módulo (solo conteos y sumas, sin cargar registros).
        model.Fincas = await _db.Terrenos.CountAsync(t => !t.Eliminado && t.Tipo == TipoTerreno.Finca);
        model.Lotes = await _db.Terrenos.CountAsync(t => !t.Eliminado && t.Tipo == TipoTerreno.Lote);
        model.LaboresAbiertas = await _db.Labores.CountAsync(l => l.Estado == EstadoLabor.Pendiente || l.Estado == EstadoLabor.EnProceso);
        model.ColaboradoresActivos = await _db.Colaboradores.CountAsync(c => c.Activo);
        model.InsumosActivos = await _db.Insumos.CountAsync(i => i.Activo);
        model.UsuariosActivos = await _db.Usuarios.CountAsync(u => u.Activo);

        var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        model.GastosDelMes = await _db.Gastos.AsNoTracking()
            .Where(g => g.Fecha >= inicioMes)
            .SumAsync(g => (decimal?)g.Monto) ?? 0;

        var ultima = await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.FechaHora)
            .Select(a => new { a.Descripcion, a.Entidad, a.Usuario, a.FechaHora })
            .FirstOrDefaultAsync();
        if (ultima is not null)
        {
            model.UltimaAccion = string.IsNullOrWhiteSpace(ultima.Descripcion) ? ultima.Entidad : ultima.Descripcion;
            model.UltimaAccionUsuario = ultima.Usuario;
            model.UltimaAccionFecha = ultima.FechaHora;
        }

        return View(model);
    }

    private static DateTime InicioDeSemana(DateTime fecha)
    {
        var dia = (int)fecha.DayOfWeek;
        var desdeLunes = dia == 0 ? 6 : dia - 1;
        return fecha.Date.AddDays(-desdeLunes);
    }

    [PermitirSinSesion]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? codigo)
    {
        if (codigo == StatusCodes.Status404NotFound)
            return View("NoEncontrada");

        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
