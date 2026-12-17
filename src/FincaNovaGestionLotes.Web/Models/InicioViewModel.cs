namespace FincaNovaGestionLotes.Web.Models;

/// <summary>Resumen de la finca para la pantalla de Inicio (solo lectura).</summary>
public class InicioViewModel
{
    // Cosecha en curso (o la más reciente si no hay una abierta).
    public string? Periodo { get; set; }
    public DateTime? PeriodoInicio { get; set; }
    public DateTime? PeriodoFin { get; set; }
    public bool PeriodoCerrado { get; set; }
    public int? DiasDeCosecha { get; set; }

    public decimal Cajuelas { get; set; }
    public decimal PesoKg { get; set; }
    public int Recolecciones { get; set; }

    public decimal Ingresos { get; set; }
    /// <summary>Gastos, pago de recolección y mano de obra de labores, igual que en Control financiero.</summary>
    public decimal Egresos { get; set; }
    public decimal Balance => Ingresos - Egresos;

    /// <summary>No hay ninguna cosecha empezada: la que se muestra es la próxima.</summary>
    public bool PeriodoFuturo => PeriodoInicio > DateTime.Today;
    public bool PeriodoTerminado => !PeriodoCerrado && PeriodoFin?.Date < DateTime.Today;
    /// <summary>Costo de producción por cajuela (gastos + recolección + labores), igual que en Finanzas.</summary>
    public decimal? CostoPorCajuela { get; set; }

    /// <summary>Cajuelas recolectadas por semana, de la más antigua a la más reciente.</summary>
    public IReadOnlyList<SemanaCajuelasViewModel> Semanas { get; set; } = Array.Empty<SemanaCajuelasViewModel>();

    /// <summary>Calendario de recolección: un registro por día, desde el lunes de la primera semana mostrada.</summary>
    public IReadOnlyList<DiaCajuelasViewModel> Dias { get; set; } = Array.Empty<DiaCajuelasViewModel>();

    public int DiasConRecoleccion { get; set; }
    public decimal PromedioPorDia => DiasConRecoleccion > 0 ? Cajuelas / DiasConRecoleccion : 0;

    // Lo que requiere atención.
    public int AlertasStock { get; set; }
    public IReadOnlyList<string> InsumosEnMinimo { get; set; } = Array.Empty<string>();
    public int LaboresEnRevision { get; set; }
    public int EnfermedadesAbiertas { get; set; }
    public decimal GastosSinPeriodo { get; set; }

    /// <summary>Recolecciones sin precio por cajuela: no se pueden pagar.</summary>
    public int RecoleccionesSinPrecio { get; set; }
    /// <summary>Lo mismo que «Por pagar» en Pagos a trabajadores, hasta hoy.</summary>
    public decimal PorPagar { get; set; }
    public int TrabajadoresPorPagar { get; set; }

    public bool TodoAlDia => RecoleccionesSinPrecio == 0 && PorPagar == 0 && AlertasStock == 0 && LaboresEnRevision == 0 && EnfermedadesAbiertas == 0 && GastosSinPeriodo == 0;

    // Datos de los accesos por módulo.
    public int Fincas { get; set; }
    public int Lotes { get; set; }
    public decimal CajuelasEstaSemana { get; set; }
    public int LaboresAbiertas { get; set; }
    public int ColaboradoresActivos { get; set; }
    public int InsumosActivos { get; set; }
    public int VentasCosecha { get; set; }
    public decimal GastosDelMes { get; set; }
    public int UsuariosActivos { get; set; }
    public string? UltimaAccion { get; set; }
    public string? UltimaAccionUsuario { get; set; }
    public DateTime? UltimaAccionFecha { get; set; }
}

public class SemanaCajuelasViewModel
{
    public DateTime Inicio { get; set; }
    public decimal Cajuelas { get; set; }
}

public class DiaCajuelasViewModel
{
    public DateTime Fecha { get; set; }
    public decimal Cajuelas { get; set; }

    /// <summary>Fuera de la cosecha (antes de que empezara o después de su fecha final): se dibuja vacío.</summary>
    public bool FueraDeRango { get; set; }

    /// <summary>Todavía no llega, pero está dentro de la cosecha.</summary>
    public bool PorVenir { get; set; }
}
