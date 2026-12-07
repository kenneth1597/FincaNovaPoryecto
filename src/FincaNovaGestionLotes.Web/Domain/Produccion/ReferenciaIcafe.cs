namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>
/// Cómo mide el ICAFE el rendimiento del café en Costa Rica (rendimiento de beneficiado):
/// kilos de café oro (trillado, al 11 % de humedad) que salen de cada fanega de café en fruta.
/// La fanega es una medida de volumen (400 litros = 20 cajuelas), por eso se cuenta
/// por las cajuelas recolectadas y no por los kilos estimados de fruta.
/// Fuentes: procedimiento 6-P-3.0 del ICAFE (cálculo de rendimientos) e Informe sobre la
/// Actividad Cafetalera de Costa Rica.
/// </summary>
public static class ReferenciaIcafe
{
    /// <summary>1 fanega = 20 cajuelas (400 L).</summary>
    public const decimal CajuelasPorFanega = 20m;

    /// <summary>
    /// Promedio nacional de kilos de café oro por fanega: última cosecha con dato definitivo.
    /// (2025-2026: 42,73, todavía sujeto a aprobación.) Actualizar cada cosecha.
    /// </summary>
    public const decimal KgOroPorFanegaNacional = 43.53m;

    public const string FuenteReferencia = "promedio nacional ICAFE 2024-2025";

    /// <summary>Humedad a la que el ICAFE lleva el café oro para comparar.</summary>
    public const decimal HumedadBase = 11m;

    /// <summary>Parte del café seco que queda en oro al trillar: café en pergamino (lavado o miel).</summary>
    public const decimal OroDePergamino = 0.80m;

    /// <summary>Lo mismo cuando el café se secó con toda la cáscara (natural).</summary>
    public const decimal OroDeNatural = 0.50m;

    public static decimal Fanegas(decimal cajuelas) => cajuelas / CajuelasPorFanega;

    /// <summary>Kilos de café oro (al 11 % de humedad) por fanega; null si falta la recolección o el café oro.</summary>
    public static decimal? KgOroPorFanega(decimal cajuelas, decimal kgOroBase) =>
        cajuelas > 0 && kgOroBase > 0 ? Math.Round(kgOroBase / Fanegas(cajuelas), 2) : null;
}

/// <summary>
/// El café de un lote en un período, en sus tres etapas: fruta madura recolectada,
/// café seco listo para almacenar y café oro (trillado, listo para tostar).
/// Todas las pantallas y reportes sacan de aquí el rendimiento y las pérdidas.
/// </summary>
public record EtapasCafe(decimal Cajuelas, decimal FrutaKg, decimal SecoKg, decimal OroKg, decimal OroBaseKg)
{
    public decimal Fanegas => ReferenciaIcafe.Fanegas(Cajuelas);

    public decimal? KgOroPorFanega => ReferenciaIcafe.KgOroPorFanega(Cajuelas, OroBaseKg);

    public decimal? DiferenciaNacional => KgOroPorFanega - ReferenciaIcafe.KgOroPorFanegaNacional;

    /// <summary>Peso que se va al despulpar y secar (cáscara, miel y agua), sobre la fruta.</summary>
    public decimal? PerdidaSecadoPct => Perdida(FrutaKg, SecoKg);

    /// <summary>Peso que se va al trillar (cascarilla e impurezas), sobre el café seco.</summary>
    public decimal? PerdidaTrillaPct => Perdida(SecoKg, OroKg);

    public decimal? PerdidaTotalPct => Perdida(FrutaKg, OroKg);

    private static decimal? Perdida(decimal antes, decimal despues) =>
        antes > 0 && despues > 0 ? Math.Round((antes - despues) / antes * 100, 2) : null;

    // Con más de 70 kg secos por fanega, el café se secó con toda la cáscara (natural):
    // el pergamino da alrededor de 54 kg secos por fanega.
    private decimal SecoPorFanega => Cajuelas > 0 ? SecoKg / Fanegas : 0;
    private decimal OroEsperado => SecoPorFanega > 70 ? ReferenciaIcafe.OroDeNatural : ReferenciaIcafe.OroDePergamino;

    /// <summary>Todavía hay café de este lote sin secar o sin trillar: el rendimiento no es el final.</summary>
    public bool Incompleto => KgOroPorFanega is { } kg && (FaltaTrillar || FaltaSecar || (SecoKg == 0 && kg < 30));

    private bool FaltaTrillar => SecoKg > 0 && OroKg > 0 && OroKg / SecoKg < OroEsperado * 0.9m;
    private bool FaltaSecar => SecoKg > 0 && Cajuelas > 0 && SecoPorFanega < 40;

    /// <summary>Aviso cuando los pesos no cuadran con lo normal; null si todo se ve bien.</summary>
    public string? Aviso
    {
        get
        {
            if (KgOroPorFanega is not { } kg) return null;
            if (FaltaTrillar)
                return $"De los {SecoKg:N0}\u00A0kg secos hay {OroKg / SecoKg * 100:N0}\u00A0% en oro (lo normal es cerca de {OroEsperado * 100:N0}\u00A0%). Puede faltar café por trillar o por registrar.";
            if (FaltaSecar)
                return $"Para {Fanegas:N2} fanegas hay pocos kilos secos ({SecoPorFanega:N0} por fanega; lo normal es cerca de 54). Puede faltar café por secar o por registrar.";
            if (SecoKg > 0 && OroKg / SecoKg > OroEsperado * 1.1m)
                return $"Al trillar quedó el {OroKg / SecoKg * 100:N0}\u00A0% del café seco y lo normal es cerca de {OroEsperado * 100:N0}\u00A0%. Revisa si falta registrar café seco.";
            if (kg > 60)
                return "El rendimiento es más alto de lo normal. Revisa si faltan recolecciones por registrar.";
            if (Incompleto)
                return "Hay poco café oro para las fanegas recolectadas. Puede faltar café por trillar o por registrar.";
            return null;
        }
    }

    /// <summary>
    /// Suma varios lotes. Cada resultado usa solo los lotes que tienen los dos datos que compara:
    /// la fruta que todavía no se ha secado o trillado no baja el rendimiento del total.
    /// </summary>
    public static ResumenCafe Sumar(IEnumerable<EtapasCafe> lotes)
    {
        var lista = lotes.ToList();
        EtapasCafe De(Func<EtapasCafe, bool> cuales)
        {
            var l = lista.Where(cuales).ToList();
            return new EtapasCafe(l.Sum(x => x.Cajuelas), l.Sum(x => x.FrutaKg), l.Sum(x => x.SecoKg), l.Sum(x => x.OroKg), l.Sum(x => x.OroBaseKg));
        }
        return new ResumenCafe(
            De(_ => true),
            De(x => x.KgOroPorFanega is not null).KgOroPorFanega,
            De(x => x.PerdidaSecadoPct is not null).PerdidaSecadoPct,
            De(x => x.PerdidaTrillaPct is not null).PerdidaTrillaPct,
            lista.Where(x => x.KgOroPorFanega is null).Sum(x => x.Fanegas));
    }
}

/// <param name="FanegasSinOro">Fanegas de lotes que aún no tienen café oro; no entran en el rendimiento.</param>
public record ResumenCafe(EtapasCafe Total, decimal? KgOroPorFanega, decimal? PerdidaSecadoPct, decimal? PerdidaTrillaPct, decimal FanegasSinOro)
{
    public decimal? DiferenciaNacional => KgOroPorFanega - ReferenciaIcafe.KgOroPorFanegaNacional;
}
