namespace GoldmoneyBackend.Application.Gerencia;

/// <summary>
/// Cuadro de mando de gerencia de una empresa. Todas las fechas son relativas a la fecha del
/// sistema (última apertura de la caja), no al reloj del servidor.
/// </summary>
public sealed record TableroGerenciaDto(
    string CodigoEmpresa,
    DateTime FechaSistema,
    int DiasGracia,
    CarteraTableroDto Cartera,
    IReadOnlyList<TramoMoraDto> Mora,
    GarantiaTableroDto Garantia,
    ActividadPeriodoDto Hoy,
    ActividadPeriodoDto MesEnCurso,
    /// <summary>Del día 1 del mes anterior al mismo día del mes (para comparar con el mes en curso).</summary>
    ActividadPeriodoDto MesAnteriorMismoPeriodo,
    /// <summary>Últimos 12 meses, del más antiguo al mes de la fecha del sistema.</summary>
    IReadOnlyList<ActividadMesDto> Tendencia,
    /// <summary>Contratos vencidos con mayor saldo de capital.</summary>
    IReadOnlyList<ContratoVencidoTableroDto> MayoresVencidos);

/// <summary>Cartera activa. Vencido = meses que debe mayor que el plazo (misma regla que Contratos Vencidos).</summary>
public sealed record CarteraTableroDto(
    int Contratos,
    int Clientes,
    decimal CapitalColocado,
    decimal InteresPorCobrar,
    decimal PrestamoPromedio,
    int Vencidos,
    decimal CapitalVencido,
    decimal InteresVencido);

/// <summary>Contratos activos agrupados por meses que deben.</summary>
public sealed record TramoMoraDto(
    string Tramo,
    int MesesDesde,
    int? MesesHasta,
    int Contratos,
    decimal Capital,
    decimal Interes);

public sealed record GarantiaTableroDto(
    int Prendas,
    decimal Gramos,
    /// <summary>Prendas sin peso registrado (contratos antiguos, relojes, artículos).</summary>
    int PrendasSinPeso,
    IReadOnlyList<GarantiaKilateDto> PorKilate);

public sealed record GarantiaKilateDto(decimal Kilates, int Prendas, decimal Gramos);

public sealed record ActividadPeriodoDto(
    DateTime Desde,
    DateTime Hasta,
    int Empenos,
    decimal CapitalPrestado,
    int Pagos,
    decimal InteresCobrado,
    decimal CapitalCobrado,
    int Retiros,
    int Remates,
    int Anulados);

public sealed record ActividadMesDto(
    int Anio,
    int Mes,
    int Empenos,
    decimal CapitalPrestado,
    int Pagos,
    decimal InteresCobrado,
    decimal CapitalCobrado,
    int Retiros,
    int Remates,
    int Anulados);

public sealed record ContratoVencidoTableroDto(
    string CodigoEmpresa,
    int CodigoGrupo,
    string NumeroContrato,
    string? IdCliente,
    string Cliente,
    int MesesDebe,
    decimal SaldoCapital,
    decimal SaldoInteres,
    DateTime? UltimaFechaPago);

/// <summary>
/// Actividad de un día: empeños (fecha de creación, sin anulados), pagos (PAGOS + HISTORIAL_PAGOS)
/// y salidas de cartera (fecha de ingreso al historial).
/// </summary>
public sealed record ActividadDiaDatos(
    DateTime Fecha,
    int Empenos,
    decimal CapitalPrestado,
    int Pagos,
    decimal InteresCobrado,
    decimal CapitalCobrado,
    int Retiros,
    int Remates,
    int Anulados);

/// <summary>Prendas de los contratos activos agrupadas por kilataje (null = sin kilataje).</summary>
public sealed record GarantiaKilateDatos(decimal? Kilates, int Prendas, decimal Gramos, int PrendasSinPeso);
