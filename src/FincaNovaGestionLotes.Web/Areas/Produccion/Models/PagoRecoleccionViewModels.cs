namespace FincaNovaGestionLotes.Web.Areas.Produccion.Models;

/// <summary>Planilla de pago por cajuelas en un rango de fechas; cada recolección se paga a su propio precio.</summary>
public class PagoRecoleccionesViewModel
{
    public DateTime FechaInicio { get; set; }
    public DateTime FechaFin { get; set; }
    public List<PagoColaboradorFila> Filas { get; set; } = new();

    public decimal TotalCajuelas => Filas.Sum(f => f.Cajuelas);
    public decimal TotalPagar => Filas.Sum(f => f.Monto);
    public int Recolecciones => Filas.Sum(f => f.Recolecciones);
    public int SinPrecio => Filas.Sum(f => f.SinPrecio);
}

public class PagoColaboradorFila
{
    public int ColaboradorId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public int Recolecciones { get; set; }
    public decimal Cajuelas { get; set; }
    public decimal Kilos { get; set; }
    public decimal Monto { get; set; }
    public decimal TarifaMinima { get; set; }
    public decimal TarifaMaxima { get; set; }

    /// <summary>Recolecciones viejas que aún no tienen precio por cajuela (no suman al monto).</summary>
    public int SinPrecio { get; set; }

    /// <summary>Precio promedio pagado por cajuela (monto / cajuelas con precio).</summary>
    public decimal? TarifaPromedio { get; set; }
}
