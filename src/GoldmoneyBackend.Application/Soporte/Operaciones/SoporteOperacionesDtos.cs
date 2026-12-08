using GoldmoneyBackend.Application.Empenios.Transacciones;

namespace GoldmoneyBackend.Application.Soporte.Operaciones;

/// <summary>
/// Quién ejecuta la operación de soporte: el usuario conectado (se graba como responsable) y el
/// usuario que la autorizó con su clave (puede ser el mismo). <see cref="Ahora"/> es la hora local de la empresa.
/// </summary>
public sealed record ContextoSoporte(string UsuarioConectado, string UsuarioAutoriza, DateTime Ahora);

/// <summary>Registro grabado en BITACORA_CAMBIO por la operación.</summary>
public sealed record BitacoraRegistradaDto(string CodigoEmpresa, string Status, int Secuencia);

/// <summary>
/// Efecto de la operación sobre la caja. Los movimientos del día de la sesión abierta ajustan
/// el dinero en caja al instante; los de días anteriores solo cambian la caja si se pidió
/// reconstruirla (<see cref="ReconstruidaDesde"/>); si no, quedan en <see cref="FechasPendientes"/>.
/// </summary>
public sealed record CajaAfectadaDto(
    string CodigoEmpresaCaja,
    decimal? MontoAnterior,
    decimal? MontoNuevo,
    DateTime? ReconstruidaDesde,
    IReadOnlyList<DateTime> FechasPendientes);

public sealed record ResultadoSoporteDto(
    string Mensaje,
    IReadOnlyList<BitacoraRegistradaDto> Bitacoras,
    CajaAfectadaDto? Caja);

// ---------- Consultas ----------

public sealed record PrendaSoporteDto(
    int Secuencia,
    string? Descripcion,
    decimal? Kilates,
    decimal? Peso,
    int? CodigoReloj,
    int? CantidadProducto,
    int? CodigoCategoriaPrenda,
    string? Categoria);

public sealed record PagoSoporteDto(
    int NumeroPago,
    DateTime? FechaPago,
    decimal? CantidadPagos,
    decimal? PagoInteres,
    decimal? PagoCapital,
    decimal? SaldoCapital,
    decimal? SaldoInteres,
    DateTime? PagadoHasta,
    string? UsuarioResponsable,
    int? SecuenciaRecibo,
    DateTime? HoraTransaccion);

public sealed record CopiaSoporteDto(
    int NumeroCopia,
    DateTime? Fecha,
    DateTime? Hora,
    decimal? Monto,
    string? UsuarioResponsable,
    int? SecuenciaRecibo);

public sealed record MovimientoSoporteDto(
    string CodigoEmpresa,
    int NumeroMovimiento,
    string CodigoTransaccion,
    int? CodigoGrupo,
    string? NumeroContrato,
    decimal? Monto,
    DateTime? Fecha,
    DateTime? Hora,
    string? Motivo,
    string? Usuario);

/// <summary>Reglas de validación de las prendas (GRUPOS.caracteristica_grupo y PARAMETROS_EMPRESA).</summary>
public sealed record ReglasPrendasDto(bool GrupoPrendario, bool TrabajarKilates, bool ExistenciaReloj);

public sealed record ContratoSoporteDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    int CodigoGrupo,
    string? AbreviaturaGrupo,
    string NumeroContrato,
    string IdCliente,
    string? NombreCliente,
    DateTime? FechaCreacion,
    decimal? CapitalPrestado,
    decimal? Interes,
    int? PlazoPago,
    decimal? SaldoCapital,
    decimal? SaldoActual,
    decimal? InteresMensual,
    decimal? MontoMaximo,
    DateTime? UltimaFechaPago,
    DateTime? FechaVencimiento,
    string? Observacion,
    string? UsuarioCreacion,
    DateTime? HoraCreacion,
    ReglasPrendasDto Reglas,
    DateTime? FechaSistema,
    int DiasGracia,
    IReadOnlyList<PrendaSoporteDto> Prendas,
    IReadOnlyList<PagoSoporteDto> Pagos,
    IReadOnlyList<CopiaSoporteDto> Copias,
    IReadOnlyList<MovimientoSoporteDto> Movimientos);

public sealed record RetiroSoporteDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    int CodigoGrupo,
    string? AbreviaturaGrupo,
    string NumeroContrato,
    string IdCliente,
    string? NombreCliente,
    DateTime? FechaPago,
    decimal? PagoCapital,
    decimal? PagoInteres,
    string? Comentario,
    string? CedulaRetirante,
    string? CalidadRecibo,
    string? NombreRetirante,
    string? UsuarioResponsable,
    int? SecuenciaRecibo,
    decimal? TasaInteres,
    decimal? CapitalPrestado,
    DateTime? FechaCreacion,
    IReadOnlyList<PrendaSoporteDto> Prendas,
    IReadOnlyList<MovimientoSoporteDto> Movimientos);

public sealed record ContratoAnuladoSoporteDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    int CodigoGrupo,
    string? AbreviaturaGrupo,
    string NumeroContrato,
    string? IdCliente,
    string? NombreCliente,
    DateTime? FechaCreacion,
    decimal? CapitalPrestado,
    decimal? TasaInteres,
    int? PlazoPago,
    decimal? InteresMensual,
    decimal? SaldoCapital,
    decimal? Saldo,
    DateTime? UltimaFechaPago,
    DateTime? FechaVencimiento,
    DateTime? FechaAnulacion,
    string? UsuarioAnulacion,
    string? UsuarioCreacion,
    DateTime? HoraCreacion,
    IReadOnlyList<PrendaSoporteDto> Prendas,
    IReadOnlyList<MovimientoSoporteDto> Movimientos);

public sealed record MovimientoManualSoporteDto(
    string CodigoEmpresa,
    int NumeroMovimiento,
    string Tipo,
    decimal Monto,
    DateTime? Fecha,
    DateTime? Hora,
    string? Motivo,
    string? Usuario);

public sealed record SesionCajaSoporteDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    DateTime FechaApertura,
    decimal? ValorInicial,
    decimal? ValorFinal,
    string? UsuarioApertura,
    string? UsuarioCierre,
    DateTime? HoraCierre,
    decimal? StatusSesion,
    bool Abierta,
    int CantidadMovimientos);

public sealed record ClienteResumenSoporteDto(
    string IdCliente,
    string? Nombre,
    string? Apellido,
    string? Telefono,
    int Contratos,
    int ContratosHistorial,
    int Retiros,
    int Copias,
    int CopiasHistorial,
    int Confiscados,
    int Prorrogas);

public sealed record MovimientoTemporalResumenDto(
    string CodigoEmpresaCaja,
    DateTime? FechaSesion,
    int EnCaja,
    int EnTemporal,
    IReadOnlyList<MovimientoSoporteDto> Faltantes,
    IReadOnlyList<MovimientoSoporteDto> Sobrantes);

public sealed record ReconstruccionSesionDto(
    DateTime FechaApertura,
    bool Abierta,
    decimal? InicialActual,
    decimal? FinalActual,
    decimal InicialNuevo,
    decimal FinalNuevo,
    decimal Ingresos,
    decimal Egresos);

public sealed record ReconstruccionCajaDto(
    string CodigoEmpresaCaja,
    DateTime Desde,
    decimal? MontoCajaActual,
    decimal? MontoCajaNuevo,
    IReadOnlyList<ReconstruccionSesionDto> Sesiones);

public sealed record BitacoraResumenDto(
    string CodigoEmpresa,
    string Status,
    string Descripcion,
    int Secuencia,
    int? CodigoGrupo,
    string? NumeroContrato,
    DateTime? Fecha,
    DateTime? Hora,
    string? Usuario,
    string? Extracto);

public sealed record PrendaBitacoraDto(int Secuencia, string? Descripcion, decimal? Kilates, decimal? Peso);

public sealed record BitacoraDetalleDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    string Status,
    string Descripcion,
    int Secuencia,
    int? CodigoGrupo,
    string? NumeroContrato,
    DateTime? Fecha,
    DateTime? Hora,
    string? Usuario,
    string? Observacion,
    IReadOnlyList<PrendaBitacoraDto> Prendas);

public sealed record AjusteSoporteDto(
    string CodigoEmpresa,
    int NumeroMovimiento,
    string CodigoTransaccion,
    int NumeroAjuste,
    string? TipoAjuste,
    decimal? Monto,
    DateTime? Fecha,
    DateTime? Hora,
    string? Comentario,
    string? Usuario);

public sealed record FiltroBitacora(DateTime? Desde, DateTime? Hasta, string? Status, string? NumeroContrato, string? CodigoEmpresa);

// ---------- Datos de las operaciones (entrada del repositorio) ----------

public sealed record EliminarContratoDatos(ContratoClave Contrato, bool ConfirmarConPagos, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record EliminarPagosDatos(
    ContratoClave Contrato, IReadOnlyList<int> NumerosPago, bool RevertirSaldos, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record EliminarRetiroDatos(ContratoClave Contrato, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record EliminarCopiasDatos(
    ContratoClave Contrato, IReadOnlyList<int> NumerosCopia, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record MovimientoManualClave(int NumeroMovimiento, string Tipo);

public sealed record EliminarMovimientosManualesDatos(
    string CodigoEmpresa, IReadOnlyList<MovimientoManualClave> Movimientos, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record RevertirAnulacionDatos(ContratoClave Contrato, bool ReconstruirCaja, ContextoSoporte Contexto);

public sealed record EliminarSesionDatos(string CodigoEmpresa, DateTime FechaApertura, ContextoSoporte Contexto);

public sealed record PrendaModificada(
    string Descripcion,
    decimal? Kilates,
    decimal? Peso,
    int? CodigoReloj,
    int? CantidadProducto,
    int? CodigoCategoriaPrenda);

public sealed record ModificarContratoDatos(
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
    ContextoSoporte Contexto);

public sealed record ModificarPagoDatos(
    ContratoClave Contrato,
    int NumeroPago,
    DateTime FechaPago,
    decimal CantidadPagos,
    decimal PagoInteres,
    decimal PagoCapital,
    DateTime PagadoHasta,
    bool ReconstruirCaja,
    ContextoSoporte Contexto);

public sealed record ModificarRetiroDatos(
    ContratoClave Contrato,
    DateTime FechaPago,
    decimal PagoCapital,
    decimal PagoInteres,
    bool ReconstruirCaja,
    ContextoSoporte Contexto);

public sealed record SesionModificada(DateTime FechaApertura, decimal ValorInicial, decimal? ValorFinal);

public sealed record ModificarSesionesDatos(string CodigoEmpresa, IReadOnlyList<SesionModificada> Sesiones, ContextoSoporte Contexto);

public sealed record ModificarMovimientoManualDatos(
    string CodigoEmpresa,
    int NumeroMovimiento,
    string Tipo,
    DateTime Fecha,
    decimal Monto,
    string Motivo,
    bool ReconstruirCaja,
    ContextoSoporte Contexto);

public sealed record CambiarCedulaDatos(string CodigoEmpresa, string IdAnterior, string IdNuevo, ContextoSoporte Contexto);

public sealed record ConfiscarContratoDatos(ContratoClave Contrato, ContextoSoporte Contexto);

public sealed record ActualizarMovimientoTemporalDatos(string CodigoEmpresa, ContextoSoporte Contexto);

public sealed record ReconstruirCajaDatos(string CodigoEmpresa, DateTime Desde, ContextoSoporte Contexto);
