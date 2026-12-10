namespace GoldmoneyBackend.Api.Contracts.Usuarios;

/// <param name="IdRol">Rol de la tabla ROLES; null lo deja automático (usuario_admin = 1 da Gerente).</param>
public sealed record AsignarRolUsuarioRequest(int? IdRol);
