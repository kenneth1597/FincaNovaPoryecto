using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FincaNovaGestionLotes.Web.Data;

/// <summary>
/// Hace pasar de uno en uno a los guardados que primero revisan un total y después escriben
/// (café disponible, horas del día). Sin esto, varios envíos a la vez verían todos el mismo total.
/// </summary>
public static class TurnoExclusivo
{
    public const string Cafe = "FincaNova.Cafe";
    public const string Horas = "FincaNova.Horas";

    /// <summary>Espera el turno dentro de la transacción abierta; se libera solo al terminarla.</summary>
    public static Task EsperarTurnoAsync(this DatabaseFacade db, string turno, CancellationToken ct = default)
    {
        if (db.CurrentTransaction is null)
            throw new InvalidOperationException("El turno necesita una transacción abierta.");

        return db.ExecuteSqlAsync($"""
            DECLARE @r int;
            EXEC @r = sp_getapplock @Resource = {turno}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @r < 0 THROW 50001, N'No se obtuvo el turno para guardar.', 1;
            """, ct);
    }
}
