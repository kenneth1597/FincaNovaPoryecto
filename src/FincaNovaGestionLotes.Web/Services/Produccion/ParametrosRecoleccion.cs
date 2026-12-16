namespace FincaNovaGestionLotes.Web.Services.Produccion;

public class ParametrosRecoleccion
{
    /// <summary>
    /// Máximo de cajuelas que un colaborador puede entregar en un mismo día, sumando todas sus entregas.
    /// Un recolector rinde de 10 a 25 cajuelas diarias; el tope evita errores de digitación (ej. 500 en vez de 5,00).
    /// </summary>
    public decimal MaximoCajuelasDia { get; set; } = 40;
}
