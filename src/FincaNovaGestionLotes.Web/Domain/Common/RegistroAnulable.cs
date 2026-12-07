using System.ComponentModel.DataAnnotations;

namespace FincaNovaGestionLotes.Web.Domain.Common;

/// <summary>
/// Registro de dinero que no se borra: si se anotó por error se anula con su motivo.
/// Sigue en la base, pero el filtro de AppDbContext lo deja fuera de todos los cálculos.
/// </summary>
public abstract class RegistroAnulable : AuditableEntity
{
    public bool Anulado { get; private set; }

    [StringLength(500)]
    public string? MotivoAnulacion { get; private set; }

    [StringLength(150)]
    public string? AnuladoPor { get; private set; }

    public DateTime? FechaAnulacion { get; private set; }

    public void Anular(string motivo, string usuario)
    {
        Anulado = true;
        MotivoAnulacion = motivo;
        AnuladoPor = usuario;
        FechaAnulacion = DateTime.Now;
    }
}
