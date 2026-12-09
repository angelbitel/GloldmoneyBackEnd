using GoldmoneyBackend.Api.Authorization;
using GoldmoneyBackend.Application.Empenios.Transacciones;
using GoldmoneyBackend.Application.Soporte.Operaciones;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GoldmoneyBackend.Api.Controllers;

/// <summary>
/// Módulo de Soporte (Módulo de Control del VB6): consultas y operaciones de corrección sobre
/// contratos, pagos, retiros, copias, anulaciones, clientes y caja. Solo para el equipo de soporte,
/// y cada escritura exige el usuario y la clave de un usuario de soporte (errores 400, nunca 401).
/// </summary>
[ApiController]
[Route("api/soporte/operaciones")]
[Authorize(Policy = AuthorizationPolicies.Soporte)]
public sealed class SoporteOperacionesController : ControllerBase
{
    private const string Contrato = "{codigoEmpresa}/{codigoGrupo:int}/{numeroContrato}";

    private readonly IMediator _mediator;
    private readonly ISoporteOperacionesRepository _operaciones;
    private readonly ISoporteCajaRepository _caja;

    public SoporteOperacionesController(IMediator mediator, ISoporteOperacionesRepository operaciones, ISoporteCajaRepository caja)
    {
        _mediator = mediator;
        _operaciones = operaciones;
        _caja = caja;
    }

    // ---------------- Contratos del request ----------------

    public sealed record AutorizacionRequest(string? Usuario, string? Clave);

    public sealed record EliminarContratoRequest(bool ConfirmarConPagos, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record EliminarNumerosRequest(IReadOnlyList<int> Numeros, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record EliminarPagosRequest(
        IReadOnlyList<int> Numeros, bool RevertirSaldos, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record ReconstruirRequest(bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record ModificarContratoRequest(
        string IdCliente,
        DateTime FechaCreacion,
        decimal CapitalPrestado,
        decimal Interes,
        int PlazoPago,
        decimal SaldoCapital,
        decimal? MontoMaximo,
        DateTime UltimaFechaPago,
        IReadOnlyList<PrendaModificada> Prendas,
        bool ReconstruirCaja,
        string? Usuario,
        string? Clave);

    public sealed record ModificarPagoRequest(
        DateTime FechaPago,
        decimal CantidadPagos,
        decimal PagoInteres,
        decimal PagoCapital,
        DateTime PagadoHasta,
        bool ReconstruirCaja,
        string? Usuario,
        string? Clave);

    public sealed record ModificarRetiroRequest(
        DateTime FechaPago, decimal PagoCapital, decimal PagoInteres, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record EliminarMovimientosManualesRequest(
        IReadOnlyList<MovimientoManualClave> Movimientos, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record ModificarMovimientoManualRequest(
        DateTime Fecha, decimal Monto, string Motivo, bool ReconstruirCaja, string? Usuario, string? Clave);

    public sealed record EliminarSesionRequest(DateTime FechaApertura, string? Usuario, string? Clave);

    public sealed record ModificarSesionesRequest(IReadOnlyList<SesionModificada> Sesiones, string? Usuario, string? Clave);

    public sealed record CambiarCedulaRequest(string CodigoEmpresa, string IdAnterior, string IdNuevo, string? Usuario, string? Clave);

    public sealed record ReconstruirCajaRequest(DateTime Desde, string? Usuario, string? Clave);

    // ---------------- Contratos en inventario ----------------

    [HttpGet("contratos/" + Contrato)]
    [ProducesResponseType(typeof(ContratoSoporteDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetContrato(string codigoEmpresa, int codigoGrupo, string numeroContrato, CancellationToken ct) =>
        await _operaciones.GetContratoAsync(Clave(codigoEmpresa, codigoGrupo, numeroContrato), ct) is { } contrato
            ? Ok(contrato)
            : Problem(detail: $"Estimado usuario, el contrato {numeroContrato.Trim()} no se encuentra en el inventario.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Op. 1 — eliminar el contrato del inventario.</summary>
    [HttpPost("contratos/" + Contrato + "/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarContrato(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] EliminarContratoRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarContratoSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.ConfirmarConPagos, r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 2 — eliminar pagos.</summary>
    [HttpPost("contratos/" + Contrato + "/pagos/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarPagos(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] EliminarPagosRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarPagosSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.Numeros ?? [], r.RevertirSaldos, r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 4 — eliminar copias de recibo.</summary>
    [HttpPost("contratos/" + Contrato + "/copias/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarCopias(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] EliminarNumerosRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarCopiasSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.Numeros ?? [], r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 8 — modificar las generales del contrato y sus prendas.</summary>
    [HttpPut("contratos/" + Contrato)]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ModificarContrato(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] ModificarContratoRequest r, CancellationToken ct) =>
        Enviar(u => new ModificarContratoSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.IdCliente ?? string.Empty, r.FechaCreacion, r.CapitalPrestado, r.Interes,
            r.PlazoPago, r.SaldoCapital, r.MontoMaximo, r.UltimaFechaPago, r.Prendas ?? [], r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 9 — modificar un pago.</summary>
    [HttpPut("contratos/" + Contrato + "/pagos/{numeroPago:int}")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ModificarPago(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, int numeroPago, [FromBody] ModificarPagoRequest r, CancellationToken ct) =>
        Enviar(u => new ModificarPagoSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), numeroPago, r.FechaPago, r.CantidadPagos, r.PagoInteres, r.PagoCapital,
            r.PagadoHasta, r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 14 — contrato confiscado por la policía.</summary>
    [HttpPost("contratos/" + Contrato + "/confiscar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> Confiscar(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] AutorizacionRequest r, CancellationToken ct) =>
        Enviar(u => new ConfiscarContratoSoporteCommand(Clave(codigoEmpresa, codigoGrupo, numeroContrato), u, r.Usuario, r.Clave), ct);

    // ---------------- Retiros ----------------

    [HttpGet("retiros/" + Contrato)]
    [ProducesResponseType(typeof(RetiroSoporteDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRetiro(string codigoEmpresa, int codigoGrupo, string numeroContrato, CancellationToken ct) =>
        await _operaciones.GetRetiroAsync(Clave(codigoEmpresa, codigoGrupo, numeroContrato), ct) is { } retiro
            ? Ok(retiro)
            : Problem(detail: $"Estimado usuario, el contrato {numeroContrato.Trim()} no tiene un retiro registrado.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Op. 3 — eliminar el retiro y devolver el contrato al inventario.</summary>
    [HttpPost("retiros/" + Contrato + "/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarRetiro(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] ReconstruirRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarRetiroSoporteCommand(Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 10 — modificar el retiro.</summary>
    [HttpPut("retiros/" + Contrato)]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ModificarRetiro(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] ModificarRetiroRequest r, CancellationToken ct) =>
        Enviar(u => new ModificarRetiroSoporteCommand(
            Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.FechaPago, r.PagoCapital, r.PagoInteres, r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    // ---------------- Anulados ----------------

    [HttpGet("anulados/" + Contrato)]
    [ProducesResponseType(typeof(ContratoAnuladoSoporteDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAnulado(string codigoEmpresa, int codigoGrupo, string numeroContrato, CancellationToken ct) =>
        await _operaciones.GetAnuladoAsync(Clave(codigoEmpresa, codigoGrupo, numeroContrato), ct) is { } anulado
            ? Ok(anulado)
            : Problem(detail: $"Estimado usuario, el contrato {numeroContrato.Trim()} no se encuentra entre los anulados.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Op. 6 — devolver al inventario un contrato anulado.</summary>
    [HttpPost("anulados/" + Contrato + "/revertir")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> RevertirAnulacion(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, [FromBody] ReconstruirRequest r, CancellationToken ct) =>
        Enviar(u => new RevertirAnulacionSoporteCommand(Clave(codigoEmpresa, codigoGrupo, numeroContrato), r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    // ---------------- Clientes ----------------

    [HttpGet("clientes/{idCliente}/resumen")]
    [ProducesResponseType(typeof(ClienteResumenSoporteDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCliente(string idCliente, CancellationToken ct) =>
        await _operaciones.GetClienteAsync(ReglasSoporte.NormalizarCedula(idCliente), ct) is { } cliente
            ? Ok(cliente)
            : Problem(detail: $"Estimado usuario, la identificación {idCliente.Trim()} no está registrada como cliente.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Op. 13 — cambiar la identificación del cliente.</summary>
    [HttpPost("clientes/cambiar-id")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> CambiarCedula([FromBody] CambiarCedulaRequest r, CancellationToken ct) =>
        Enviar(u => new CambiarCedulaSoporteCommand(
            r.CodigoEmpresa ?? string.Empty, r.IdAnterior ?? string.Empty, r.IdNuevo ?? string.Empty, u, r.Usuario, r.Clave), ct);

    // ---------------- Caja ----------------

    [HttpGet("caja/{codigoEmpresa}/movimientos-manuales")]
    [ProducesResponseType(typeof(IReadOnlyList<MovimientoManualSoporteDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMovimientosManuales(
        string codigoEmpresa, [FromQuery] DateTime desde, [FromQuery] DateTime hasta, CancellationToken ct) =>
        Rango(desde, hasta) ?? Ok(await _caja.GetMovimientosManualesAsync(codigoEmpresa.Trim(), desde, hasta, ct));

    /// <summary>Op. 5 — eliminar depósitos/retiros de dinero.</summary>
    [HttpPost("caja/{codigoEmpresa}/movimientos-manuales/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarMovimientosManuales(string codigoEmpresa, [FromBody] EliminarMovimientosManualesRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarMovimientosManualesSoporteCommand(codigoEmpresa, r.Movimientos ?? [], r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 12 — modificar un depósito/retiro de dinero.</summary>
    [HttpPut("caja/{codigoEmpresa}/movimientos-manuales/{numeroMovimiento:int}/{tipo}")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ModificarMovimientoManual(
        string codigoEmpresa, int numeroMovimiento, string tipo, [FromBody] ModificarMovimientoManualRequest r, CancellationToken ct) =>
        Enviar(u => new ModificarMovimientoManualSoporteCommand(
            codigoEmpresa, numeroMovimiento, tipo, r.Fecha, r.Monto, r.Motivo ?? string.Empty, r.ReconstruirCaja, u, r.Usuario, r.Clave), ct);

    [HttpGet("caja/{codigoEmpresa}/sesiones")]
    [ProducesResponseType(typeof(IReadOnlyList<SesionCajaSoporteDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSesiones(string codigoEmpresa, [FromQuery] DateTime desde, [FromQuery] DateTime hasta, CancellationToken ct) =>
        Rango(desde, hasta) ?? Ok(await _caja.GetSesionesAsync(codigoEmpresa.Trim(), desde, hasta, ct));

    [HttpGet("caja/{codigoEmpresa}/sesiones/ultima")]
    [ProducesResponseType(typeof(SesionCajaSoporteDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUltimaSesion(string codigoEmpresa, CancellationToken ct) =>
        await _caja.GetUltimaSesionAsync(codigoEmpresa.Trim(), ct) is { } sesion
            ? Ok(sesion)
            : Problem(detail: "Estimado usuario, la caja no tiene sesiones registradas.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>Op. 11 — modificar los montos de las sesiones.</summary>
    [HttpPut("caja/{codigoEmpresa}/sesiones")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ModificarSesiones(string codigoEmpresa, [FromBody] ModificarSesionesRequest r, CancellationToken ct) =>
        Enviar(u => new ModificarSesionesSoporteCommand(codigoEmpresa, r.Sesiones ?? [], u, r.Usuario, r.Clave), ct);

    /// <summary>Op. 7 — eliminar la última apertura de sesión.</summary>
    [HttpPost("caja/{codigoEmpresa}/sesiones/ultima/eliminar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> EliminarSesion(string codigoEmpresa, [FromBody] EliminarSesionRequest r, CancellationToken ct) =>
        Enviar(u => new EliminarSesionSoporteCommand(codigoEmpresa, r.FechaApertura, u, r.Usuario, r.Clave), ct);

    [HttpGet("caja/{codigoEmpresa}/movimiento-temporal")]
    [ProducesResponseType(typeof(MovimientoTemporalResumenDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMovimientoTemporal(string codigoEmpresa, CancellationToken ct) =>
        Ok(await _caja.GetMovimientoTemporalAsync(codigoEmpresa.Trim(), ct));

    /// <summary>Op. 15 — actualizar el movimiento del día.</summary>
    [HttpPost("caja/{codigoEmpresa}/movimiento-temporal/actualizar")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ActualizarMovimientoTemporal(string codigoEmpresa, [FromBody] AutorizacionRequest r, CancellationToken ct) =>
        Enviar(u => new ActualizarMovimientoTemporalSoporteCommand(codigoEmpresa, u, r.Usuario, r.Clave), ct);

    [HttpGet("caja/{codigoEmpresa}/reconstruccion")]
    [ProducesResponseType(typeof(ReconstruccionCajaDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> PrevisualizarReconstruccion(string codigoEmpresa, [FromQuery] DateTime desde, CancellationToken ct) =>
        Ok(await _caja.PrevisualizarReconstruccionAsync(codigoEmpresa.Trim(), desde.Date, ct));

    /// <summary>Reconstrucción de caja desde una fecha.</summary>
    [HttpPost("caja/{codigoEmpresa}/reconstruccion")]
    [EnableRateLimiting(RateLimitPolicies.VerificacionClave)]
    public Task<IActionResult> ReconstruirCaja(string codigoEmpresa, [FromBody] ReconstruirCajaRequest r, CancellationToken ct) =>
        Enviar(u => new ReconstruirCajaSoporteCommand(codigoEmpresa, r.Desde, u, r.Usuario, r.Clave), ct);

    // ---------------- Bitácora y ajustes ----------------

    [HttpGet("bitacora")]
    [ProducesResponseType(typeof(IReadOnlyList<BitacoraResumenDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBitacora(
        [FromQuery] DateTime? desde, [FromQuery] DateTime? hasta, [FromQuery] string? status, [FromQuery] string? contrato,
        [FromQuery] string? codigoEmpresa, CancellationToken ct) =>
        (desde is { } d && hasta is { } h ? Rango(d, h) : null)
        ?? Ok(await _caja.GetBitacoraAsync(new FiltroBitacora(desde, hasta, status, contrato, codigoEmpresa), ct));

    [HttpGet("bitacora/{codigoEmpresa}/{status}/{secuencia:int}")]
    [ProducesResponseType(typeof(BitacoraDetalleDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBitacoraDetalle(string codigoEmpresa, string status, int secuencia, CancellationToken ct) =>
        await _caja.GetBitacoraDetalleAsync(codigoEmpresa.Trim(), status.Trim().ToUpperInvariant(), secuencia, ct) is { } detalle
            ? Ok(detalle)
            : Problem(detail: "Estimado usuario, no se encontró el registro de la bitácora.", statusCode: StatusCodes.Status404NotFound);

    [HttpGet("ajustes")]
    [ProducesResponseType(typeof(IReadOnlyList<AjusteSoporteDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAjustes(
        [FromQuery] DateTime desde, [FromQuery] DateTime hasta, [FromQuery] string? codigoEmpresa, CancellationToken ct) =>
        Rango(desde, hasta) ?? Ok(await _caja.GetAjustesAsync(desde, hasta, codigoEmpresa, ct));

    // ---------------- Ayudantes ----------------

    private static ContratoClave Clave(string codigoEmpresa, int codigoGrupo, string numeroContrato) =>
        new ContratoClave(codigoEmpresa, codigoGrupo, numeroContrato).Normalizada();

    private IActionResult? Rango(DateTime desde, DateTime hasta) =>
        desde.Date > hasta.Date
            ? Problem(detail: "Estimado usuario, la fecha inicial no puede ser mayor que la final.", statusCode: StatusCodes.Status400BadRequest)
            : (hasta.Date - desde.Date).TotalDays > 3700
                ? Problem(detail: "Estimado usuario, el rango de fechas no puede superar los 10 años.", statusCode: StatusCodes.Status400BadRequest)
                : null;

    private async Task<IActionResult> Enviar(Func<string, IComandoSoporte> crear, CancellationToken ct)
    {
        if (User.UsuarioResponsable() is not { } usuario) return Unauthorized();
        return Ok(await _mediator.Send(crear(usuario), ct));
    }
}
