using FincaNovaGestionLotes.Web.Domain;
using FincaNovaGestionLotes.Web.Domain.Usuarios;
using FincaNovaGestionLotes.Web.ViewSupport;
using Microsoft.EntityFrameworkCore;

namespace FincaNovaGestionLotes.Web.Data;


public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();

        if (!await db.Empresas.AnyAsync())
        {
            // Los datos reales del propietario no van en el código: se configuran en EmpresaInicial.
            var config = services.GetRequiredService<IConfiguration>();
            db.Empresas.Add(new Empresa
            {
                Nombre = config["EmpresaInicial:Nombre"] ?? "Café Chaperno",
                Ubicacion = config["EmpresaInicial:Ubicacion"] ?? "Poás, Alajuela, Costa Rica",
                Propietario = config["EmpresaInicial:Propietario"],
                Telefono = config["EmpresaInicial:Telefono"]
            });
            await db.SaveChangesAsync();
        }

        // Una fila de parámetros por empresa; KgPorCajuela = 0 hasta que el administrador lo configure.
        var empresasSinParametros = await db.Empresas
            .Where(e => !db.ParametrosFinca.Any(p => p.EmpresaId == e.Id))
            .Select(e => e.Id)
            .ToListAsync();
        if (empresasSinParametros.Count > 0)
        {
            db.ParametrosFinca.AddRange(empresasSinParametros.Select(id => new ParametrosFinca
            {
                EmpresaId = id,
                CreadoPor = "Sistema"
            }));
            await db.SaveChangesAsync();
        }

        await CrearAdministradorInicialAsync(db, services);
    }

    private static async Task CrearAdministradorInicialAsync(AppDbContext db, IServiceProvider services)
    {
        if (await db.Usuarios.AnyAsync())
            return;

        var config = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));

        var email = config["AdminInicial:Email"];
        var nombre = config["AdminInicial:Nombre"];
        var password = config["AdminInicial:Password"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "No hay usuarios y no se configuró AdminInicial (Email y Password). " +
                "Nadie podrá iniciar sesión hasta que se configure.");
            return;
        }

        db.Usuarios.Add(new Usuario
        {
            Nombre = string.IsNullOrWhiteSpace(nombre) ? "Administrador" : nombre.Trim(),
            Email = email.Trim().ToLower(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Rol = Roles.Administrador,
            Activo = true,
            CreadoPor = "Sistema"
        });
        await db.SaveChangesAsync();

        logger.LogInformation("Administrador inicial creado: {Email}", email.Trim().ToLower());
    }
}
