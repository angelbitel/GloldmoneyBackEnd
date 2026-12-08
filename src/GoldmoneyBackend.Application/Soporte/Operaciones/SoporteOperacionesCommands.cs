using FluentValidation;
using GoldmoneyBackend.Application.Common.Behaviors;
using GoldmoneyBackend.Application.Empenios.Transacciones;
using MediatR;

namespace GoldmoneyBackend.Application.Soporte.Operaciones;

/// <summary>Datos comunes de toda operación de soporte: quién está conectado y quién la autoriza.</summary>
public interface IComandoSoporte : IRequest<ResultadoSoporteDto>, IRequestConDatosSensibles
{
    string UsuarioConectado { get; }
    string? Usuario { get; }
    string? Clave { get; }
}

// ---------------- Eliminación ----------------

public sealed record EliminarContratoSoporteCommand(
    ContratoClave Contrato, bool ConfirmarConPagos, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record EliminarPagosSoporteCommand(
    ContratoClave Contrato, IReadOnlyList<int> NumerosPago, bool RevertirSaldos, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record EliminarRetiroSoporteCommand(
    ContratoClave Contrato, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record EliminarCopiasSoporteCommand(
    ContratoClave Contrato, IReadOnlyList<int> NumerosCopia, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record EliminarMovimientosManualesSoporteCommand(
    string CodigoEmpresa, IReadOnlyList<MovimientoManualClave> Movimientos, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record RevertirAnulacionSoporteCommand(
    ContratoClave Contrato, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record EliminarSesionSoporteCommand(
    string CodigoEmpresa, DateTime FechaApertura,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

// ---------------- Modificación ----------------

public sealed record ModificarContratoSoporteCommand(
    ContratoClave Contrato,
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
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ModificarPagoSoporteCommand(
    ContratoClave Contrato,
    int NumeroPago,
    DateTime FechaPago,
    decimal CantidadPagos,
    decimal PagoInteres,
    decimal PagoCapital,
    DateTime PagadoHasta,
    bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ModificarRetiroSoporteCommand(
    ContratoClave Contrato, DateTime FechaPago, decimal PagoCapital, decimal PagoInteres, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ModificarSesionesSoporteCommand(
    string CodigoEmpresa, IReadOnlyList<SesionModificada> Sesiones,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ModificarMovimientoManualSoporteCommand(
    string CodigoEmpresa, int NumeroMovimiento, string Tipo, DateTime Fecha, decimal Monto, string Motivo, bool ReconstruirCaja,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record CambiarCedulaSoporteCommand(
    string CodigoEmpresa, string IdAnterior, string IdNuevo,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

// ---------------- Misceláneos ----------------

public sealed record ConfiscarContratoSoporteCommand(
    ContratoClave Contrato,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ActualizarMovimientoTemporalSoporteCommand(
    string CodigoEmpresa,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

public sealed record ReconstruirCajaSoporteCommand(
    string CodigoEmpresa, DateTime Desde,
    string UsuarioConectado, string? Usuario, string? Clave) : IComandoSoporte;

/// <summary>
/// Un solo handler para todas las operaciones: autoriza con la clave de soporte y delega en el
/// repositorio, que hace todo el trabajo en una transacción.
/// </summary>
public sealed class SoporteOperacionesHandler :
    IRequestHandler<EliminarContratoSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<EliminarPagosSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<EliminarRetiroSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<EliminarCopiasSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<EliminarMovimientosManualesSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<RevertirAnulacionSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<EliminarSesionSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ModificarContratoSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ModificarPagoSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ModificarRetiroSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ModificarSesionesSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ModificarMovimientoManualSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<CambiarCedulaSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ConfiscarContratoSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ActualizarMovimientoTemporalSoporteCommand, ResultadoSoporteDto>,
    IRequestHandler<ReconstruirCajaSoporteCommand, ResultadoSoporteDto>
{
    private readonly IAutorizacionSoporte _autorizacion;
    private readonly ISoporteOperacionesRepository _operaciones;
    private readonly ISoporteCajaRepository _caja;

    public SoporteOperacionesHandler(
        IAutorizacionSoporte autorizacion, ISoporteOperacionesRepository operaciones, ISoporteCajaRepository caja)
    {
        _autorizacion = autorizacion;
        _operaciones = operaciones;
        _caja = caja;
    }

    private Task<ContextoSoporte> AutorizarAsync(IComandoSoporte c, CancellationToken ct) =>
        _autorizacion.AutorizarAsync(c.UsuarioConectado, c.Usuario, c.Clave, ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarContratoSoporteCommand r, CancellationToken ct) =>
        await _operaciones.EliminarContratoAsync(
            new EliminarContratoDatos(r.Contrato.Normalizada(), r.ConfirmarConPagos, r.ReconstruirCaja, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarPagosSoporteCommand r, CancellationToken ct) =>
        await _operaciones.EliminarPagosAsync(
            new EliminarPagosDatos(r.Contrato.Normalizada(), r.NumerosPago.Distinct().ToList(), r.RevertirSaldos, r.ReconstruirCaja,
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarRetiroSoporteCommand r, CancellationToken ct) =>
        await _operaciones.EliminarRetiroAsync(
            new EliminarRetiroDatos(r.Contrato.Normalizada(), r.ReconstruirCaja, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarCopiasSoporteCommand r, CancellationToken ct) =>
        await _operaciones.EliminarCopiasAsync(
            new EliminarCopiasDatos(r.Contrato.Normalizada(), r.NumerosCopia.Distinct().ToList(), r.ReconstruirCaja,
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarMovimientosManualesSoporteCommand r, CancellationToken ct) =>
        await _caja.EliminarMovimientosManualesAsync(
            new EliminarMovimientosManualesDatos(
                r.CodigoEmpresa.Trim(),
                r.Movimientos.Select(m => new MovimientoManualClave(m.NumeroMovimiento, m.Tipo.Trim().ToUpperInvariant())).Distinct().ToList(),
                r.ReconstruirCaja,
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(RevertirAnulacionSoporteCommand r, CancellationToken ct) =>
        await _operaciones.RevertirAnulacionAsync(
            new RevertirAnulacionDatos(r.Contrato.Normalizada(), r.ReconstruirCaja, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(EliminarSesionSoporteCommand r, CancellationToken ct) =>
        await _caja.EliminarSesionAsync(
            new EliminarSesionDatos(r.CodigoEmpresa.Trim(), r.FechaApertura.Date, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ModificarContratoSoporteCommand r, CancellationToken ct) =>
        await _operaciones.ModificarContratoAsync(
            new ModificarContratoDatos(
                r.Contrato.Normalizada(),
                ReglasSoporte.NormalizarCedula(r.IdCliente),
                r.FechaCreacion.Date,
                r.CapitalPrestado,
                r.Interes,
                r.PlazoPago,
                r.SaldoCapital,
                r.MontoMaximo,
                r.UltimaFechaPago.Date,
                r.Prendas
                    .Where(p => !string.IsNullOrWhiteSpace(p.Descripcion) || p.Kilates.HasValue || p.Peso.HasValue || p.CodigoReloj.HasValue)
                    .Select(p => p with { Descripcion = p.Descripcion?.Trim() ?? string.Empty })
                    .ToList(),
                r.ReconstruirCaja,
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ModificarPagoSoporteCommand r, CancellationToken ct) =>
        await _operaciones.ModificarPagoAsync(
            new ModificarPagoDatos(
                r.Contrato.Normalizada(), r.NumeroPago, r.FechaPago.Date, r.CantidadPagos, r.PagoInteres, r.PagoCapital,
                r.PagadoHasta.Date, r.ReconstruirCaja, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ModificarRetiroSoporteCommand r, CancellationToken ct) =>
        await _operaciones.ModificarRetiroAsync(
            new ModificarRetiroDatos(
                r.Contrato.Normalizada(), r.FechaPago.Date, r.PagoCapital, r.PagoInteres, r.ReconstruirCaja,
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ModificarSesionesSoporteCommand r, CancellationToken ct) =>
        await _caja.ModificarSesionesAsync(
            new ModificarSesionesDatos(
                r.CodigoEmpresa.Trim(),
                r.Sesiones.Select(s => s with { FechaApertura = s.FechaApertura.Date }).ToList(),
                await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ModificarMovimientoManualSoporteCommand r, CancellationToken ct) =>
        await _caja.ModificarMovimientoManualAsync(
            new ModificarMovimientoManualDatos(
                r.CodigoEmpresa.Trim(), r.NumeroMovimiento, r.Tipo.Trim().ToUpperInvariant(), r.Fecha.Date, r.Monto,
                r.Motivo.Trim(), r.ReconstruirCaja, await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(CambiarCedulaSoporteCommand r, CancellationToken ct) =>
        await _operaciones.CambiarCedulaAsync(
            new CambiarCedulaDatos(
                r.CodigoEmpresa.Trim(), ReglasSoporte.NormalizarCedula(r.IdAnterior), ReglasSoporte.NormalizarCedula(r.IdNuevo), await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ConfiscarContratoSoporteCommand r, CancellationToken ct) =>
        await _operaciones.ConfiscarContratoAsync(
            new ConfiscarContratoDatos(r.Contrato.Normalizada(), await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ActualizarMovimientoTemporalSoporteCommand r, CancellationToken ct) =>
        await _caja.ActualizarMovimientoTemporalAsync(
            new ActualizarMovimientoTemporalDatos(r.CodigoEmpresa.Trim(), await AutorizarAsync(r, ct)), ct);

    public async Task<ResultadoSoporteDto> Handle(ReconstruirCajaSoporteCommand r, CancellationToken ct) =>
        await _caja.ReconstruirCajaAsync(
            new ReconstruirCajaDatos(r.CodigoEmpresa.Trim(), r.Desde.Date, await AutorizarAsync(r, ct)), ct);
}

// ---------------- Validaciones de entrada (422) ----------------

internal static class ReglasEntrada
{
    public static readonly DateTime FechaMinima = new(1990, 1, 1);
    public static readonly DateTime FechaMaxima = new(2100, 1, 1);

    public static IRuleBuilderOptions<T, ContratoClave> ContratoValido<T>(this IRuleBuilder<T, ContratoClave> regla) =>
        regla.NotNull()
            .Must(c => c is not null && !string.IsNullOrWhiteSpace(c.CodigoEmpresa) && !string.IsNullOrWhiteSpace(c.NumeroContrato) && c.CodigoGrupo > 0)
            .WithMessage("Indique la empresa, el grupo y el número de contrato.");

    public static IRuleBuilderOptions<T, DateTime> FechaValida<T>(this IRuleBuilder<T, DateTime> regla, string nombre) =>
        regla.InclusiveBetween(FechaMinima, FechaMaxima).WithMessage($"La {nombre} no es válida.");

    public static IRuleBuilderOptions<T, decimal> MontoValido<T>(this IRuleBuilder<T, decimal> regla, string nombre) =>
        regla.InclusiveBetween(0m, 99_999_999m).WithMessage($"El {nombre} debe ser un valor entre 0 y 99,999,999.");
}

public sealed class EliminarContratoSoporteValidator : AbstractValidator<EliminarContratoSoporteCommand>
{
    public EliminarContratoSoporteValidator() => RuleFor(x => x.Contrato).ContratoValido();
}

public sealed class EliminarPagosSoporteValidator : AbstractValidator<EliminarPagosSoporteCommand>
{
    public EliminarPagosSoporteValidator()
    {
        RuleFor(x => x.Contrato).ContratoValido();
        RuleFor(x => x.NumerosPago).NotEmpty().WithMessage("Seleccione al menos un pago.");
    }
}

public sealed class EliminarRetiroSoporteValidator : AbstractValidator<EliminarRetiroSoporteCommand>
{
    public EliminarRetiroSoporteValidator() => RuleFor(x => x.Contrato).ContratoValido();
}

public sealed class EliminarCopiasSoporteValidator : AbstractValidator<EliminarCopiasSoporteCommand>
{
    public EliminarCopiasSoporteValidator()
    {
        RuleFor(x => x.Contrato).ContratoValido();
        RuleFor(x => x.NumerosCopia).NotEmpty().WithMessage("Seleccione al menos una copia.");
    }
}

public sealed class EliminarMovimientosManualesSoporteValidator : AbstractValidator<EliminarMovimientosManualesSoporteCommand>
{
    public EliminarMovimientosManualesSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty();
        RuleFor(x => x.Movimientos).NotEmpty().WithMessage("Seleccione al menos un movimiento.");
        RuleForEach(x => x.Movimientos)
            .Must(m => m.Tipo?.Trim().ToUpperInvariant() is "DD" or "RD")
            .WithMessage("Solo se pueden eliminar depósitos (DD) o retiros (RD) de dinero.");
    }
}

public sealed class RevertirAnulacionSoporteValidator : AbstractValidator<RevertirAnulacionSoporteCommand>
{
    public RevertirAnulacionSoporteValidator() => RuleFor(x => x.Contrato).ContratoValido();
}

public sealed class EliminarSesionSoporteValidator : AbstractValidator<EliminarSesionSoporteCommand>
{
    public EliminarSesionSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty();
        RuleFor(x => x.FechaApertura).FechaValida("fecha de apertura");
    }
}

public sealed class ModificarContratoSoporteValidator : AbstractValidator<ModificarContratoSoporteCommand>
{
    public ModificarContratoSoporteValidator()
    {
        RuleFor(x => x.Contrato).ContratoValido();
        RuleFor(x => x.IdCliente).NotEmpty().WithMessage("El ID del cliente no puede estar en blanco.").MaximumLength(14);
        RuleFor(x => x.FechaCreacion).FechaValida("fecha de creación");
        RuleFor(x => x.UltimaFechaPago).FechaValida("última fecha de pago");
        RuleFor(x => x.UltimaFechaPago).GreaterThanOrEqualTo(x => x.FechaCreacion)
            .WithMessage("La última fecha de pago no puede ser anterior a la fecha de creación.");
        RuleFor(x => x.CapitalPrestado).GreaterThan(0m).WithMessage("El préstamo debe ser mayor que cero.")
            .LessThanOrEqualTo(99_999_999m);
        RuleFor(x => x.Interes).InclusiveBetween(0m, 100m)
            .WithMessage("El interés está dado en porcentaje, por lo que no puede ser mayor al 100%.");
        RuleFor(x => x.PlazoPago).InclusiveBetween(1, 120).WithMessage("El plazo debe estar entre 1 y 120 meses.");
        RuleFor(x => x.SaldoCapital).MontoValido("saldo a capital");
        RuleFor(x => x.SaldoCapital).LessThanOrEqualTo(x => x.CapitalPrestado)
            .WithMessage("El saldo a capital no puede ser mayor que el préstamo.");
        RuleFor(x => x.MontoMaximo).InclusiveBetween(0m, 99_999_999m).When(x => x.MontoMaximo.HasValue);
        RuleFor(x => x.Prendas).NotEmpty().WithMessage("El contrato debe tener al menos una prenda.");
        RuleForEach(x => x.Prendas).ChildRules(p =>
        {
            p.RuleFor(x => x.Descripcion).MaximumLength(200);
            p.RuleFor(x => x.CantidadProducto).GreaterThanOrEqualTo(0).When(x => x.CantidadProducto.HasValue);
        });
    }
}

public sealed class ModificarPagoSoporteValidator : AbstractValidator<ModificarPagoSoporteCommand>
{
    public ModificarPagoSoporteValidator()
    {
        RuleFor(x => x.Contrato).ContratoValido();
        RuleFor(x => x.NumeroPago).GreaterThan(0);
        RuleFor(x => x.FechaPago).FechaValida("fecha de pago");
        RuleFor(x => x.PagadoHasta).FechaValida("fecha de pagado hasta");
        RuleFor(x => x.CantidadPagos).InclusiveBetween(0m, 120m).WithMessage("El número de pagos no es válido.");
        RuleFor(x => x.PagoInteres).MontoValido("pago a interés");
        RuleFor(x => x.PagoCapital).MontoValido("pago a capital");
        RuleFor(x => x).Must(x => x.PagoInteres + x.PagoCapital > 0)
            .WithMessage("El pago debe tener un monto a interés o a capital.");
    }
}

public sealed class ModificarRetiroSoporteValidator : AbstractValidator<ModificarRetiroSoporteCommand>
{
    public ModificarRetiroSoporteValidator()
    {
        RuleFor(x => x.Contrato).ContratoValido();
        RuleFor(x => x.FechaPago).FechaValida("fecha de pago");
        RuleFor(x => x.PagoCapital).MontoValido("pago a capital");
        RuleFor(x => x.PagoInteres).MontoValido("pago a interés");
    }
}

public sealed class ModificarSesionesSoporteValidator : AbstractValidator<ModificarSesionesSoporteCommand>
{
    public ModificarSesionesSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty();
        RuleFor(x => x.Sesiones).NotEmpty().WithMessage("Seleccione al menos una sesión.");
        RuleForEach(x => x.Sesiones).ChildRules(s =>
        {
            s.RuleFor(x => x.FechaApertura).FechaValida("fecha de apertura");
            s.RuleFor(x => x.ValorInicial).MontoValido("monto inicial");
            s.RuleFor(x => x.ValorFinal).InclusiveBetween(0m, 99_999_999m).When(x => x.ValorFinal.HasValue)
                .WithMessage("El monto final debe ser un valor entre 0 y 99,999,999.");
        });
    }
}

public sealed class ModificarMovimientoManualSoporteValidator : AbstractValidator<ModificarMovimientoManualSoporteCommand>
{
    public ModificarMovimientoManualSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty();
        RuleFor(x => x.NumeroMovimiento).GreaterThan(0);
        RuleFor(x => x.Tipo).Must(t => t?.Trim().ToUpperInvariant() is "DD" or "RD")
            .WithMessage("Solo se pueden modificar depósitos (DD) o retiros (RD) de dinero.");
        RuleFor(x => x.Fecha).FechaValida("fecha");
        RuleFor(x => x.Monto).GreaterThan(0m).WithMessage("El monto debe ser mayor que cero.").LessThanOrEqualTo(99_999_999m);
        RuleFor(x => x.Motivo).NotEmpty().WithMessage("Indique el motivo.").MaximumLength(60);
    }
}

public sealed class CambiarCedulaSoporteValidator : AbstractValidator<CambiarCedulaSoporteCommand>
{
    public CambiarCedulaSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty().MaximumLength(2);
        RuleFor(x => x.IdAnterior).NotEmpty().MaximumLength(14);
        RuleFor(x => x.IdNuevo).NotEmpty().WithMessage("Indique la nueva identificación.").MaximumLength(14);
        RuleFor(x => x).Must(x => ReglasSoporte.NormalizarCedula(x.IdAnterior ?? "") != ReglasSoporte.NormalizarCedula(x.IdNuevo ?? ""))
            .WithMessage("La nueva identificación debe ser distinta de la actual.");
    }
}

public sealed class ConfiscarContratoSoporteValidator : AbstractValidator<ConfiscarContratoSoporteCommand>
{
    public ConfiscarContratoSoporteValidator() => RuleFor(x => x.Contrato).ContratoValido();
}

public sealed class ActualizarMovimientoTemporalSoporteValidator : AbstractValidator<ActualizarMovimientoTemporalSoporteCommand>
{
    public ActualizarMovimientoTemporalSoporteValidator() => RuleFor(x => x.CodigoEmpresa).NotEmpty();
}

public sealed class ReconstruirCajaSoporteValidator : AbstractValidator<ReconstruirCajaSoporteCommand>
{
    public ReconstruirCajaSoporteValidator()
    {
        RuleFor(x => x.CodigoEmpresa).NotEmpty();
        RuleFor(x => x.Desde).FechaValida("fecha de inicio");
    }
}
