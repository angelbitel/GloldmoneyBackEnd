using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>
/// Tabla ROLES y columna USUARIOS.id_rol (deploy/sql/roles_usuarios.sql). Va con SQL directo y no
/// en la entidad de USUARIOS para que el resto del sistema siga funcionando en una base que aún
/// no tiene el script aplicado.
/// </summary>
public sealed class RolesUsuarioRepository : IRolesUsuarioRepository
{
    // Una vez creada la tabla no desaparece: basta con comprobarlo hasta encontrarla.
    private static volatile bool _disponible;

    private readonly LegacyDataDbContext _dbContext;

    public RolesUsuarioRepository(LegacyDataDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<RolesUsuarioDto> GetRolesAsync(CancellationToken cancellationToken)
    {
        if (!await DisponibleAsync(cancellationToken))
            return new RolesUsuarioDto(false, []);

        var roles = await _dbContext.Database.SqlQuery<RolUsuarioDto>($"""
            SELECT id_rol AS IdRol, RTRIM(codigo) AS Codigo, RTRIM(nombre) AS Nombre, descripcion AS Descripcion
            FROM dbo.ROLES
            """).ToListAsync(cancellationToken);

        return new RolesUsuarioDto(true, roles.OrderBy(r => r.IdRol).ToList());
    }

    public async Task<IReadOnlyDictionary<string, int>> GetRolPorUsuarioAsync(CancellationToken cancellationToken)
    {
        if (!await DisponibleAsync(cancellationToken))
            return new Dictionary<string, int>();

        var filas = await _dbContext.Database.SqlQuery<RolDeUsuarioFila>($"""
            SELECT RTRIM(nombre_usuario) AS NombreUsuario, MIN(id_rol) AS IdRol
            FROM dbo.USUARIOS
            WHERE id_rol IS NOT NULL
            GROUP BY RTRIM(nombre_usuario)
            """).ToListAsync(cancellationToken);

        return filas
            .GroupBy(f => f.NombreUsuario, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Min(f => f.IdRol), StringComparer.OrdinalIgnoreCase);
    }

    public async Task<string?> GetCodigoRolAsync(string nombreUsuario, CancellationToken cancellationToken)
    {
        if (!await DisponibleAsync(cancellationToken))
            return null;

        var nombre = nombreUsuario.Trim();
        // Primero las filas con la cuenta activa; el rol es el mismo en todos los módulos.
        var codigos = await _dbContext.Database.SqlQuery<string>($"""
            SELECT TOP 1 RTRIM(R.codigo) AS Value
            FROM dbo.USUARIOS U
            JOIN dbo.ROLES R ON R.id_rol = U.id_rol
            WHERE U.nombre_usuario = {nombre}
            ORDER BY CASE WHEN ISNULL(U.status_cuenta, 0) = 0 THEN 0 ELSE 1 END, U.id_rol
            """).ToListAsync(cancellationToken);

        return codigos.FirstOrDefault();
    }

    public async Task AsignarRolAsync(string nombreUsuario, int? idRol, CancellationToken cancellationToken)
    {
        if (!await DisponibleAsync(cancellationToken))
            throw new DomainValidationException(
                "Estimado usuario, la tabla de roles todavía no existe en la base: hay que ejecutar deploy/sql/roles_usuarios.sql.");

        if (idRol is not null)
        {
            var existe = await _dbContext.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS Value FROM dbo.ROLES WHERE id_rol = {idRol}
                """).ToListAsync(cancellationToken);
            if (existe.FirstOrDefault() == 0)
                throw new DomainValidationException("Estimado usuario, el rol seleccionado no existe.");
        }

        var nombre = nombreUsuario.Trim();
        var filas = await _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.USUARIOS SET id_rol = {idRol} WHERE nombre_usuario = {nombre}", cancellationToken);

        if (filas == 0)
            throw new NotFoundDomainException($"Estimado usuario, el usuario {nombre} no existe.");
    }

    private async Task<bool> DisponibleAsync(CancellationToken cancellationToken)
    {
        if (_disponible)
            return true;

        var existe = await _dbContext.Database.SqlQuery<int>($"""
            SELECT CASE WHEN OBJECT_ID(N'dbo.ROLES', N'U') IS NOT NULL
                         AND COL_LENGTH(N'dbo.USUARIOS', N'id_rol') IS NOT NULL THEN 1 ELSE 0 END AS Value
            """).ToListAsync(cancellationToken);

        _disponible = existe.FirstOrDefault() == 1;
        return _disponible;
    }

    private sealed record RolDeUsuarioFila(string NombreUsuario, int IdRol);
}
