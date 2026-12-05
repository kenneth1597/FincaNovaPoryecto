using FincaNovaGestionLotes.Web.Services.Pagos;

namespace FincaNovaGestionLotes.Web.Models;

/// <summary>Historial de cajuelas del trabajador que inició sesión, día por día.</summary>
public class MisRecoleccionesViewModel
{
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }

    /// <summary>Del día más reciente al más viejo; los días sin recolección van con la lista vacía.</summary>
    public List<(DateTime Fecha, List<LineaPago> Lineas)> Dias { get; set; } = new();

    /// <summary>Con rangos muy largos no se listan los días sin recolección.</summary>
    public bool MuestraDiasVacios { get; set; }

    private IEnumerable<LineaPago> Todas => Dias.SelectMany(d => d.Lineas);
    public decimal TotalCajuelas => Todas.Sum(l => l.Cajuelas);
    public decimal TotalMonto => Todas.Sum(l => l.Monto);
    public decimal PorPagar => Todas.Where(l => !l.Pagado).Sum(l => l.Monto);
    public decimal Pagado => Todas.Where(l => l.Pagado).Sum(l => l.Monto);
    public int DiasTrabajados => Dias.Count(d => d.Lineas.Count > 0);
}
