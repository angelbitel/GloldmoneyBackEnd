using GoldmoneyBackend.Application.Consultas;

namespace GoldmoneyBackend.Application.Common.Interfaces;

public interface IConsultasReadService
{
    /// <summary>Transacciones de un tipo efectuadas en una empresa y fecha.</summary>
    Task<ConsultaDiariaDto> GetConsultaDiariaAsync(
        TipoConsultaDiaria tipo, string codigoEmpresa, DateTime fecha, CancellationToken cancellationToken);

    /// <summary>Resumen de caja de una empresa y fecha; con usuario, solo sus movimientos.</summary>
    Task<ControlCajaDto> GetControlCajaAsync(
        string codigoEmpresa, DateTime fecha, string? usuario, CancellationToken cancellationToken);
}
