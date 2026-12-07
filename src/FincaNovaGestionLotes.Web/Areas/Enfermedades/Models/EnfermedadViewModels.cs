using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.ViewSupport;

namespace FincaNovaGestionLotes.Web.Areas.Enfermedades.Models;

public class EnfermedadCrearViewModel
{
    [Required(ErrorMessage = "Selecciona la finca o el lote.")]
    [Display(Name = "Finca o lote")]
    public int TerrenoId { get; set; }

    [Required(ErrorMessage = "El nombre de la enfermedad es obligatorio.")]
    [StringLength(150)]
    [Display(Name = "Enfermedad")]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "La fecha de detección es obligatoria.")]
    [FechaValida]
    [Display(Name = "Fecha de detección")]
    public DateTime FechaDeteccion { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Indica la severidad.")]
    [Display(Name = "Severidad")]
    public string Severidad { get; set; } = string.Empty;

    [Required(ErrorMessage = "La descripción es obligatoria.")]
    [StringLength(500)]
    [Display(Name = "Descripción")]
    public string Descripcion { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    public IEnumerable<TerrenoOpcionViewModel> Terrenos { get; set; }
        = Enumerable.Empty<TerrenoOpcionViewModel>();
}

public class TerrenoOpcionViewModel
{
    public int Id { get; set; }
    public string Texto { get; set; } = string.Empty;
}

public class EnfermedadFiltroViewModel
{
    public int? TerrenoId { get; set; }

    public string? Nombre { get; set; }

    public string? Severidad { get; set; }

    public string? Estado { get; set; }

    [Display(Name = "Desde")]
    public DateTime? Desde { get; set; }

    [Display(Name = "Hasta")]
    public DateTime? Hasta { get; set; }

    public int Pagina { get; set; } = 1;

    public PaginaInfo Paginacion { get; set; } = new();

    public IReadOnlyList<EnfermedadListaViewModel> Resultados { get; set; }
        = Array.Empty<EnfermedadListaViewModel>();

    public IEnumerable<TerrenoOpcionViewModel> Terrenos { get; set; }
        = Enumerable.Empty<TerrenoOpcionViewModel>();
}

public class EnfermedadListaViewModel
{
    public int Id { get; set; }

    public int TerrenoId { get; set; }

    public string TerrenoCodigo { get; set; } = string.Empty;

    public string Nombre { get; set; } = string.Empty;

    public DateTime FechaDeteccion { get; set; }

    public string Severidad { get; set; } = string.Empty;

    public string Descripcion { get; set; } = string.Empty;

    public bool Atendida { get; set; }

    public bool EsRecurrencia { get; set; }

    public EstadoEnfermedad Estado { get; set; }
}

public class CierreEnfermedadViewModel
{
    [Required(ErrorMessage = "Selecciona el resultado final.")]
    [Display(Name = "Resultado final")]
    public ResultadoCierreEnfermedad? ResultadoCierre { get; set; }

    [Display(Name = "Tratamiento que resolvió el caso")]
    public int? TratamientoEfectivoId { get; set; }

    [Required(ErrorMessage = "El comentario de cierre es obligatorio.")]
    [StringLength(500)]
    [Display(Name = "Comentario de cierre")]
    public string? ComentarioCierre { get; set; }

    [Display(Name = "Verifiqué en campo que la enfermedad está controlada")]
    public bool Confirmo { get; set; }
}

public class TratamientoCrearViewModel
{
    public int EnfermedadId { get; set; }

    /// <summary>Fecha en que se detectó la enfermedad: el tratamiento no puede ser anterior.</summary>
    public DateTime FechaDeteccion { get; set; }

    [Required(ErrorMessage = "El tratamiento es obligatorio.")]
    [StringLength(250)]
    [Display(Name = "Tratamiento aplicado")]
    public string Tratamiento { get; set; } = string.Empty;

    [Required(ErrorMessage = "La fecha de aplicación es obligatoria.")]
    [FechaValida]
    [Display(Name = "Fecha de aplicación")]
    public DateTime FechaAplicacion { get; set; } = DateTime.Today;

    [StringLength(150)]
    [Display(Name = "Responsable")]
    public string? Responsable { get; set; }

    [StringLength(500)]
    [Display(Name = "Resultado")]
    public string? Resultado { get; set; }

    [Required(ErrorMessage = "Indica la efectividad del tratamiento.")]
    [Display(Name = "Efectividad")]
    public EfectividadTratamiento? Efectividad { get; set; }

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    public List<ProductoViewModel> Productos { get; set; }
        = new();

    /// <summary>Insumos del inventario que se pueden aplicar (HU-24).</summary>
    public IEnumerable<InsumoTratamientoOpcion> Insumos { get; set; }
        = Enumerable.Empty<InsumoTratamientoOpcion>();
}

public class ProductoViewModel
{
    /// <summary>
    /// Insumo del inventario. Si se elige, el nombre y la unidad salen del insumo
    /// y la cantidad se rebaja del stock (HU-24). Si no, se escriben a mano.
    /// </summary>
    [Display(Name = "Insumo del inventario")]
    public int? InsumoId { get; set; }

    [StringLength(150)]
    [Display(Name = "Producto")]
    public string? NombreProducto { get; set; }

    [Required(ErrorMessage = "La cantidad es obligatoria.")]
    [Range(0.01, 100000, ErrorMessage = "La cantidad debe estar entre 0,01 y 100 000.")]
    public decimal Cantidad { get; set; }

    [StringLength(30)]
    public string? Unidad { get; set; }

    public bool EstaVacio => InsumoId is null && string.IsNullOrWhiteSpace(NombreProducto) && Cantidad == 0;
}

public class InsumoTratamientoOpcion
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Unidad { get; set; } = string.Empty;
    public decimal StockActual { get; set; }
    public bool Vencido { get; set; }
}

public class EnfermedadEditarViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Selecciona la finca o el lote.")]
    [Display(Name = "Finca o lote")]
    public int TerrenoId { get; set; }

    [Required(ErrorMessage = "El nombre de la enfermedad es obligatorio.")]
    [StringLength(150)]
    [Display(Name = "Enfermedad")]
    public string Nombre { get; set; } = string.Empty;

    [Required(ErrorMessage = "La fecha de detección es obligatoria.")]
    [FechaValida]
    [Display(Name = "Fecha de detección")]
    public DateTime FechaDeteccion { get; set; }

    [Required(ErrorMessage = "Indica la severidad.")]
    [Display(Name = "Severidad")]
    public string Severidad { get; set; } = string.Empty;

    [Required(ErrorMessage = "La descripción es obligatoria.")]
    [StringLength(500)]
    [Display(Name = "Descripción")]
    public string Descripcion { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Observaciones")]
    public string? Observaciones { get; set; }

    public IEnumerable<TerrenoOpcionViewModel> Terrenos { get; set; }
        = Enumerable.Empty<TerrenoOpcionViewModel>();
}