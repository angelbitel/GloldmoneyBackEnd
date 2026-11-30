namespace GoldmoneyBackend.Application.Consultas;

/// <summary>Consultas diarias del SADE (Consultas: Contratos, Abonos, Retiros, Copias y Anulaciones Diarias).</summary>
public enum TipoConsultaDiaria
{
    Contratos,
    Abonos,
    Retiros,
    Copias,
    Anulaciones,
}

/// <summary>
/// Fila de una consulta diaria. Es una sola forma para los cinco tipos; cada tipo llena sus columnas
/// (igual que el grid del VB6, que crea columnas distintas según la opción).
/// </summary>
public sealed record ConsultaDiariaFilaDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    int CodigoGrupo,
    string? Grupo,
    string NumeroContrato,
    string? Cedula,
    string? NombreCliente,
    /// <summary>Fecha y hora en que se efectuó la transacción.</summary>
    DateTime? Efectuado,
    // Contratos
    decimal MontoPrestado,
    decimal SaldoCapital,
    decimal TasaInteres,
    decimal Mensualidad,
    decimal SaldoTotal,
    int Plazo,
    DateTime? Vence,
    // Abonos y retiros
    int NumeroPagos,
    decimal PagoInteres,
    decimal PagoCapital,
    DateTime? PagadoHasta,
    // Copias y anulaciones
    decimal Monto,
    string? Usuario);

public sealed record ConsultaDiariaDto(
    TipoConsultaDiaria Tipo,
    string CodigoEmpresa,
    DateTime Fecha,
    int Cantidad,
    decimal TotalInteres,
    decimal TotalCapital,
    decimal MontoTotal,
    IReadOnlyList<ConsultaDiariaFilaDto> Filas);

/// <summary>Línea del resumen de Control de Caja (una por tipo de transacción).</summary>
/// <param name="Signo">-1 sale de caja, 1 entra, 0 informativa (no mueve la caja).</param>
public sealed record ControlCajaLineaDto(
    string Seccion,
    string CodigoTransaccion,
    string Descripcion,
    int Cantidad,
    decimal Monto,
    int Signo);

public sealed record ControlCajaMovimientoDto(
    int NumeroMovimiento,
    string CodigoTransaccion,
    int? CodigoGrupo,
    string? NumeroContrato,
    decimal Monto,
    DateTime? Hora,
    string? Usuario,
    string? Motivo);

/// <summary>
/// Control de Caja del SADE: caja inicial de la fecha, transacciones agrupadas por sección y caja final.
/// </summary>
public sealed record ControlCajaDto(
    string CodigoEmpresa,
    string? NombreEmpresa,
    DateTime Fecha,
    string? Usuario,
    bool SesionEncontrada,
    decimal ValorInicial,
    decimal ValorFinal,
    IReadOnlyList<ControlCajaLineaDto> Lineas,
    IReadOnlyList<ControlCajaMovimientoDto> Movimientos,
    /// <summary>Usuarios con movimientos en la fecha, para filtrar.</summary>
    IReadOnlyList<string> Usuarios)
{
    /// <summary>
    /// Tramos del día separados por los arqueos de caja (ARQUEO_CAJA). Vacío si no hubo arqueos.
    /// La caja inicial de cada tramo es la caja final del anterior, como en el VB6.
    /// </summary>
    public IReadOnlyList<ControlCajaTramoDto> Tramos { get; init; } = [];

    /// <summary>
    /// True si, filtrando por usuario, la caja inicial es la del usuario (SESIONES_USUARIOS, caja por
    /// usuarios del VB6). False: se usa la caja inicial de la empresa, como hace el VB6 sin esa opción.
    /// </summary>
    public bool CajaInicialDelUsuario { get; init; }
}

/// <summary>Resumen de caja entre dos arqueos (HoraFin null = hasta el cierre del día).</summary>
public sealed record ControlCajaTramoDto(
    TimeSpan HoraInicio,
    TimeSpan? HoraFin,
    decimal ValorInicial,
    decimal ValorFinal,
    IReadOnlyList<ControlCajaLineaDto> Lineas);
