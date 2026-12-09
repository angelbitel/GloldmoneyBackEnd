using FluentAssertions;
using GoldmoneyBackend.Application.Auth.Commands.Login;
using GoldmoneyBackend.Application.Auth.DTOs;
using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Infrastructure.Authentication;
using Microsoft.Extensions.Caching.Memory;

namespace GoldmoneyBackend.Application.Tests.Auth;

public sealed class LoginBloqueoTests
{
    private const string Clave = "correcta";

    private readonly AuthFalso _auth = new();
    private readonly LoginCommandHandler _sut;

    public LoginBloqueoTests()
    {
        _sut = new LoginCommandHandler(_auth, new ControlIntentosInicioSesion(new MemoryCache(new MemoryCacheOptions())));
    }

    [Fact]
    public async Task Bloquea_al_usuario_tras_el_maximo_de_fallos_aunque_la_clave_sea_correcta()
    {
        await FallarAsync("ana", ControlIntentosInicioSesion.MaxFallos);

        var acto = () => _sut.Handle(new LoginCommand("ana", Clave), CancellationToken.None);

        await acto.Should().ThrowAsync<TooManyAttemptsDomainException>();
        _auth.Llamadas.Should().Be(ControlIntentosInicioSesion.MaxFallos, "bloqueado ya no se valida la clave");
    }

    [Fact]
    public async Task Un_acierto_antes_del_maximo_reinicia_la_cuenta()
    {
        await FallarAsync("ana", ControlIntentosInicioSesion.MaxFallos - 1);
        await _sut.Handle(new LoginCommand("ana", Clave), CancellationToken.None);
        await FallarAsync("ana", ControlIntentosInicioSesion.MaxFallos - 1);

        var token = await _sut.Handle(new LoginCommand("ana", Clave), CancellationToken.None);

        token.UserName.Should().Be("ana");
    }

    [Fact]
    public async Task El_bloqueo_es_por_usuario_y_no_distingue_mayusculas_ni_espacios()
    {
        await FallarAsync(" ANA ", ControlIntentosInicioSesion.MaxFallos);

        var otro = await _sut.Handle(new LoginCommand("luis", Clave), CancellationToken.None);
        var mismo = () => _sut.Handle(new LoginCommand("ana", Clave), CancellationToken.None);

        otro.UserName.Should().Be("luis");
        await mismo.Should().ThrowAsync<TooManyAttemptsDomainException>();
    }

    private async Task FallarAsync(string usuario, int veces)
    {
        for (var i = 0; i < veces; i++)
        {
            var acto = () => _sut.Handle(new LoginCommand(usuario, "mala"), CancellationToken.None);
            await acto.Should().ThrowAsync<UnauthorizedAccessException>();
        }
    }

    private sealed class AuthFalso : IAuthService
    {
        public int Llamadas { get; private set; }

        public Task<AuthTokenDto?> LoginAsync(string userName, string password, CancellationToken cancellationToken)
        {
            Llamadas++;
            return Task.FromResult(password == Clave
                ? new AuthTokenDto("token", DateTime.UtcNow.AddHours(1), userName, ["Analyst"])
                : null);
        }

        public Task<IReadOnlyList<UsuarioDto>> GetUsuariosAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
