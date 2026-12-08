using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Application.Soporte;
using Microsoft.AspNetCore.Authorization;

namespace GoldmoneyBackend.Api.Authorization;

/// <summary>El usuario conectado es del equipo de soporte: rol Admin o usuario_soporte / usuario_admin activo en USUARIOS.</summary>
public sealed class SoporteRequirement : IAuthorizationRequirement;

public sealed class SoporteAuthorizationHandler : AuthorizationHandler<SoporteRequirement>
{
    private readonly ISoporteService _soporte;

    public SoporteAuthorizationHandler(ISoporteService soporte)
    {
        _soporte = soporte;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, SoporteRequirement requirement)
    {
        if (context.User.UsuarioResponsable() is not { } usuario) return;

        var esAdmin = context.User.IsInRole("Admin");
        if (await _soporte.EsSoporteAsync(new UsuarioSoporte(usuario, esAdmin), CancellationToken.None))
            context.Succeed(requirement);
    }
}
