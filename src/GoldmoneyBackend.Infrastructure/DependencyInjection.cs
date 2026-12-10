using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Infrastructure.Authentication;
using GoldmoneyBackend.Infrastructure.Authentication.Models;
using GoldmoneyBackend.Infrastructure.Correo;
using GoldmoneyBackend.Infrastructure.Persistence;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using GoldmoneyBackend.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldmoneyBackend.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection(JwtOptions.SectionName);
        var authSection = configuration.GetSection(AuthOptions.SectionName);

        services.Configure<JwtOptions>(options =>
        {
            options.Key = jwtSection["Key"] ?? string.Empty;
            options.Issuer = jwtSection["Issuer"] ?? string.Empty;
            options.Audience = jwtSection["Audience"] ?? string.Empty;
            options.ExpiresMinutes = int.TryParse(jwtSection["ExpiresMinutes"], out var minutes) ? minutes : 60;
        });

        services.Configure<AuthOptions>(options =>
        {
            var users = authSection.GetSection("Users").GetChildren();
            foreach (var user in users)
            {
                options.Users.Add(new AuthUser
                {
                    UserName = user["UserName"] ?? string.Empty,
                    Password = user["Password"] ?? string.Empty,
                    Roles = user.GetSection("Roles").GetChildren().Select(x => x.Value ?? string.Empty).Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                });
            }

            foreach (var usuario in authSection.GetSection("RolesUsuarios").GetChildren())
            {
                options.RolesUsuarios[usuario.Key] = usuario.GetChildren()
                    .Select(x => x.Value ?? string.Empty)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            }
        });

        var contrasenasSection = configuration.GetSection(ContrasenasOptions.SectionName);
        services.Configure<ContrasenasOptions>(options =>
        {
            options.Iteraciones = int.TryParse(contrasenasSection["Iteraciones"], out var iteraciones) ? iteraciones : 600_000;
            options.Pepper = contrasenasSection["Pepper"] ?? string.Empty;
        });
        services.AddSingleton<HasherContrasenas>();

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' no configurada.");

        // La base está en nivel de compatibilidad 100 (sin OPENJSON). Con esto EF traduce
        // lista.Contains(x) a IN (...) en vez de OPENJSON, que da "Incorrect syntax near '$'".
        const int nivelCompatibilidadBd = 100;

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql
                .MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)
                .UseCompatibilityLevel(nivelCompatibilidadBd)));

        services.AddDbContext<LegacyDataDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.UseCompatibilityLevel(nivelCompatibilidadBd)));

        services.AddScoped<IClienteRepository, ClienteRepository>();
        services.AddScoped<IClienteReadRepository, ClienteReadRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IClientesRepository, ClientesRepository>();
        services.AddScoped<IUsuariosRepository, UsuariosRepository>();
        services.AddScoped<IEmpresasRepository, EmpresasRepository>();
        services.AddScoped<IGruposRepository, GruposRepository>();
        services.AddScoped<IValorDelOroRepository, ValorDelOroRepository>();
        services.AddScoped<IParametrosEmpresaRepository, ParametrosEmpresaRepository>();
        services.AddScoped<ISesionesRepository, SesionesRepository>();
        services.AddScoped<IPaisesRepository, PaisesRepository>();
        services.AddScoped<IProvinciasRepository, ProvinciasRepository>();
        services.AddScoped<IDistritosRepository, DistritosRepository>();
        services.AddScoped<ICorregimientosRepository, CorregimientosRepository>();
        services.AddScoped<ICategoriasPrendaRepository, CategoriasPrendaRepository>();
        services.AddScoped<IContratoNumeracionRepository, ContratoNumeracionRepository>();
        services.AddScoped<ILegacyEmpenioRepository, LegacyEmpenioRepository>();
        services.AddScoped<IEmpeniosReadService, EmpeniosReadService>();
        services.AddScoped<IPagosReadService, PagosReadService>();
        services.AddScoped<IHistorialReadService, HistorialReadService>();
        services.AddScoped<ITableroGerenciaReadService, TableroGerenciaReadService>();
        services.AddScoped<IConsultasReadService, ConsultasReadService>();
        services.AddScoped<IAbonosRepository, AbonosRepository>();
        services.AddScoped<IRetirosRepository, RetirosRepository>();
        services.AddScoped<ICobrosRepository, CobrosRepository>();
        services.AddScoped<ITransaccionesContratoRepository, TransaccionesContratoRepository>();
        services.AddScoped<IAdministracionReadService, AdministracionReadService>();
        services.AddScoped<IContratosVencidosRepository, ContratosVencidosRepository>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IRolesUsuarioRepository, RolesUsuarioRepository>();
        services.AddMemoryCache();
        services.AddSingleton<IControlIntentosInicioSesion, ControlIntentosInicioSesion>();
        services.AddScoped<ICuentasUsuarioService, CuentasUsuarioService>();
        services.AddScoped<ISoporteService, SoporteService>();
        services.AddScoped<GoldmoneyBackend.Application.Soporte.Operaciones.ISoporteOperacionesRepository, SoporteOperacionesRepository>();
        services.AddScoped<GoldmoneyBackend.Application.Soporte.Operaciones.ISoporteCajaRepository, SoporteCajaRepository>();

        var correoSection = configuration.GetSection(CorreoOptions.SectionName);
        services.Configure<CorreoOptions>(options =>
        {
            options.Host = correoSection["Host"] ?? string.Empty;
            options.Port = int.TryParse(correoSection["Port"], out var port) ? port : 587;
            options.EnableSsl = !bool.TryParse(correoSection["EnableSsl"], out var enableSsl) || enableSsl;
            options.UserName = correoSection["UserName"] ?? string.Empty;
            options.Password = correoSection["Password"] ?? string.Empty;
            options.From = correoSection["From"] ?? string.Empty;
            options.FromName = correoSection["FromName"] ?? "GoldMoney";
            options.ResendApiKey = correoSection["ResendApiKey"] ?? string.Empty;
            options.BrevoApiKey = correoSection["BrevoApiKey"] ?? string.Empty;
            options.FrontendBaseUrl = correoSection["FrontendBaseUrl"] ?? "http://localhost:5173";
            options.RegistrarEnlaceEnLog = bool.TryParse(correoSection["RegistrarEnlaceEnLog"], out var registrar) && registrar;
        });
        // Proveedor según la clave configurada: Brevo, luego Resend (ambos por HTTPS); si no hay, SMTP.
        services.AddScoped<INotificadorCuentas>(sp =>
        {
            var correo = sp.GetRequiredService<IOptions<CorreoOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(correo.BrevoApiKey))
            {
                return ActivatorUtilities.CreateInstance<BrevoNotificadorCuentas>(sp);
            }

            return string.IsNullOrWhiteSpace(correo.ResendApiKey)
                ? ActivatorUtilities.CreateInstance<SmtpNotificadorCuentas>(sp)
                : ActivatorUtilities.CreateInstance<ResendNotificadorCuentas>(sp);
        });

        return services;
    }
}