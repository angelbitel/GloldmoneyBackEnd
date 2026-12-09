using GoldmoneyBackend.Api.Authorization;
using GoldmoneyBackend.Application.Gerencia;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GoldmoneyBackend.Api.Controllers;

/// <summary>Cuadro de mando de gerencia.</summary>
[ApiController]
[Route("api/gerencia")]
[Authorize(Policy = AuthorizationPolicies.Backoffice)]
public sealed class GerenciaController(IMediator mediator) : ControllerBase
{
    /// <summary>
    /// Cartera, mora por antigüedad, oro en garantía, actividad del día y del mes, tendencia de
    /// 12 meses y mayores vencidos, a la fecha del sistema de la empresa.
    /// </summary>
    [HttpGet("tablero/{codigoEmpresa}")]
    [ProducesResponseType(typeof(TableroGerenciaDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTablero(string codigoEmpresa, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetTableroGerenciaQuery(codigoEmpresa), cancellationToken));
}
