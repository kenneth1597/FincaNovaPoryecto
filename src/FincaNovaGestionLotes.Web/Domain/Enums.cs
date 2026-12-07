namespace FincaNovaGestionLotes.Web.Domain;


public enum TipoTerreno
{
    Finca = 1,
    Lote = 2
}


public enum EstadoTerreno
{
    Activo = 1,
    Inactivo = 2,
    EnProduccion = 3,
    EnDescanso = 4
}

public enum TipoLabor
{
    Poda = 1,
    Atomizacion = 2,
    Limpia = 3,
    Fertilizacion = 4,
    Deshija = 5,
    Otra = 6
}

public enum EstadoLabor
{
    Pendiente = 1,
    EnProceso = 2,
    Finalizada = 3,
    /// <summary>Todos los asignados terminaron su parte; espera la aprobación del administrador o dueño.</summary>
    EnRevision = 4
}

public enum EstadoEnfermedad
{
    Activa = 1,
    EnTratamiento = 2,
    Cerrada = 3
}

public enum ResultadoCierreEnfermedad
{
    Controlada = 1,
    Erradicada = 2,
    PerdidaDePlantas = 3
}

public enum EfectividadTratamiento
{
    SinMejoria = 1,
    MejoriaParcial = 2,
    Efectivo = 3
}

public enum AccionAuditoria
{
    Crear = 1,
    Modificar = 2,
    Inactivar = 3,
    Eliminar = 4,
    IniciarSesion = 5,
    CerrarSesion = 6,
    /// <summary>Intento de inicio de sesión con correo o contraseña incorrectos.</summary>
    IntentoFallido = 7,
    /// <summary>Gasto o venta que se deja sin efecto con un motivo; el registro se conserva.</summary>
    Anular = 8
}

public enum TipoMovimientoInventario
{
    Entrada = 1,
    Salida = 2,
    Ajuste = 3
}

public enum UnidadVentaCafe
{
    Cajuela = 1,
    Fanega = 2,
    Kilogramo = 3
}

/// <summary>Cómo se vendió el café: recién recolectado (fruta), secado o ya procesado.</summary>
public enum TipoCafeVenta
{
    [System.ComponentModel.DataAnnotations.Display(Name = "Café en fruta")]
    Fruta = 1,
    [System.ComponentModel.DataAnnotations.Display(Name = "Café seco")]
    Seco = 2,
    [System.ComponentModel.DataAnnotations.Display(Name = "Café procesado")]
    Procesado = 3
}

public enum TipoDetallePago
{
    Jornada = 1,
    Cajuela = 2
}
