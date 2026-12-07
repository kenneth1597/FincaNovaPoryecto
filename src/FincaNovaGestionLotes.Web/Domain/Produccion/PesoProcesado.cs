using System.ComponentModel.DataAnnotations;

namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>
/// Peso del café oro: ya trillado, sin cáscara y listo para tostar (HU-15). La merma
/// entre etapas se calcula por lote y período.
/// </summary>
public class PesoProcesado : PesoCafe
{
    /// <summary>Humedad medida del café oro; vacía si no se midió (se toma como 11 %).</summary>
    [Range(5, 30)]
    public decimal? HumedadPorcentaje { get; set; }

    /// <summary>
    /// Columna calculada en la base: el peso llevado al 11 % de humedad, como lo pide el
    /// ICAFE para comparar rendimientos: peso × (100 − humedad) ÷ (100 − 11).
    /// </summary>
    public decimal PesoBaseKg { get; private set; }
}
