using System.ComponentModel.DataAnnotations;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.ViewSupport;

namespace FincaNovaGestionLotes.Web.Areas.Labores.Models;

public class OpcionViewModel
{
    public int Id { get; set; }
    public string Texto { get; set; } = string.Empty;

    /// <summary>Terrenos: la finca a la que pertenece (o la propia, si es finca).</summary>
    public int? FincaId { get; set; }
    public bool EsFinca { get; set; }

    /// <summary>Terrenos: ubicación o referencia registrada al crear la finca o el lote.</summary>
    public string? Ubicacion { get; set; }

    /// <summary>Colaboradores: el cargo, mostrado bajo el nombre.</summary>
    public string? Detalle { get; set; }
}

public class LaborFiltroViewModel
{
    public int? TerrenoId { get; set; }

    public TipoLabor? Tipo { get; set; }

    public EstadoLabor? Estado { get; set; }

    public DateTime? Desde { get; set; }

    public DateTime? Hasta { get; set; }

    public bool SoloMias { get; set; }

    public bool TieneColaborador { get; set; }

    public bool EsAdmin { get; set; }

    /// <summary>Labores que esperan la aprobación del administrador o dueño.</summary>
    public int PorRevisar { get; set; }

    public int Pagina { get; set; } = 1;

    public PaginaInfo Paginacion { get; set; } = new();

    public IReadOnlyList<LaborListItemViewModel> Resultados { get; set; }
        = Array.Empty<LaborListItemViewModel>();

    public IEnumerable<OpcionViewModel> Terrenos { get; set; }
        = Enumerable.Empty<OpcionViewModel>();
}

public class LaborListItemViewModel
{
    public int Id { get; set; }
    public int TerrenoId { get; set; }
    public string TerrenoCodigo { get; set; } = string.Empty;
    public string TerrenoNombre { get; set; } = string.Empty;
    public TipoLabor Tipo { get; set; }
    public string? TipoOtro { get; set; }
    public string NombreLabor => Ui.NombreLabor(Tipo, TipoOtro);
    public DateTime Fecha { get; set; }
    public EstadoLabor Estado { get; set; }
    public decimal HorasTotales { get; set; }
    public decimal CostoTotal { get; set; }
    public decimal MiMonto { get; set; }
    public string? RegistradoPor { get; set; }
    public List<string> Colaboradores { get; set; } = new();
    public bool EsMia { get; set; }
}

public class LaborFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Selecciona la finca.")]
    [Display(Name = "Finca o lote")]
    public int? TerrenoId { get; set; }

    [Required(ErrorMessage = "Selecciona el tipo de labor.")]
    [Display(Name = "Tipo de labor")]
    public TipoLabor? Tipo { get; set; }

    [StringLength(100, ErrorMessage = Validaciones.LongitudMsg)]
    [RegularExpression(Validaciones.Texto, ErrorMessage = Validaciones.TextoMsg)]
    [Display(Name = "Especifique la labor")]
    public string? TipoOtro { get; set; }

    [Required(ErrorMessage = "La fecha es obligatoria.")]
    [DataType(DataType.Date)]
    [Display(Name = "Fecha de la labor")]
    public DateTime? Fecha { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Las observaciones son obligatorias.")]
    [StringLength(500, ErrorMessage = Validaciones.LongitudMsg)]
    [Display(Name = "Observaciones / instrucciones")]
    public string? Observaciones { get; set; }

    [Display(Name = "Colaboradores asignados")]
    public List<int> ColaboradoresIds { get; set; } = new();

    [Display(Name = "Ya se realizó este trabajo (registrar las horas ahora)")]
    public bool YaRealizado { get; set; }

    [Display(Name = "¿Cómo se registra el trabajo?")]
    public ModoRegistroAvance ModoTrabajo { get; set; } = ModoRegistroAvance.JornadaCompleta;

    [Range(0.25, 12, ErrorMessage = "Las horas deben ser mayores a cero y como máximo 12 por día.")]
    [Display(Name = "Horas trabajadas")]
    public decimal? HorasTrabajo { get; set; }

    public decimal HorasPorJornada { get; set; }

    public int? LaborAbiertaId { get; set; }

    public bool EsEdicion => Id != 0;

    public bool PuedeElegirColaboradores { get; set; }

    public string? ColaboradorPropio { get; set; }

    public IEnumerable<OpcionViewModel> Terrenos { get; set; }
        = Enumerable.Empty<OpcionViewModel>();

    public IEnumerable<OpcionViewModel> ColaboradoresDisponibles { get; set; }
        = Enumerable.Empty<OpcionViewModel>();
}

public class AvanceFormViewModel
{
    [Display(Name = "Colaborador")]
    public int? ColaboradorId { get; set; }

    [Required(ErrorMessage = "La fecha del avance es obligatoria.")]
    [DataType(DataType.Date)]
    [Display(Name = "Fecha")]
    public DateTime? Fecha { get; set; } = DateTime.Today;

    [Display(Name = "¿Cómo se registra el trabajo?")]
    public ModoRegistroAvance Modo { get; set; } = ModoRegistroAvance.JornadaCompleta;

    [Range(0.25, 12, ErrorMessage = "Las horas deben ser mayores a cero y como máximo 12 por día.")]
    [Display(Name = "Horas trabajadas")]
    public decimal? Horas { get; set; }

    [Required(ErrorMessage = "El comentario es obligatorio.")]
    [StringLength(500, ErrorMessage = Validaciones.LongitudMsg)]
    [Display(Name = "Comentario")]
    public string? Comentario { get; set; }
}

public enum ModoRegistroAvance
{
    JornadaCompleta = 1,
    PorHoras = 2
}

/// <summary>Aprobación final del administrador o dueño sobre una labor en revisión.</summary>
public class CierreFormViewModel
{
    [Required(ErrorMessage = "El comentario de cierre es obligatorio.")]
    [StringLength(500, ErrorMessage = Validaciones.LongitudMsg)]
    [Display(Name = "Comentario de la revisión")]
    public string? ComentarioCierre { get; set; }

    [Display(Name = "Verifiqué en campo que todo el trabajo asignado se realizó")]
    public bool Confirmo { get; set; }
}

/// <summary>El revisor rechaza la labor y la devuelve a los colaboradores.</summary>
public class DevolucionFormViewModel
{
    [Required(ErrorMessage = "Indica por qué se devuelve la labor.")]
    [StringLength(500, ErrorMessage = Validaciones.LongitudMsg)]
    [Display(Name = "Motivo de la devolución")]
    public string? Motivo { get; set; }
}

/// <summary>Un colaborador confirma que terminó su parte.</summary>
public class TerminarParteFormViewModel
{
    /// <summary>Solo lo usa el administrador para marcar la parte de otro colaborador.</summary>
    public int? ColaboradorId { get; set; }

    [StringLength(500, ErrorMessage = Validaciones.LongitudMsg)]
    [Display(Name = "Comentario (opcional)")]
    public string? Comentario { get; set; }
}

public class ColaboradorLaborViewModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Cargo { get; set; } = string.Empty;
    public bool Activo { get; set; }
    public decimal TarifaJornada { get; set; }
    public int Dias { get; set; }
    public decimal Horas { get; set; }
    public decimal Jornadas { get; set; }
    public decimal Costo { get; set; }
    public bool ParteTerminada { get; set; }
    public DateTime? FechaParteTerminada { get; set; }
    public string? ParteTerminadaPor { get; set; }
    public string? ComentarioParte { get; set; }
}

public class AvanceItemViewModel
{
    public DateTime Fecha { get; set; }
    public int ColaboradorId { get; set; }
    public string Colaborador { get; set; } = string.Empty;
    public decimal Horas { get; set; }
    public decimal Jornadas { get; set; }
    public decimal TarifaJornada { get; set; }
    public decimal Costo { get; set; }
    public string Comentario { get; set; } = string.Empty;
    public string? RegistradoPor { get; set; }
}

public class LaborDetalleViewModel
{
    public int Id { get; set; }
    public int TerrenoId { get; set; }
    public string TerrenoCodigo { get; set; } = string.Empty;
    public string TerrenoNombre { get; set; } = string.Empty;
    /// <summary>Si la labor es en un lote: la finca a la que pertenece.</summary>
    public string? FincaPadre { get; set; }
    /// <summary>Ubicación o referencia del lote (o de su finca si el lote no tiene).</summary>
    public string? Ubicacion { get; set; }
    public TipoLabor Tipo { get; set; }
    public string? TipoOtro { get; set; }
    public string NombreLabor => Ui.NombreLabor(Tipo, TipoOtro);
    public DateTime Fecha { get; set; }
    public string Observaciones { get; set; } = string.Empty;
    public string? RegistradoPor { get; set; }
    public EstadoLabor Estado { get; set; }
    public decimal HorasTotales { get; set; }
    public decimal CostoTotal { get; set; }
    public decimal HorasPorJornada { get; set; }
    public DateTime? FechaCierre { get; set; }
    public string? CerradaPor { get; set; }
    public string? ComentarioCierre { get; set; }
    public DateTime? FechaEnvioRevision { get; set; }
    public DateTime? FechaDevolucion { get; set; }
    public string? DevueltaPor { get; set; }
    public string? MotivoDevolucion { get; set; }

    public List<ColaboradorLaborViewModel> Colaboradores { get; set; } = new();
    public List<AvanceItemViewModel> Avances { get; set; } = new();

    public bool EsAdmin { get; set; }
    public bool PuedeActualizar { get; set; }
    public int? MiColaboradorId { get; set; }

    public bool PuedeVerMonto(int colaboradorId) => EsAdmin || colaboradorId == MiColaboradorId;

    public decimal TotalJornadas => HorasPorJornada <= 0 ? 0 : HorasTotales / HorasPorJornada;

    public AvanceFormViewModel NuevoAvance { get; set; } = new();
    public CierreFormViewModel Cierre { get; set; } = new();
    public DevolucionFormViewModel Devolucion { get; set; } = new();
    public TerminarParteFormViewModel TerminarParte { get; set; } = new();

    public ColaboradorLaborViewModel? MiParte =>
        MiColaboradorId is { } mio ? Colaboradores.FirstOrDefault(c => c.Id == mio) : null;

    public int PartesTerminadas => Colaboradores.Count(c => c.ParteTerminada);

    /// <summary>Se aceptan horas, insumos y confirmaciones solo mientras nadie la ha enviado a revisión.</summary>
    public bool Abierta => Estado is EstadoLabor.Pendiente or EstadoLabor.EnProceso;

    /// <summary>Labor programada: todavía no admite horas ni insumos.</summary>
    public bool EsFutura => Fecha.Date > DateTime.Today;

    // HU-24 esc. 2: insumos consumidos en la labor, rebajados del inventario.
    public List<LaborInsumoItemViewModel> Insumos { get; set; } = new();
    public List<OpcionViewModel> InsumosDisponibles { get; set; } = new();
    public LaborInsumoFormViewModel NuevoInsumo { get; set; } = new();
}

public class LaborInsumoItemViewModel
{
    public int Id { get; set; }
    public string Insumo { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public string Unidad { get; set; } = string.Empty;
}

public class LaborInsumoFormViewModel
{
    [Required(ErrorMessage = "Selecciona el insumo utilizado.")]
    [Display(Name = "Insumo")]
    public int? InsumoId { get; set; }

    [Required(ErrorMessage = "Indica la cantidad utilizada.")]
    [Range(0.01, 100000000, ErrorMessage = "La cantidad debe ser mayor a cero.")]
    [Display(Name = "Cantidad utilizada")]
    public decimal? Cantidad { get; set; }
}
