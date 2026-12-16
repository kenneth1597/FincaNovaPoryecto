using System.Globalization;
using System.Threading.RateLimiting;
using FincaNovaGestionLotes.Web.Data;
using FincaNovaGestionLotes.Web.Services.Auditoria;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using FincaNovaGestionLotes.Web.Services;
using FincaNovaGestionLotes.Web.Filters;
using FincaNovaGestionLotes.Web.Services.Labores;
using FincaNovaGestionLotes.Web.Services.Inventario;
using QuestPDF.Infrastructure;
using FincaNovaGestionLotes.Web.Services.Reportes;
using FincaNovaGestionLotes.Web.Services.Seguridad;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Números y fechas como se escriben en Costa Rica (₡1 500,50) en toda la app,
// sin importar el idioma del navegador ni el del servidor.
var culturaCr = CultureInfo.GetCultureInfo("es-CR");
CultureInfo.DefaultThreadCurrentCulture = culturaCr;
CultureInfo.DefaultThreadCurrentUICulture = culturaCr;

QuestPDF.Settings.License = LicenseType.Community;

builder.Services.AddControllersWithViews(options =>
{
    options.ModelBinderProviders.Insert(0, new DecimalModelBinderProvider());
    options.Filters.Add<RequiereSesionFilter>();
    // Todo formulario (POST) debe traer su token, aunque a la acción se le olvide pedirlo.
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add<RangoFechasFilter>();
    options.Filters.Add<MensajesObligatoriosFilter>();
    options.ModelMetadataDetailsProviders.Add(new MensajesValidacionEspanol());

    var mensajes = options.ModelBindingMessageProvider;
    mensajes.SetValueMustBeANumberAccessor(campo => $"{campo} debe ser un número.");
    mensajes.SetValueMustNotBeNullAccessor(valor => MensajesObligatoriosFilter.TextoGeneral);
    mensajes.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"El valor «{valor}» no es válido para {campo}.");
    mensajes.SetValueIsInvalidAccessor(valor => $"El valor «{valor}» no es válido.");
    mensajes.SetUnknownValueIsInvalidAccessor(campo => $"El valor indicado no es válido para {campo}.");
    mensajes.SetMissingBindRequiredValueAccessor(campo => $"Falta el valor de {campo}.");
    mensajes.SetMissingKeyOrValueAccessor(() => "Falta un valor obligatorio.");
    mensajes.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"El valor «{valor}» no es válido.");
    mensajes.SetNonPropertyUnknownValueIsInvalidAccessor(() => "El valor indicado no es válido.");
    mensajes.SetNonPropertyValueMustBeANumberAccessor(() => "El campo debe ser un número.");
    mensajes.SetMissingRequestBodyRequiredValueAccessor(() => "Falta información obligatoria en la solicitud.");
});

builder.Services.AddHttpContextAccessor();

// Fuera de desarrollo las cookies solo viajan por HTTPS.
var esDesarrollo = builder.Environment.IsDevelopment();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.Name = "FincaNova.Sesion";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = esDesarrollo ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(180));

// Nginx está en el mismo servidor: de él (y solo de él) se toma la IP y el protocolo reales del visitante.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

// Límite por IP: frena a quien prueba contraseñas o pide correos de recuperación sin parar.
builder.Services.AddRateLimiter(options =>
{
    static RateLimitPartition<string> PorIp(HttpContext http, int permitidos, int minutos) =>
        RateLimitPartition.GetFixedWindowLimiter(IntentosContrasena.OrigenDe(http),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitidos, Window = TimeSpan.FromMinutes(minutos) });

    options.AddPolicy("login", http => PorIp(http, 20, 5));
    options.AddPolicy("recuperacion", http => PorIp(http, 5, 15));
    options.OnRejected = (context, _) =>
    {
        context.HttpContext.Response.Redirect("/Account/Login?espera=true");
        return ValueTask.CompletedTask;
    };
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddSingleton<IntentosContrasena>();
builder.Services.AddTransient<IEmailService, SmtpEmailService>();

builder.Services.AddScoped<NombresAuditoria>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IInventarioService, InventarioService>();
builder.Services.AddScoped<ReporteProduccionService>();
builder.Services.AddScoped<ReporteProduccionExportService>();
builder.Services.AddScoped<ReporteFinancieroExportService>();
builder.Services.AddScoped<CostoProduccionService>();
builder.Services.AddScoped<MovimientosFinancierosService>();
builder.Services.AddScoped<FincaNovaGestionLotes.Web.Services.Pagos.PagosTrabajadoresService>();
builder.Services.AddScoped<FincaNovaGestionLotes.Web.Services.Ventas.DisponibilidadCafeService>();
builder.Services.AddScoped<FincaNovaGestionLotes.Web.Services.Produccion.ControlProduccionService>();

builder.Services.Configure<ParametrosJornada>(builder.Configuration.GetSection("Jornada"));
builder.Services.Configure<FincaNovaGestionLotes.Web.Services.Produccion.ParametrosRecoleccion>(builder.Configuration.GetSection("Recoleccion"));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

app.UseForwardedHeaders();
app.UseCabecerasSeguridad(esDesarrollo);

if (!esDesarrollo)
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Las respuestas de error sin contenido (404, 400…) muestran la página de error de la aplicación.
app.UseStatusCodePagesWithReExecute("/Home/Error", "?codigo={0}");

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culturaCr),
    SupportedCultures = [culturaCr],
    SupportedUICultures = [culturaCr],
    RequestCultureProviders = []
});

app.UseSession();

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
