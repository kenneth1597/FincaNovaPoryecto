using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Auditoria;

namespace FincaNovaGestionLotes.Web.Services.Auditoria;

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly NombresAuditoria _nombres;

    public AuditService(AppDbContext db, IHttpContextAccessor httpContextAccessor, NombresAuditoria nombres)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
        _nombres = nombres;
    }

    public async Task RegistrarAsync(AccionAuditoria accion, string entidad, string entidadId, string descripcion,
        string? valorAnterior = null, string? valorNuevo = null, string? usuario = null)
    {
        var http = _httpContextAccessor.HttpContext;
        var registro = new AuditLog
        {
            // Se guarda en UTC; la bitácora lo muestra en hora de Costa Rica.
            FechaHora = DateTime.UtcNow,
            UsuarioId = http?.Session.GetInt32("UsuarioId"),
            Usuario = usuario
                      ?? http?.Session.GetString("UsuarioNombre")
                      ?? http?.User?.Identity?.Name,
            DireccionIp = http?.Connection.RemoteIpAddress?.ToString(),
            Modulo = http?.GetRouteValue("area")?.ToString() ?? http?.GetRouteValue("controller")?.ToString(),
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId,
            Descripcion = descripcion,
            ValorAnterior = valorAnterior,
            ValorNuevo = valorNuevo
        };
        await _nombres.TraducirAsync(new[] { registro });
        _db.AuditLogs.Add(registro);
        await _db.SaveChangesAsync();
    }
}
