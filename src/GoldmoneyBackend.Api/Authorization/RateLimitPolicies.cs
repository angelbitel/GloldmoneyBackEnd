namespace GoldmoneyBackend.Api.Authorization;

public static class RateLimitPolicies
{
    /// <summary>Endpoints públicos de recuperación de contraseña: límite por IP.</summary>
    public const string RecuperacionContrasena = "RecuperacionContrasena";

    /// <summary>Inicio de sesión: límite por IP (el bloqueo por usuario lo hace el handler).</summary>
    public const string InicioSesion = "InicioSesion";

    /// <summary>Endpoints que comprueban el PIN o la contraseña del usuario conectado: límite por usuario.</summary>
    public const string VerificacionPin = "VerificacionPin";

    /// <summary>
    /// Endpoints que comprueban una contraseña (la del usuario conectado, la de un administrador,
    /// un supervisor o un usuario de soporte): límite por usuario conectado para que no sirvan
    /// para adivinar claves probando.
    /// </summary>
    public const string VerificacionClave = "VerificacionClave";
}
