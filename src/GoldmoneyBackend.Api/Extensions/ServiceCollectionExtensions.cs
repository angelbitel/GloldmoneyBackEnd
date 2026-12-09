using System.Text;
using System.Threading.RateLimiting;
using GoldmoneyBackend.Api.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

namespace GoldmoneyBackend.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers();
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Description = "Bearer {token}",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });
        });

        var jwtKey = configuration["Jwt:Key"] ?? "ChangeThisInProductionAndUseEnvVar";
        var jwtIssuer = configuration["Jwt:Issuer"] ?? "GoldmoneyBackend";
        var jwtAudience = configuration["Jwt:Audience"] ?? "GoldmoneyBackendClients";

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtIssuer,
                    ValidAudience = jwtAudience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
                policy.RequireRole("Admin"));

            options.AddPolicy(AuthorizationPolicies.Backoffice, policy =>
                policy.RequireRole("Admin", "Manager", "Analyst"));

            options.AddPolicy(AuthorizationPolicies.ClientesRead, policy =>
                policy.RequireRole("Admin", "Manager", "Analyst"));

            options.AddPolicy(AuthorizationPolicies.ClientesWrite, policy =>
                policy.RequireRole("Admin", "Manager"));

            options.AddPolicy(AuthorizationPolicies.ClientesDelete, policy =>
                policy.RequireRole("Admin"));

            options.AddPolicy(AuthorizationPolicies.Soporte, policy =>
                policy.RequireAuthenticatedUser().AddRequirements(new SoporteRequirement()));
        });
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, SoporteAuthorizationHandler>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Por IP del cliente (en Render, la de X-Forwarded-For: ver Program.cs). El límite es
            // holgado por si varias sucursales salen por la misma IP; el handler limita además por usuario.
            options.AddPolicy(RateLimitPolicies.RecuperacionContrasena, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(15),
                        QueueLimit = 0
                    }));

            // Inicio de sesión por IP: frena a quien prueba muchos usuarios desde un mismo equipo.
            // Holgado porque una sucursal entera sale por la misma IP y los aciertos también cuentan;
            // el bloqueo por usuario tras varios fallos está en LoginCommandHandler.
            options.AddPolicy(RateLimitPolicies.InicioSesion, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0
                    }));

            // El PIN es corto: pocos intentos por usuario para que no se pueda adivinar probando.
            options.AddPolicy(RateLimitPolicies.VerificacionPin, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.UsuarioResponsable()?.ToLowerInvariant() ?? "anonimo",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0
                    }));

            // Contraseñas de caja, supervisor y soporte: holgado para el trabajo normal,
            // pero corta los intentos masivos contra la clave de un administrador.
            options.AddPolicy(RateLimitPolicies.VerificacionClave, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.UsuarioResponsable()?.ToLowerInvariant() ?? "anonimo",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0
                    }));
        });

        return services;
    }
}