namespace FincaNovaGestionLotes.Web.Services.Labores;

public class ParametrosJornada
{
    public decimal HorasPorJornada { get; set; } = 6;

    public decimal TarifaPorDefecto { get; set; } = 10000;

    /// <summary>
    /// Máximo de horas que un colaborador puede registrar en un mismo día, sumando todas sus labores.
    /// 12 h = jornada ordinaria de 8 h + 4 h extra (tope del Código de Trabajo).
    /// </summary>
    public decimal MaximoHorasDia { get; set; } = 12;
}
