using GoldmoneyBackend.Api.Authorization;
using GoldmoneyBackend.Application.Consultas;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GoldmoneyBackend.Api.Controllers;

/// <summary>
/// Consultas del SADE: Contratos, Abonos, Retiros, Copias y Anulaciones Diarias, y Control de Caja.
/// </summary>
[ApiController]
[Route("api/consultas")]
[Authorize(Policy = AuthorizationPolicies.Backoffice)]
public sealed class ConsultasController : ControllerBase
{
    private readonly IMediator _mediator;

    public ConsultasController(IMediator mediator)
    {
        _mediator = mediator;
    }

    /// <summary>Transacciones del día de una empresa. tipo: Contratos | Abonos | Retiros | Copias | Anulaciones.</summary>
    [HttpGet("diarias/{codigoEmpresa}")]
    [ProducesResponseType(typeof(ConsultaDiariaDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConsultaDiaria(
        string codigoEmpresa,
        [FromQuery] TipoConsultaDiaria tipo,
        [FromQuery] DateTime fecha,
        CancellationToken cancellationToken)
    {
        return Ok(await _mediator.Send(new GetConsultaDiariaQuery(tipo, codigoEmpresa, fecha), cancellationToken));
    }

    /// <summary>Control de Caja: caja inicial, transacciones por sección y caja final de la fecha.</summary>
    [HttpGet("control-caja/{codigoEmpresa}")]
    [ProducesResponseType(typeof(ControlCajaDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetControlCaja(
        string codigoEmpresa,
        [FromQuery] DateTime fecha,
        [FromQuery] string? usuario,
        CancellationToken cancellationToken)
    {
        return Ok(await _mediator.Send(new GetControlCajaQuery(codigoEmpresa, fecha, usuario), cancellationToken));
    }
}
