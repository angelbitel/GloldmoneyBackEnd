using GoldmoneyBackend.Api.Authorization;
using GoldmoneyBackend.Api.Contracts.Usuarios;
using GoldmoneyBackend.Application.Auth.Commands.ActualizarCorreoUsuario;
using GoldmoneyBackend.Application.Auth.Commands.AsignarPinUsuario;
using GoldmoneyBackend.Application.Auth.Commands.CambiarContrasenaUsuario;
using GoldmoneyBackend.Application.Common.Interfaces;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GoldmoneyBackend.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = AuthorizationPolicies.AdminOnly)]
public sealed class UsuariosController : ControllerBase
{
    private readonly IUsuariosRepository _usuariosRepository;
    private readonly ICuentasUsuarioService _cuentasUsuarioService;
    private readonly IMediator _mediator;
    private readonly IRolesUsuarioRepository _rolesUsuario;

    public UsuariosController(
        IUsuariosRepository usuariosRepository,
        ICuentasUsuarioService cuentasUsuarioService,
        IMediator mediator,
        IRolesUsuarioRepository rolesUsuario)
    {
        _usuariosRepository = usuariosRepository;
        _cuentasUsuarioService = cuentasUsuarioService;
        _mediator = mediator;
        _rolesUsuario = rolesUsuario;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<UsuarioDbDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var usuarios = await _usuariosRepository.GetAllAsync(cancellationToken);
        var correos = await _cuentasUsuarioService.GetCorreosAsync(cancellationToken);
        var conPin = await _cuentasUsuarioService.GetUsuariosConPinAsync(cancellationToken);
        var roles = await _rolesUsuario.GetRolPorUsuarioAsync(cancellationToken);

        return Ok(usuarios.Select(u => u with
        {
            Correo = correos.GetValueOrDefault(u.NombreUsuario.Trim()),
            TienePin = conPin.Contains(u.NombreUsuario.Trim()),
            IdRol = roles.TryGetValue(u.NombreUsuario.Trim(), out var idRol) ? idRol : null
        }));
    }

    /// <summary>
    /// Catálogo de roles (tabla ROLES). Disponible = false mientras no se aplique
    /// deploy/sql/roles_usuarios.sql en la base.
    /// </summary>
    [HttpGet("roles")]
    [ProducesResponseType(typeof(RolesUsuarioDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken) =>
        Ok(await _rolesUsuario.GetRolesAsync(cancellationToken));

    /// <summary>
    /// Asigna el rol del usuario en todos sus módulos (null = automático). Aplica desde su
    /// próximo inicio de sesión. Nadie puede cambiar su propio rol.
    /// </summary>
    [HttpPut("{nombreUsuario}/rol")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AsignarRol(string nombreUsuario, [FromBody] AsignarRolUsuarioRequest request, CancellationToken cancellationToken)
    {
        if (string.Equals(User.UsuarioResponsable()?.Trim(), nombreUsuario.Trim(), StringComparison.OrdinalIgnoreCase))
            return Problem(detail: "Estimado usuario, no puede cambiar su propio rol.", statusCode: StatusCodes.Status400BadRequest);

        await _rolesUsuario.AsignarRolAsync(nombreUsuario, request.IdRol, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Registra o cambia el correo del usuario (en todos sus módulos), usado para restablecer
    /// la contraseña. Un correo vacío lo elimina.
    /// </summary>
    [HttpPut("{nombreUsuario}/correo")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ActualizarCorreo(string nombreUsuario, [FromBody] ActualizarCorreoUsuarioRequest request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new ActualizarCorreoUsuarioCommand(nombreUsuario, request.Correo), cancellationToken);
        return NoContent();
    }

    /// <summary>Asigna la contraseña del sistema nuevo al usuario; la del VB6 no cambia.</summary>
    [HttpPut("{nombreUsuario}/contrasena")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CambiarContrasena(string nombreUsuario, [FromBody] CambiarContrasenaUsuarioRequest request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new CambiarContrasenaUsuarioCommand(nombreUsuario, request.NuevaContrasena), cancellationToken);
        return NoContent();
    }

    /// <summary>Asigna el PIN del usuario (para abrir caja), por ejemplo si lo olvidó.</summary>
    [HttpPut("{nombreUsuario}/pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AsignarPin(string nombreUsuario, [FromBody] AsignarPinUsuarioRequest request, CancellationToken cancellationToken)
    {
        await _mediator.Send(new AsignarPinUsuarioCommand(nombreUsuario, request.Pin), cancellationToken);
        return NoContent();
    }

    [HttpGet("{modulo}/{nombreUsuario}")]
    [ProducesResponseType(typeof(UsuarioDbDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByKey(string modulo, string nombreUsuario, CancellationToken cancellationToken)
    {
        var usuario = await _usuariosRepository.GetByKeyAsync(modulo, nombreUsuario, cancellationToken);
        if (usuario is null)
        {
            return NotFound();
        }

        return Ok(usuario);
    }

    [HttpPost]
    [ProducesResponseType(typeof(UsuarioDbDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateUsuarioRequest request, CancellationToken cancellationToken)
    {
        var dto = new UsuarioDbUpsertDto(
            request.Modulo,
            request.NombreUsuario,
            request.NombreCompleto,
            request.Contrasena,
            request.StatusCuenta,
            request.IniciarDia,
            request.AplicarDescuento,
            request.UsuarioAdmin,
            request.DatosRetroactivos,
            request.EfectuarAnulacion,
            request.AccesoCashDrawer,
            request.UsuarioSoporte);

        await _usuariosRepository.CreateAsync(dto, cancellationToken);
        var created = await _usuariosRepository.GetByKeyAsync(request.Modulo, request.NombreUsuario, cancellationToken);
        return CreatedAtAction(nameof(GetByKey), new { modulo = request.Modulo, nombreUsuario = request.NombreUsuario }, created);
    }

    [HttpPut("{modulo}/{nombreUsuario}")]
    [ProducesResponseType(typeof(UsuarioDbDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(string modulo, string nombreUsuario, [FromBody] UpdateUsuarioRequest request, CancellationToken cancellationToken)
    {
        var dto = new UsuarioDbUpsertDto(
            request.Modulo,
            request.NombreUsuario,
            request.NombreCompleto,
            request.Contrasena,
            request.StatusCuenta,
            request.IniciarDia,
            request.AplicarDescuento,
            request.UsuarioAdmin,
            request.DatosRetroactivos,
            request.EfectuarAnulacion,
            request.AccesoCashDrawer,
            request.UsuarioSoporte);

        await _usuariosRepository.UpdateAsync(modulo, nombreUsuario, dto, cancellationToken);
        var updated = await _usuariosRepository.GetByKeyAsync(request.Modulo, request.NombreUsuario, cancellationToken);
        return Ok(updated);
    }

    /// <summary>
    /// Seguridad del Sistema: cambia solo los permisos del usuario (no exige ni modifica la contraseña).
    /// Un administrador no puede quitarse a sí mismo el permiso de administrador ni bloquear su cuenta.
    /// </summary>
    [HttpPut("{modulo}/{nombreUsuario}/permisos")]
    [ProducesResponseType(typeof(UsuarioDbDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> ActualizarPermisos(
        string modulo, string nombreUsuario, [FromBody] ActualizarPermisosUsuarioRequest request, CancellationToken cancellationToken)
    {
        var permisos = new UsuarioPermisosDto(
            request.CuentaBloqueada ? 1m : 0m,
            request.IniciarDia ? 1 : 0,
            request.AplicarDescuento ? 1 : 0,
            request.UsuarioAdmin ? 1 : 0,
            request.DatosRetroactivos ? 1 : 0,
            request.EfectuarAnulacion ? 1 : 0,
            request.AccesoCashDrawer ? 1 : 0,
            request.UsuarioSoporte ? 1 : 0);

        var actual = await _usuariosRepository.GetByKeyAsync(modulo, nombreUsuario, cancellationToken);
        if (actual is null)
            return Problem(detail: $"Estimado usuario, el usuario {nombreUsuario.Trim()} no existe en el módulo {modulo.Trim()}.", statusCode: StatusCodes.Status404NotFound);

        var esUnoMismo = string.Equals(User.UsuarioResponsable()?.Trim(), nombreUsuario.Trim(), StringComparison.OrdinalIgnoreCase);
        if (esUnoMismo && (request.CuentaBloqueada || (actual.UsuarioAdmin == 1 && !request.UsuarioAdmin)))
            return Problem(detail: "Estimado usuario, no puede quitarse el permiso de administrador ni bloquear su propia cuenta.", statusCode: StatusCodes.Status400BadRequest);

        await _usuariosRepository.ActualizarPermisosAsync(modulo, nombreUsuario, permisos, cancellationToken);
        return Ok(await _usuariosRepository.GetByKeyAsync(modulo, nombreUsuario, cancellationToken));
    }

    [HttpDelete("{modulo}/{nombreUsuario}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(string modulo, string nombreUsuario, CancellationToken cancellationToken)
    {
        await _usuariosRepository.DeleteAsync(modulo, nombreUsuario, cancellationToken);
        return NoContent();
    }
}
