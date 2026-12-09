using GoldmoneyBackend.Api.Authorization;
using GoldmoneyBackend.Api.Contracts.Auth;
using GoldmoneyBackend.Application.Auth.Commands.CambiarMiPin;
using GoldmoneyBackend.Application.Auth.Commands.Login;
using GoldmoneyBackend.Application.Auth.Commands.RestablecerContrasena;
using GoldmoneyBackend.Application.Auth.Commands.SolicitarRestablecimientoContrasena;
using GoldmoneyBackend.Application.Auth.DTOs;
using GoldmoneyBackend.Application.Auth.Queries.GetUsuarios;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GoldmoneyBackend.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController : ControllerBase
{
    private readonly IMediator _mediator;

    public AuthController(IMediator mediator)
    {
        _mediator = mediator;
    }

    /// <summary>Inicia sesión. 429 si la IP hizo demasiadas peticiones o el usuario acumuló demasiados fallos.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.InicioSesion)]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthTokenDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var token = await _mediator.Send(new LoginCommand(request.UserName, request.Password), cancellationToken);
        return Ok(token);
    }

    /// <summary>
    /// Envía un enlace para restablecer la contraseña al correo registrado del usuario.
    /// Responde siempre igual, exista o no la cuenta, para no revelar qué usuarios existen.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.RecuperacionContrasena)]
    [HttpPost("recuperar-contrasena")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> RecuperarContrasena([FromBody] RecuperarContrasenaRequest request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new SolicitarRestablecimientoContrasenaCommand(request.UsuarioOCorreo), cancellationToken);
        return Accepted(new { message = "Si el usuario tiene un correo registrado, recibirá un enlace para restablecer la contraseña." });
    }

    /// <summary>Cambia la contraseña con el token del enlace recibido por correo.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.RecuperacionContrasena)]
    [HttpPost("restablecer-contrasena")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RestablecerContrasena([FromBody] RestablecerContrasenaRequest request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new RestablecerContrasenaCommand(request.Token, request.NuevaContrasena), cancellationToken);
        return NoContent();
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpGet("usuarios")]
    [ProducesResponseType(typeof(IReadOnlyList<UsuarioDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsuarios(CancellationToken cancellationToken)
    {
        var usuarios = await _mediator.Send(new GetUsuariosQuery(), cancellationToken);
        return Ok(usuarios);
    }

    /// <summary>El usuario conectado define su PIN (para abrir caja), confirmando con su contraseña.</summary>
    [Authorize(Policy = AuthorizationPolicies.Backoffice)]
    [EnableRateLimiting(RateLimitPolicies.VerificacionPin)]
    [HttpPut("mi-pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CambiarMiPin([FromBody] CambiarMiPinRequest request, CancellationToken cancellationToken)
    {
        if (User.UsuarioResponsable() is not { } usuario)
        {
            return Unauthorized();
        }

        await _mediator.Send(new CambiarMiPinCommand(usuario, request.Contrasena, request.Pin), cancellationToken);
        return NoContent();
    }
}
