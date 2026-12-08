using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;

namespace GoldmoneyBackend.Application.Soporte.Operaciones;

/// <summary>
/// Re-autenticación de cada operación de soporte (FrmClaveUsuario del VB6): el usuario y la clave
/// se validan igual que en el inicio de sesión y el usuario debe ser de soporte o administrador
/// con la cuenta activa. Los errores son 400 (nunca 401, que cerraría la sesión del front).
/// </summary>
public interface IAutorizacionSoporte
{
    Task<ContextoSoporte> AutorizarAsync(string usuarioConectado, string? usuario, string? clave, CancellationToken cancellationToken);
}

public sealed class AutorizacionSoporte : IAutorizacionSoporte
{
    private static readonly TimeZoneInfo ZonaHorariaEmpresa = TimeZoneInfo.FindSystemTimeZoneById("America/Panama");

    private readonly IAuthService _auth;
    private readonly ISoporteService _soporte;

    public AutorizacionSoporte(IAuthService auth, ISoporteService soporte)
    {
        _auth = auth;
        _soporte = soporte;
    }

    public async Task<ContextoSoporte> AutorizarAsync(
        string usuarioConectado, string? usuario, string? clave, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(usuarioConectado))
            throw new DomainValidationException("Estimado usuario, no se encontró el usuario de la sesión.");

        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(clave))
            throw new DomainValidationException(
                "Estimado usuario, ingrese el usuario y la clave de un usuario de soporte para autorizar la operación.");

        var nombre = usuario.Trim();
        var token = await _auth.LoginAsync(nombre, clave, cancellationToken)
            ?? throw new DomainValidationException("Estimado usuario, el usuario o la clave de autorización son incorrectos.");

        var esAdmin = token.Roles.Contains("Admin", StringComparer.OrdinalIgnoreCase);
        if (!await _soporte.EsSoporteAsync(new UsuarioSoporte(nombre, esAdmin), cancellationToken))
            throw new DomainValidationException(
                $"Estimado usuario, el usuario {nombre} no está autorizado para efectuar operaciones de soporte.");

        return new ContextoSoporte(
            Recortar(usuarioConectado),
            Recortar(nombre),
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ZonaHorariaEmpresa));
    }

    // usuario_responsable / usuario_ajuste son varchar(14) en las tablas legacy.
    private static string Recortar(string usuario)
    {
        var valor = usuario.Trim();
        return valor.Length > 14 ? valor[..14] : valor;
    }
}
