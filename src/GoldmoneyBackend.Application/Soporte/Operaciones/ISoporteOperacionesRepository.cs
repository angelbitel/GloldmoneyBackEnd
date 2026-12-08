using GoldmoneyBackend.Application.Empenios.Transacciones;

namespace GoldmoneyBackend.Application.Soporte.Operaciones;

/// <summary>
/// Operaciones de soporte sobre contratos, pagos, retiros, copias, anulaciones y clientes
/// (Módulo de Control del VB6). Cada escritura se ejecuta en una transacción y deja su rastro
/// en BITACORA_CAMBIO / DETALLE_BITACORA_CAMBIO y, si mueve dinero, en AJUSTES.
/// </summary>
public interface ISoporteOperacionesRepository
{
    Task<ContratoSoporteDto?> GetContratoAsync(ContratoClave clave, CancellationToken cancellationToken);
    Task<RetiroSoporteDto?> GetRetiroAsync(ContratoClave clave, CancellationToken cancellationToken);
    Task<ContratoAnuladoSoporteDto?> GetAnuladoAsync(ContratoClave clave, CancellationToken cancellationToken);
    Task<ClienteResumenSoporteDto?> GetClienteAsync(string idCliente, CancellationToken cancellationToken);

    Task<ResultadoSoporteDto> EliminarContratoAsync(EliminarContratoDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> EliminarPagosAsync(EliminarPagosDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> EliminarRetiroAsync(EliminarRetiroDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> EliminarCopiasAsync(EliminarCopiasDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> RevertirAnulacionAsync(RevertirAnulacionDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ModificarContratoAsync(ModificarContratoDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ModificarPagoAsync(ModificarPagoDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ModificarRetiroAsync(ModificarRetiroDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> CambiarCedulaAsync(CambiarCedulaDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ConfiscarContratoAsync(ConfiscarContratoDatos datos, CancellationToken cancellationToken);
}

/// <summary>Operaciones de soporte sobre la caja: depósitos/retiros, sesiones, movimiento del día y reconstrucción.</summary>
public interface ISoporteCajaRepository
{
    Task<IReadOnlyList<MovimientoManualSoporteDto>> GetMovimientosManualesAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken);
    Task<IReadOnlyList<SesionCajaSoporteDto>> GetSesionesAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken);
    Task<SesionCajaSoporteDto?> GetUltimaSesionAsync(string codigoEmpresa, CancellationToken cancellationToken);
    Task<MovimientoTemporalResumenDto> GetMovimientoTemporalAsync(string codigoEmpresa, CancellationToken cancellationToken);
    Task<ReconstruccionCajaDto> PrevisualizarReconstruccionAsync(string codigoEmpresa, DateTime desde, CancellationToken cancellationToken);
    Task<IReadOnlyList<BitacoraResumenDto>> GetBitacoraAsync(FiltroBitacora filtro, CancellationToken cancellationToken);
    Task<BitacoraDetalleDto?> GetBitacoraDetalleAsync(string codigoEmpresa, string status, int secuencia, CancellationToken cancellationToken);
    Task<IReadOnlyList<AjusteSoporteDto>> GetAjustesAsync(DateTime desde, DateTime hasta, string? codigoEmpresa, CancellationToken cancellationToken);

    Task<ResultadoSoporteDto> EliminarMovimientosManualesAsync(EliminarMovimientosManualesDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> EliminarSesionAsync(EliminarSesionDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ModificarSesionesAsync(ModificarSesionesDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ModificarMovimientoManualAsync(ModificarMovimientoManualDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ActualizarMovimientoTemporalAsync(ActualizarMovimientoTemporalDatos datos, CancellationToken cancellationToken);
    Task<ResultadoSoporteDto> ReconstruirCajaAsync(ReconstruirCajaDatos datos, CancellationToken cancellationToken);
}
