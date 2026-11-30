namespace GoldmoneyBackend.Application.Empenios.Queries.GetContratoById;

public sealed record ContratoCompletoDto(
    string ContratoId,
    string CodigoEmpresa,
    int CodigoGrupo,
    string NumeroContrato,
    string? IdCliente,
    DateTime FechaCreacion,
    decimal CapitalPrestado,
    decimal Interes,
    decimal SaldoActual,
    decimal Mensualidad,
    string? Observacion,
    DateTime UltimaFechaPago,
    decimal SaldoCapital,
    DateTime FechaVencimiento,
    int PlazoPago,
    string? UsuarioResponsable,
    decimal MontoMaximo,
    string? Serie,
    IReadOnlyList<ContratoDetalleDto> Detalles)
{
    /// <summary>Estado administrativo (copia/anulación) calculado con las reglas de SADE.</summary>
    public Transacciones.AdministracionContratoDto? Administracion { get; init; }

    /// <summary>Solo en contratos cerrados: RC retirado, CF rematado, AC anulado. Null si está activo.</summary>
    public string? EstadoHistorial { get; init; }

    /// <summary>Fecha en que el contrato pasó al historial (retiro, remate o anulación).</summary>
    public DateTime? FechaCierre { get; init; }
}