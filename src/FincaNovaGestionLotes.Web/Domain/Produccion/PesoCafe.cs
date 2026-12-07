using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain.Common;
using FincaNovaGestionLotes.Web.Domain.Terrenos;

namespace FincaNovaGestionLotes.Web.Domain.Produccion;

/// <summary>Lo que tienen en común el peso después del secado y el del café procesado.</summary>
public abstract class PesoCafe : AuditableEntity
{
    public int TerrenoId { get; set; }
    public Terreno Terreno { get; set; } = null!;

    public int PeriodoProductivoId { get; set; }
    public PeriodoProductivo PeriodoProductivo { get; set; } = null!;

    /// <summary>Garantiza que el lote esté asignado al período.</summary>
    public PeriodoTerreno PeriodoTerreno { get; set; } = null!;

    public DateTime Fecha { get; set; }

    [Range(0.01, 100000000)]
    public decimal PesoKg { get; set; }

    [StringLength(500)]
    public string? Observaciones { get; set; }

    [StringLength(150)]
    public string? RegistradoPor { get; set; }
}
