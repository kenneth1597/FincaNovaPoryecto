using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain.Colaboradores;
using FincaNovaGestionLotes.Web.Domain.Common;
using FincaNovaGestionLotes.Web.Domain.Terrenos;

namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>Recolección diaria en cajuelas por trabajador y lote (HU-11, HU-12, HU-13).</summary>
public class Recoleccion : AuditableEntity
{
    public int ColaboradorId { get; set; }
    public Colaborador Colaborador { get; set; } = null!;

    public int TerrenoId { get; set; }
    public Terreno Terreno { get; set; } = null!;

    public int PeriodoProductivoId { get; set; }
    public PeriodoProductivo PeriodoProductivo { get; set; } = null!;

    /// <summary>Garantiza que el lote esté asignado al período.</summary>
    public PeriodoTerreno PeriodoTerreno { get; set; } = null!;

    public DateTime Fecha { get; set; }

    /// <summary>Hora de la entrega. Los registros anteriores a este campo quedan sin hora.</summary>
    public TimeOnly? Hora { get; set; }

    [Range(0.01, 100000)]
    public decimal Cajuelas { get; set; }

    /// <summary>Conversión vigente al registrar; se guarda para no alterar el histórico.</summary>
    public decimal KgPorCajuela { get; set; }

    /// <summary>Columna calculada en la base: Cajuelas * KgPorCajuela (HU-13).</summary>
    public decimal PesoEstimadoKg { get; private set; }

    /// <summary>Precio pagado por cajuela en esta recolección; puede variar dentro del mismo período.
    /// Los registros anteriores a este campo quedan en 0 hasta que se les asigne la tarifa.</summary>
    [Display(Name = "Precio por cajuela")]
    [Range(0, 1000000, ErrorMessage = "El precio por cajuela debe ser mayor a cero y no pasar de ₡1 000 000.")]
    public decimal TarifaCajuela { get; set; }

    /// <summary>Columna calculada en la base: Cajuelas * TarifaCajuela.</summary>
    public decimal MontoPago { get; private set; }

    [StringLength(500)]
    public string? Observaciones { get; set; }

    [StringLength(150)]
    public string? RegistradoPor { get; set; }

    /// <summary>
    /// Eliminación lógica: la recolección deja de contar en la app pero queda en la base
    /// (con quién y cuándo la eliminó en ModificadoPor/FechaModificacion y en la bitácora).
    /// </summary>
    public bool Eliminado { get; set; }
}
