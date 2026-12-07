namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>
/// Peso del café ya seco, con la humedad adecuada para almacenarlo (HU-14). Un secado
/// agrupa la cosecha de un lote en un período, por eso la comparación con lo recolectado
/// se hace por lote y período y no contra una recolección individual.
/// </summary>
public class PesoSecado : PesoCafe
{
}
