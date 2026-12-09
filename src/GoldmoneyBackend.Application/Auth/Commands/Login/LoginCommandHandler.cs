using GoldmoneyBackend.Application.Auth.DTOs;
using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;
using MediatR;

namespace GoldmoneyBackend.Application.Auth.Commands.Login;

public sealed class LoginCommandHandler : IRequestHandler<LoginCommand, AuthTokenDto>
{
    public const string MensajeBloqueo =
        "Demasiados intentos fallidos para este usuario. Espere 15 minutos o restablezca su contraseña.";

    private readonly IAuthService _authService;
    private readonly IControlIntentosInicioSesion _intentos;

    public LoginCommandHandler(IAuthService authService, IControlIntentosInicioSesion intentos)
    {
        _authService = authService;
        _intentos = intentos;
    }

    public async Task<AuthTokenDto> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        // Bloqueado: ni siquiera se valida la clave, así no se puede seguir probando.
        if (_intentos.EstaBloqueado(request.UserName))
        {
            throw new TooManyAttemptsDomainException(MensajeBloqueo);
        }

        var token = await _authService.LoginAsync(request.UserName, request.Password, cancellationToken);

        if (token is null)
        {
            _intentos.RegistrarFallo(request.UserName);
            throw new UnauthorizedAccessException("Credenciales invalidas.");
        }

        _intentos.Reiniciar(request.UserName);
        return token;
    }
}
