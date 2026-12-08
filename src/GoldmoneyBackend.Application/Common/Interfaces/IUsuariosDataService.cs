namespace GoldmoneyBackend.Application.Common.Interfaces;

public interface IUsuariosRepository
{
    Task<IReadOnlyList<UsuarioDbDto>> GetAllAsync(CancellationToken cancellationToken);
    Task<UsuarioDbDto?> GetByKeyAsync(string modulo, string nombreUsuario, CancellationToken cancellationToken);
    Task CreateAsync(UsuarioDbUpsertDto dto, CancellationToken cancellationToken);
    Task UpdateAsync(string modulo, string nombreUsuario, UsuarioDbUpsertDto dto, CancellationToken cancellationToken);
    Task DeleteAsync(string modulo, string nombreUsuario, CancellationToken cancellationToken);

    /// <summary>Solo los permisos de Seguridad del Sistema (sin tocar la contraseña ni el nombre).</summary>
    Task ActualizarPermisosAsync(string modulo, string nombreUsuario, UsuarioPermisosDto permisos, CancellationToken cancellationToken);
}

/// <summary>Permisos del usuario (frmSeguridadSistema del VB6). 1 = sí, 0 = no; StatusCuenta 0 = activa, 1 = bloqueada.</summary>
public sealed record UsuarioPermisosDto(
    decimal StatusCuenta,
    int IniciarDia,
    int AplicarDescuento,
    int UsuarioAdmin,
    int DatosRetroactivos,
    int EfectuarAnulacion,
    int AccesoCashDrawer,
    int UsuarioSoporte);
