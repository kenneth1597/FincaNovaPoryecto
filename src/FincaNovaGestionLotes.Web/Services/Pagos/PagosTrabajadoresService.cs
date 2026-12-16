using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Pagos;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Services.Pagos;

public enum TipoTrabajoPago
{
    Recoleccion = 1,
    Labor = 2
}

/// <summary>
/// Un día de trabajo que se le paga a un trabajador: una recolección (por cajuelas)
/// o un avance de labor (por jornada u horas).
/// </summary>
public class LineaPago
{
    /// <summary>"R-12" (recolección 12) o "L-5" (avance de labor 5).</summary>
    public string Clave => (Tipo == TipoTrabajoPago.Recoleccion ? "R-" : "L-") + OrigenId;

    public TipoTrabajoPago Tipo { get; set; }
    public int OrigenId { get; set; }
    public int ColaboradorId { get; set; }
    public string Trabajador { get; set; } = "";
    public DateTime Fecha { get; set; }

    /// <summary>"Recolección de café", "Poda", "Zanjas"…</summary>
    public string Trabajo { get; set; } = "";

    /// <summary>"10 cajuelas × ₡6 000", "Jornada completa (6 h) × ₡10 000"…</summary>
    public string Detalle { get; set; } = "";

    public string? Lote { get; set; }

    public decimal Cajuelas { get; set; }
    public decimal Horas { get; set; }
    public decimal Jornadas { get; set; }
    public decimal Monto { get; set; }

    /// <summary>Horas de una labor que el administrador todavía no aprobó (las pudo anotar el propio trabajador).</summary>
    public bool SinAprobar { get; set; }

    /// <summary>
    /// El día de este trabajo pasa el máximo de horas o de cajuelas por persona: no se marca para pagar
    /// hasta que alguien lo revise (puede ser un error de digitación).
    /// </summary>
    public bool FueraDeTope { get; set; }

    public bool Pagado => PagoId is not null;
    public int? PagoId { get; set; }
    public DateTime? FechaPago { get; set; }
}

/// <summary>Un pago ya registrado (lo que se le canceló a un trabajador en una fecha).</summary>
public class PagoRegistrado
{
    public int Id { get; set; }
    public int ColaboradorId { get; set; }
    public string Trabajador { get; set; } = "";
    public DateTime FechaPago { get; set; }
    public DateTime FechaInicio { get; set; }
    public DateTime FechaFin { get; set; }
    public decimal TotalCajuelas { get; set; }
    public decimal TotalJornadas { get; set; }
    public decimal MontoTotal { get; set; }
    public int Lineas { get; set; }
    public string? RegistradoPor { get; set; }
    public string? Observaciones { get; set; }
}

/// <summary>
/// Pago a trabajadores (HU-34): lo que se debe por recolección (cajuelas) y por labores
/// (jornadas u horas), y el registro de lo que el administrador ya pagó.
/// El costo ya cuenta como egreso desde que se hizo el trabajo; registrar el pago solo
/// lo pasa de "Por pagar" a "Pagado" (no crea otro egreso).
/// </summary>
public class PagosTrabajadoresService
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;

    public PagosTrabajadoresService(AppDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    /// <param name="incluirSinPrecio">Incluye recolecciones sin precio por cajuela (monto ₡0); sirve para el historial del trabajador.</param>
    public async Task<List<LineaPago>> LineasAsync(DateTime? desde, DateTime? hasta, int? colaboradorId,
        bool incluirSinPrecio = false, CancellationToken ct = default)
    {
        var d = desde?.Date;
        var h = hasta?.Date.AddDays(1); // exclusivo: incluye todo el día "hasta"

        var recolecciones = await _db.Recolecciones.AsNoTracking()
            .Where(r => (incluirSinPrecio || r.MontoPago > 0)
                     && (d == null || r.Fecha >= d) && (h == null || r.Fecha < h)
                     && (colaboradorId == null || r.ColaboradorId == colaboradorId))
            .Select(r => new
            {
                r.Id,
                r.ColaboradorId,
                Trabajador = r.Colaborador.Nombre,
                r.Fecha,
                r.Cajuelas,
                r.TarifaCajuela,
                r.MontoPago,
                Lote = r.Terreno.Codigo + " — " + r.Terreno.Nombre
            })
            .ToListAsync(ct);

        var avances = await _db.LaboresAvances.AsNoTracking()
            .Where(a => a.Costo > 0
                     && (d == null || a.Fecha >= d) && (h == null || a.Fecha < h)
                     && (colaboradorId == null || a.ColaboradorId == colaboradorId))
            .Select(a => new
            {
                a.Id,
                a.ColaboradorId,
                Trabajador = a.Colaborador.Nombre,
                a.Fecha,
                a.Labor.Tipo,
                a.Labor.TipoOtro,
                a.Labor.Estado,
                a.Horas,
                a.HorasPorJornada,
                a.TarifaJornada,
                a.Costo,
                Lote = a.Labor.Terreno.Codigo + " — " + a.Labor.Terreno.Nombre
            })
            .ToListAsync(ct);

        var lineas = recolecciones.Select(r => new LineaPago
        {
            Tipo = TipoTrabajoPago.Recoleccion,
            OrigenId = r.Id,
            ColaboradorId = r.ColaboradorId,
            Trabajador = r.Trabajador,
            Fecha = r.Fecha.Date,
            Trabajo = "Recolección de café",
            Detalle = $"{r.Cajuelas:#,##0.##} {(r.Cajuelas == 1 ? "cajuela" : "cajuelas")} × ₡{r.TarifaCajuela:#,##0.##}",
            Lote = r.Lote,
            Cajuelas = r.Cajuelas,
            Monto = r.MontoPago
        }).Concat(avances.Select(a =>
        {
            var jornadas = a.HorasPorJornada > 0 ? a.Horas / a.HorasPorJornada : 0;
            return new LineaPago
            {
                Tipo = TipoTrabajoPago.Labor,
                OrigenId = a.Id,
                ColaboradorId = a.ColaboradorId,
                Trabajador = a.Trabajador,
                Fecha = a.Fecha.Date,
                Trabajo = Ui.NombreLabor(a.Tipo, a.TipoOtro),
                Detalle = $"{TextoJornada(a.Horas, a.HorasPorJornada)} a ₡{a.TarifaJornada:#,##0.##}/jornada",
                Lote = a.Lote,
                Horas = a.Horas,
                Jornadas = Math.Round(jornadas, 2),
                Monto = a.Costo,
                SinAprobar = a.Estado != EstadoLabor.Finalizada
            };
        })).ToList();

        // Qué ya se pagó y cuándo.
        var idsR = recolecciones.Select(r => r.Id).ToList();
        var idsL = avances.Select(a => a.Id).ToList();
        var pagados = await _db.PagoDetalles.AsNoTracking()
            .Where(pd => (pd.RecoleccionId != null && idsR.Contains(pd.RecoleccionId.Value))
                      || (pd.LaborAvanceId != null && idsL.Contains(pd.LaborAvanceId.Value)))
            .Select(pd => new { pd.RecoleccionId, pd.LaborAvanceId, pd.PagoColaboradorId, pd.PagoColaborador.FechaPago })
            .ToListAsync(ct);
        var porRecoleccion = pagados.Where(p => p.RecoleccionId != null).ToDictionary(p => p.RecoleccionId!.Value);
        var porAvance = pagados.Where(p => p.LaborAvanceId != null).ToDictionary(p => p.LaborAvanceId!.Value);
        foreach (var l in lineas)
        {
            var pago = l.Tipo == TipoTrabajoPago.Recoleccion
                ? porRecoleccion.GetValueOrDefault(l.OrigenId)
                : porAvance.GetValueOrDefault(l.OrigenId);
            if (pago is null) continue;
            l.PagoId = pago.PagoColaboradorId;
            l.FechaPago = pago.FechaPago;
        }

        return lineas
            .OrderBy(l => l.Trabajador)
            .ThenBy(l => l.Fecha)
            .ThenBy(l => l.Tipo)
            .ToList();
    }

    /// <summary>"Jornada completa (6 h)", "Media jornada (3 h)" o "4 h (0,67 de jornada)".</summary>
    public static string TextoJornada(decimal horas, decimal horasPorJornada)
    {
        if (horasPorJornada <= 0) return $"{horas:0.##}\u00A0h";
        if (horas == horasPorJornada) return $"Jornada completa ({horas:0.##}\u00A0h)";
        if (horas * 2 == horasPorJornada) return $"Media jornada ({horas:0.##}\u00A0h)";
        if (horas % horasPorJornada == 0) return $"{horas / horasPorJornada:0} jornadas ({horas:0.##}\u00A0h)";
        return $"{horas:0.##}\u00A0h ({horas / horasPorJornada:0.##} de jornada)";
    }

    public async Task<List<PagoRegistrado>> PagosAsync(DateTime? desde, DateTime? hasta, int? colaboradorId, CancellationToken ct = default)
    {
        var d = desde?.Date;
        var h = hasta?.Date;
        return await _db.PagosColaborador.AsNoTracking()
            .Where(p => (colaboradorId == null || p.ColaboradorId == colaboradorId)
                     && (d == null || p.FechaFin >= d) && (h == null || p.FechaInicio <= h))
            .OrderByDescending(p => p.FechaPago).ThenByDescending(p => p.Id)
            .Select(p => new PagoRegistrado
            {
                Id = p.Id,
                ColaboradorId = p.ColaboradorId,
                Trabajador = p.Colaborador.Nombre,
                FechaPago = p.FechaPago,
                FechaInicio = p.FechaInicio,
                FechaFin = p.FechaFin,
                TotalCajuelas = p.TotalCajuelas,
                TotalJornadas = p.TotalJornadas,
                MontoTotal = p.MontoTotal,
                Lineas = p.Detalles.Count,
                RegistradoPor = p.RegistradoPor,
                Observaciones = p.Observaciones
            })
            .ToListAsync(ct);
    }

    /// <summary>
    /// Registra el pago de las líneas elegidas de un trabajador. Solo toma las que siguen
    /// "Por pagar" y, en labores, las ya aprobadas; devuelve el pago creado o un mensaje de error.
    /// </summary>
    public async Task<(PagoColaborador? Pago, string? Error)> RegistrarPagoAsync(
        int colaboradorId, IReadOnlyCollection<string> claves, string? usuario, string? observaciones, CancellationToken ct = default)
    {
        var idsR = Ids(claves, "R-");
        var idsL = Ids(claves, "L-");
        if (idsR.Count == 0 && idsL.Count == 0)
            return (null, "Marca al menos un trabajo para pagar.");

        var nombre = await _db.Colaboradores.Where(c => c.Id == colaboradorId).Select(c => c.Nombre).FirstOrDefaultAsync(ct);
        if (nombre is null) return (null, "No se encontró el trabajador.");

        var pagadosR = _db.PagoDetalles.Where(pd => pd.RecoleccionId != null).Select(pd => pd.RecoleccionId!.Value);
        var pagadosL = _db.PagoDetalles.Where(pd => pd.LaborAvanceId != null).Select(pd => pd.LaborAvanceId!.Value);

        var recolecciones = await _db.Recolecciones.AsNoTracking()
            .Where(r => idsR.Contains(r.Id) && r.ColaboradorId == colaboradorId && r.MontoPago > 0 && !pagadosR.Contains(r.Id))
            .Select(r => new { r.Id, r.Fecha, r.Cajuelas, r.TarifaCajuela, r.MontoPago })
            .ToListAsync(ct);
        var avances = await _db.LaboresAvances.AsNoTracking()
            .Where(a => idsL.Contains(a.Id) && a.ColaboradorId == colaboradorId && a.Costo > 0 && !pagadosL.Contains(a.Id))
            .Select(a => new { a.Id, a.Fecha, a.Horas, a.HorasPorJornada, a.Costo, a.Labor.Estado })
            .ToListAsync(ct);

        if (recolecciones.Count == 0 && avances.Count == 0)
            return (null, "Esos trabajos ya estaban pagados o ya no existen.");

        if (avances.Any(a => a.Estado != EstadoLabor.Finalizada))
            return (null, "No se registró el pago: hay horas de una labor sin aprobar. Apruébala en Labores y vuelve a intentarlo.");

        var fechas = recolecciones.Select(r => r.Fecha.Date).Concat(avances.Select(a => a.Fecha.Date)).ToList();
        var pago = new PagoColaborador
        {
            ColaboradorId = colaboradorId,
            FechaInicio = fechas.Min(),
            FechaFin = fechas.Max(),
            FechaPago = DateTime.Today,
            TotalCajuelas = recolecciones.Sum(r => r.Cajuelas),
            TotalJornadas = Math.Round(avances.Sum(a => a.HorasPorJornada > 0 ? a.Horas / a.HorasPorJornada : 0), 2),
            MontoTotal = recolecciones.Sum(r => r.MontoPago) + avances.Sum(a => a.Costo),
            Observaciones = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim(),
            RegistradoPor = usuario,
            CreadoPor = usuario,
            FechaCreacion = DateTime.Now
        };
        foreach (var r in recolecciones)
            pago.Detalles.Add(new PagoDetalle
            {
                Tipo = TipoDetallePago.Cajuela,
                RecoleccionId = r.Id,
                Fecha = r.Fecha.Date,
                Cantidad = r.Cajuelas,
                Tarifa = r.TarifaCajuela
            });
        // En una labor el monto ya quedó calculado (horas ÷ horas por jornada × tarifa);
        // se guarda como 1 × costo para que el subtotal sea exacto, sin redondeos.
        foreach (var a in avances)
            pago.Detalles.Add(new PagoDetalle
            {
                Tipo = TipoDetallePago.Jornada,
                LaborAvanceId = a.Id,
                Fecha = a.Fecha.Date,
                Cantidad = 1,
                Tarifa = a.Costo
            });

        _db.PagosColaborador.Add(pago);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Índice único: otro usuario pagó alguno de esos trabajos al mismo tiempo.
            return (null, "Alguno de esos trabajos ya se había pagado. Revisa la lista y vuelve a intentarlo.");
        }

        await _audit.RegistrarAsync(AccionAuditoria.Crear, nameof(PagoColaborador), pago.Id.ToString(),
            $"Pago a {nombre}", null,
            $"₡{pago.MontoTotal:N2} · {recolecciones.Count} recolecciones y {avances.Count} labores · del {pago.FechaInicio:dd/MM/yyyy} al {pago.FechaFin:dd/MM/yyyy}");
        return (pago, null);
    }

    /// <summary>Deshace un pago registrado por error: sus trabajos vuelven a "Por pagar".</summary>
    public async Task<string?> AnularPagoAsync(int pagoId, CancellationToken ct = default)
    {
        var pago = await _db.PagosColaborador.Include(p => p.Colaborador).FirstOrDefaultAsync(p => p.Id == pagoId, ct);
        if (pago is null) return "El pago ya no existe.";

        var resumen = $"Pago a {pago.Colaborador.Nombre}: ₡{pago.MontoTotal:N2} del {pago.FechaPago:dd/MM/yyyy}";
        _db.PagosColaborador.Remove(pago); // los detalles se borran en cascada
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync(AccionAuditoria.Eliminar, nameof(PagoColaborador), pagoId.ToString(),
            "Pago anulado", resumen);
        return null;
    }

    public Task<bool> RecoleccionPagadaAsync(int recoleccionId) =>
        _db.PagoDetalles.AnyAsync(pd => pd.RecoleccionId == recoleccionId);

    private static List<int> Ids(IEnumerable<string> claves, string prefijo) =>
        claves.Where(c => c.StartsWith(prefijo, StringComparison.Ordinal))
              .Select(c => int.TryParse(c[prefijo.Length..], out var id) ? id : 0)
              .Where(id => id > 0)
              .Distinct()
              .ToList();
}
