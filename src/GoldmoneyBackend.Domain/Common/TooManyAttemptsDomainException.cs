namespace GoldmoneyBackend.Domain.Common;

/// <summary>Demasiados intentos seguidos de una operación protegida (por ejemplo, el inicio de sesión): 429.</summary>
public sealed class TooManyAttemptsDomainException : DomainException
{
    public TooManyAttemptsDomainException(string message)
        : base(message)
    {
    }
}
