namespace GoldmoneyBackend.Api.Contracts.Usuarios;

/// <summary>Permisos de Seguridad del Sistema (frmSeguridadSistema del VB6).</summary>
public sealed record ActualizarPermisosUsuarioRequest(
    bool CuentaBloqueada,
    bool IniciarDia,
    bool AplicarDescuento,
    bool UsuarioAdmin,
    bool DatosRetroactivos,
    bool EfectuarAnulacion,
    bool AccesoCashDrawer,
    bool UsuarioSoporte);
