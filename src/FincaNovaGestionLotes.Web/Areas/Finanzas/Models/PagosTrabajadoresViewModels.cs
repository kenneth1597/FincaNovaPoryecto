using FincaNovaGestionLotes.Web.Services.Pagos;

namespace FincaNovaGestionLotes.Web.Areas.Finanzas.Models;

public class PagosTrabajadoresViewModel
{
    public DateTime? Desde { get; set; }
    public DateTime? Hasta { get; set; }
    public int? ColaboradorId { get; set; }

    /// <summary>"pendientes" (por defecto), "pagados" o "todos".</summary>
    public string Mostrar { get; set; } = "pendientes";

    /// <summary>Recolecciones del rango sin precio por cajuela: no se pueden pagar hasta ponérselo.</summary>
    public int SinPrecio { get; set; }

    /// <summary>Topes diarios por persona (appsettings: Jornada y Recoleccion).</summary>
    public decimal MaximoHorasDia { get; set; }
    public decimal MaximoCajuelasDia { get; set; }

    /// <summary>Días de un trabajador que pasan el máximo de horas o de cajuelas.</summary>
    public int DiasFueraDeTope => Grupos.Sum(g => g.Lineas.Where(l => l.FueraDeTope).Select(l => l.Fecha.Date).Distinct().Count());

    public List<(int Id, string Nombre)> Trabajadores { get; set; } = new();
    public List<PagoTrabajadorGrupo> Grupos { get; set; } = new();
    public List<PagoRegistrado> Pagos { get; set; } = new();

    public decimal TotalPorPagar => Grupos.Sum(g => g.PorPagar);
    public decimal TotalPagado => Grupos.Sum(g => g.Pagado);
    public int TrabajadoresConSaldo => Grupos.Count(g => g.PorPagar > 0);
}

public class PagoTrabajadorGrupo
{
    public int ColaboradorId { get; set; }
    public string Trabajador { get; set; } = "";
    public List<LineaPago> Lineas { get; set; } = new();

    public decimal PorPagar => Lineas.Where(l => !l.Pagado).Sum(l => l.Monto);
    /// <summary>Lo que se puede pagar ahora (aparece marcado al abrir): lo pendiente, menos las labores sin aprobar.</summary>
    public decimal PorPagarMarcado => Lineas.Where(l => !l.Pagado && !l.SinAprobar && !l.FueraDeTope).Sum(l => l.Monto);
    public bool HaySinAprobar => Lineas.Any(l => !l.Pagado && l.SinAprobar);
    public decimal Pagado => Lineas.Where(l => l.Pagado).Sum(l => l.Monto);
    public decimal PorPagarRecoleccion => Lineas.Where(l => !l.Pagado && l.Tipo == TipoTrabajoPago.Recoleccion).Sum(l => l.Monto);
    public decimal PorPagarLabores => Lineas.Where(l => !l.Pagado && l.Tipo == TipoTrabajoPago.Labor).Sum(l => l.Monto);
    public decimal CajuelasPorPagar => Lineas.Where(l => !l.Pagado).Sum(l => l.Cajuelas);
    public decimal JornadasPorPagar => Lineas.Where(l => !l.Pagado).Sum(l => l.Jornadas);
    public decimal Total => Lineas.Sum(l => l.Monto);
}
