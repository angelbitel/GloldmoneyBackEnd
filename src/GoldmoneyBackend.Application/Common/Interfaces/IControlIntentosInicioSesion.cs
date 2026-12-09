namespace GoldmoneyBackend.Application.Common.Interfaces;

/// <summary>
/// Cuenta los inicios de sesión fallidos por usuario y lo bloquea un tiempo al pasar del máximo,
/// para que no se pueda adivinar una contraseña probando (aunque los intentos lleguen de varias IP).
/// </summary>
public interface IControlIntentosInicioSesion
{
    bool EstaBloqueado(string usuario);

    void RegistrarFallo(string usuario);

    void Reiniciar(string usuario);
}
