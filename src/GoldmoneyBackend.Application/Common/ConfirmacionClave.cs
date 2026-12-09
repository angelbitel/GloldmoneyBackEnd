using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;

namespace GoldmoneyBackend.Application.Common;

/// <summary>
/// Confirmación con contraseña (FrmClaveUsuario del VB6) de operaciones que modifican muchos datos:
/// vale la clave del usuario conectado o la de un administrador.
/// </summary>
public static class ConfirmacionClave
{
    public const string Mensaje =
        "Estimado usuario, el usuario o la contraseña no son válidos. Confirme con su contraseña o con la de un administrador.";

    public static async Task ValidarAsync(
        ITransaccionesContratoRepository repository,
        string usuarioConectado,
        string? usuario,
        string? clave,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(clave)
            || !await repository.ValidarCredencialCajaAsync(usuarioConectado, usuario.Trim(), clave, cancellationToken))
        {
            throw new DomainValidationException(Mensaje);
        }
    }
}
