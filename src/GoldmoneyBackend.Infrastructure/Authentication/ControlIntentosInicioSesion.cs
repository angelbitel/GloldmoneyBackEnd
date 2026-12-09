using GoldmoneyBackend.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace GoldmoneyBackend.Infrastructure.Authentication;

/// <summary>
/// En memoria del proceso (Render corre una sola instancia): tras <see cref="MaxFallos"/> fallos
/// dentro de <see cref="Ventana"/> el usuario queda bloqueado hasta que la ventana vence.
/// Un inicio de sesión correcto reinicia la cuenta.
/// </summary>
public sealed class ControlIntentosInicioSesion : IControlIntentosInicioSesion
{
    public const int MaxFallos = 10;
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(15);

    private readonly IMemoryCache _cache;

    public ControlIntentosInicioSesion(IMemoryCache cache)
    {
        _cache = cache;
    }

    public bool EstaBloqueado(string usuario) =>
        _cache.TryGetValue(Clave(usuario), out Contador? contador) && contador!.Fallos >= MaxFallos;

    public void RegistrarFallo(string usuario)
    {
        // La ventana cuenta desde el primer fallo: no se alarga con cada intento.
        var contador = _cache.GetOrCreate(Clave(usuario), entrada =>
        {
            entrada.AbsoluteExpirationRelativeToNow = Ventana;
            return new Contador();
        })!;
        Interlocked.Increment(ref contador.Fallos);
    }

    public void Reiniciar(string usuario) => _cache.Remove(Clave(usuario));

    private static string Clave(string usuario) => "login-fallos:" + usuario.Trim().ToLowerInvariant();

    private sealed class Contador
    {
        public int Fallos;
    }
}
