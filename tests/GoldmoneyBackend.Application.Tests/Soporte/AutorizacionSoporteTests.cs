using FluentAssertions;
using GoldmoneyBackend.Application.Auth.DTOs;
using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Application.Empenios.Transacciones;
using GoldmoneyBackend.Application.Soporte;
using GoldmoneyBackend.Application.Soporte.Operaciones;
using GoldmoneyBackend.Domain.Common;

namespace GoldmoneyBackend.Application.Tests.Soporte;

public sealed class AutorizacionSoporteTests
{
    [Fact]
    public async Task SinClave_EsErrorDeValidacionY_NoConsultaElLogin()
    {
        var auth = new AuthFalso(null);
        var sut = new AutorizacionSoporte(auth, new SoporteFalso(true));

        var act = () => sut.AutorizarAsync("ber", "soporte", "", CancellationToken.None);

        await act.Should().ThrowAsync<DomainValidationException>();
        auth.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task ClaveIncorrecta_EsErrorDeValidacion_Nunca401()
    {
        var sut = new AutorizacionSoporte(new AuthFalso(null), new SoporteFalso(true));

        var act = () => sut.AutorizarAsync("ber", "soporte", "mala", CancellationToken.None);

        await act.Should().ThrowAsync<DomainValidationException>().WithMessage("*incorrectos*");
    }

    [Fact]
    public async Task UsuarioQueNoEsDeSoporte_NoAutoriza()
    {
        var sut = new AutorizacionSoporte(new AuthFalso(Token("mary")), new SoporteFalso(false));

        var act = () => sut.AutorizarAsync("mary", "mary", "clave", CancellationToken.None);

        await act.Should().ThrowAsync<DomainValidationException>().WithMessage("*no está autorizado*");
    }

    [Fact]
    public async Task UsuarioDeSoporte_DevuelveElContextoConLosNombresRecortados()
    {
        var soporte = new SoporteFalso(true);
        var sut = new AutorizacionSoporte(new AuthFalso(Token("soporte", "Admin")), soporte);

        var ctx = await sut.AutorizarAsync("usuario-con-nombre-largo", " soporte ", "clave", CancellationToken.None);

        ctx.UsuarioConectado.Should().Be("usuario-con-no");
        ctx.UsuarioAutoriza.Should().Be("soporte");
        soporte.Consultado.Should().Be(new UsuarioSoporte("soporte", true));
    }

    // ---------------- Validaciones de entrada (422) ----------------

    private static readonly ContratoClave Clave = new("1", 1, "110000000001");

    [Fact]
    public void CambiarCedula_LaNuevaDebeSerDistinta()
    {
        var validador = new CambiarCedulaSoporteValidator();

        validador.Validate(new CambiarCedulaSoporteCommand("1", "8-123-456", " 8-123-456 ", "ber", "s", "c")).IsValid.Should().BeFalse();
        validador.Validate(new CambiarCedulaSoporteCommand("1", "8-123-456", "8-123-457", "ber", "s", "c")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ModificarPago_RechazaMontosNegativos()
    {
        var validador = new ModificarPagoSoporteValidator();
        var comando = new ModificarPagoSoporteCommand(Clave, 10, new DateTime(2026, 11, 18), 1m, 5m, -1m, new DateTime(2026, 12, 18), false, "ber", "s", "c");

        validador.Validate(comando).IsValid.Should().BeFalse();
        validador.Validate(comando with { PagoCapital = 0m }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void EliminarPagos_ExigeAlMenosUnPago()
    {
        var validador = new EliminarPagosSoporteValidator();

        validador.Validate(new EliminarPagosSoporteCommand(Clave, [], true, false, "ber", "s", "c")).IsValid.Should().BeFalse();
        validador.Validate(new EliminarPagosSoporteCommand(Clave with { CodigoGrupo = 0 }, [1], true, false, "ber", "s", "c")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void EliminarMovimientosManuales_SoloDepositosYRetiros()
    {
        var validador = new EliminarMovimientosManualesSoporteValidator();

        validador.Validate(new EliminarMovimientosManualesSoporteCommand("1", [new MovimientoManualClave(5, "AI")], false, "ber", "s", "c"))
            .IsValid.Should().BeFalse();
        validador.Validate(new EliminarMovimientosManualesSoporteCommand("1", [new MovimientoManualClave(5, "dd")], false, "ber", "s", "c"))
            .IsValid.Should().BeTrue();
    }

    // ---------------- Dobles ----------------

    private static AuthTokenDto Token(string usuario, params string[] roles) => new("token", DateTime.UtcNow.AddHours(1), usuario, roles);

    private sealed class AuthFalso(AuthTokenDto? token) : IAuthService
    {
        public int Llamadas { get; private set; }

        public Task<AuthTokenDto?> LoginAsync(string userName, string password, CancellationToken cancellationToken)
        {
            Llamadas++;
            return Task.FromResult(token);
        }

        public Task<IReadOnlyList<UsuarioDto>> GetUsuariosAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SoporteFalso(bool esSoporte) : ISoporteService
    {
        public UsuarioSoporte? Consultado { get; private set; }

        public Task<bool> EsSoporteAsync(UsuarioSoporte usuario, CancellationToken cancellationToken)
        {
            Consultado = usuario;
            return Task.FromResult(esSoporte);
        }

        public Task<TicketsPaginaDto> GetTicketsAsync(UsuarioSoporte usuario, FiltroTickets filtro, bool bandeja, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> GetTicketAsync(UsuarioSoporte usuario, int idTicket, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> CrearAsync(UsuarioSoporte usuario, CrearTicketDto dto, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> ResponderAsync(UsuarioSoporte usuario, int idTicket, ResponderTicketDto dto, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> CerrarAsync(UsuarioSoporte usuario, int idTicket, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> ActualizarAsync(UsuarioSoporte usuario, int idTicket, ActualizarTicketDto dto, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<AgenteSoporteDto>> GetAgentesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<TicketDetalleDto> SubirAdjuntosAsync(UsuarioSoporte usuario, int idTicket, int idMensaje, IReadOnlyList<AdjuntoEntrante> archivos, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AdjuntoArchivoDto> GetAdjuntoAsync(UsuarioSoporte usuario, int idTicket, int idAdjunto, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
