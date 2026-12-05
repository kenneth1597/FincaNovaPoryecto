namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>
/// Cómo mide el ICAFE el rendimiento del café en Costa Rica (rendimiento de beneficiado):
/// kilos de café oro (ya trillado) que salen de cada fanega de café en fruta.
/// La fanega es una medida de volumen (400 litros = 20 cajuelas), por eso se cuenta
/// por las cajuelas recolectadas y no por los kilos estimados de fruta.
/// </summary>
public static class ReferenciaIcafe
{
    /// <summary>1 fanega = 20 cajuelas (400 L).</summary>
    public const decimal CajuelasPorFanega = 20m;

    /// <summary>
    /// Promedio nacional de kilos de café oro por fanega (ICAFE, cosecha 2023-2024,
    /// citado por SEPSA en el informe de consumo de café 2025). Actualizar cada cosecha.
    /// </summary>
    public const decimal KgOroPorFanegaNacional = 43.22m;

    public const string FuenteReferencia = "promedio nacional ICAFE 2023-2024";

    public static decimal Fanegas(decimal cajuelas) => cajuelas / CajuelasPorFanega;

    /// <summary>Kilos de café oro por fanega; null si falta la recolección o el café oro.</summary>
    public static decimal? KgOroPorFanega(decimal cajuelas, decimal kgOro) =>
        cajuelas > 0 && kgOro > 0 ? Math.Round(kgOro / Fanegas(cajuelas), 2) : null;
}
