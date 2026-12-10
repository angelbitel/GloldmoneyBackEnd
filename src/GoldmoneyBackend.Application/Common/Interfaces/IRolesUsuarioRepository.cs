namespace GoldmoneyBackend.Application.Common.Interfaces;

/// <summary>Rol del catálogo ROLES. <see cref="Codigo"/> es el que usan las políticas (Admin, Manager, Analyst).</summary>
public sealed record RolUsuarioDto(int IdRol, string Codigo, string Nombre, string? Descripcion);

/// <summary>
/// Catálogo de roles. <see cref="Disponible"/> = false mientras no se aplique
/// deploy/sql/roles_usuarios.sql: entonces los roles salen de la regla automática.
/// </summary>
public sealed record RolesUsuarioDto(bool Disponible, IReadOnlyList<RolUsuarioDto> Roles);

/// <summary>Roles guardados en la base (tabla ROLES y USUARIOS.id_rol).</summary>
public interface IRolesUsuarioRepository
{
    Task<RolesUsuarioDto> GetRolesAsync(CancellationToken cancellationToken);

    /// <summary>id_rol de cada usuario que lo tiene asignado (nombre sin espacios, sin distinguir mayúsculas).</summary>
    Task<IReadOnlyDictionary<string, int>> GetRolPorUsuarioAsync(CancellationToken cancellationToken);

    /// <summary>Código del rol asignado al usuario; null si no tiene o la tabla aún no existe.</summary>
    Task<string?> GetCodigoRolAsync(string nombreUsuario, CancellationToken cancellationToken);

    /// <summary>Asigna el rol en todas las filas (módulos) del usuario; null lo deja automático.</summary>
    Task AsignarRolAsync(string nombreUsuario, int? idRol, CancellationToken cancellationToken);
}

/// <summary>Roles que recibe el token según el rol guardado: cada rol incluye los de menos privilegios.</summary>
public static class RolesUsuario
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Analyst = "Analyst";

    public static IReadOnlyList<string> Expandir(string codigo) => codigo.Trim() switch
    {
        var c when c.Equals(Admin, StringComparison.OrdinalIgnoreCase) => [Admin, Manager, Analyst],
        var c when c.Equals(Manager, StringComparison.OrdinalIgnoreCase) => [Manager, Analyst],
        var c when c.Equals(Analyst, StringComparison.OrdinalIgnoreCase) => [Analyst],
        var c => [c],
    };
}
