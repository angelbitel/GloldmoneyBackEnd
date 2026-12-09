using GoldmoneyBackend.Application.Common;
using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;
using MediatR;

namespace GoldmoneyBackend.Application.Sesiones.Commands.ActualizarSaldos;

/// <summary>
/// SADE "Actualizar saldos": recalcula saldo_actual e interes_mensual de los contratos que usan la caja.
/// Con <see cref="Aplicar"/> = false solo devuelve el impacto (vista previa) sin modificar datos.
/// Aplicar exige confirmar con la contraseña del usuario conectado o la de un administrador.
/// </summary>
public sealed record ActualizarSaldosCommand(
    string CodigoEmpresaCaja,
    bool Aplicar,
    string? UsuarioConectado = null,
    string? Usuario = null,
    string? Clave = null) : IRequest<ActualizacionSaldosDto>, Common.Behaviors.IRequestConDatosSensibles;

public sealed class ActualizarSaldosCommandHandler : IRequestHandler<ActualizarSaldosCommand, ActualizacionSaldosDto>
{
    private readonly ISesionesRepository _sesiones;
    private readonly ITransaccionesContratoRepository _transacciones;

    public ActualizarSaldosCommandHandler(ISesionesRepository sesiones, ITransaccionesContratoRepository transacciones)
    {
        _sesiones = sesiones;
        _transacciones = transacciones;
    }

    public async Task<ActualizacionSaldosDto> Handle(ActualizarSaldosCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.CodigoEmpresaCaja))
            throw new DomainValidationException("Estimado usuario, no ha seleccionado la empresa.");

        if (request.Aplicar)
        {
            if (string.IsNullOrWhiteSpace(request.UsuarioConectado))
                throw new DomainValidationException("Estimado usuario, no se encontró el usuario de la sesión.");

            await ConfirmacionClave.ValidarAsync(_transacciones, request.UsuarioConectado, request.Usuario, request.Clave, cancellationToken);
        }

        return await _sesiones.ActualizarSaldosAsync(request.CodigoEmpresaCaja, request.Aplicar, cancellationToken);
    }
}
