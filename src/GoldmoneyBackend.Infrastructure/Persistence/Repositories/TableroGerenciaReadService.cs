using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Application.Gerencia;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>
/// Agregados del cuadro de mando de gerencia. Los contratos y pagos cerrados viven en las tablas
/// HISTORIAL_*, por eso cada medida une la tabla activa con su historial.
/// </summary>
public sealed class TableroGerenciaReadService(LegacyDataDbContext db) : ITableroGerenciaReadService
{
    private const string StatusRetirado = "RC";
    private const string StatusRematado = "CF";
    private const string StatusAnulado = "AC";

    public async Task<IReadOnlyList<ActividadDiaDatos>> GetActividadDiariaAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var empresa = codigoEmpresa.Trim();
        var inicio = desde.Date;
        var fin = hasta.Date;

        // Empeños por fecha de creación (los anulados no cuentan como préstamo), pagos por fecha de
        // pago y salidas de cartera por la fecha en que el contrato pasó al historial.
        var filas = await db.Database.SqlQuery<ActividadFila>($"""
            SELECT x.Fecha AS Fecha,
                   SUM(x.Empenos) AS Empenos, CAST(SUM(x.CapitalPrestado) AS decimal(18, 2)) AS CapitalPrestado,
                   SUM(x.Pagos) AS Pagos, CAST(SUM(x.InteresCobrado) AS decimal(18, 2)) AS InteresCobrado,
                   CAST(SUM(x.CapitalCobrado) AS decimal(18, 2)) AS CapitalCobrado,
                   SUM(x.Retiros) AS Retiros, SUM(x.Remates) AS Remates, SUM(x.Anulados) AS Anulados
            FROM (
                SELECT CAST(fecha_creacion AS date) AS Fecha, 1 AS Empenos, ISNULL(capital_prestado, 0) AS CapitalPrestado,
                       0 AS Pagos, 0 AS InteresCobrado, 0 AS CapitalCobrado, 0 AS Retiros, 0 AS Remates, 0 AS Anulados
                FROM CONTRATOS
                WHERE codigo_empresa = {empresa} AND fecha_creacion >= {inicio} AND fecha_creacion < {fin}
                UNION ALL
                SELECT CAST(fecha_creacion AS date), 1, ISNULL(capital_prestado, 0), 0, 0, 0, 0, 0, 0
                FROM HISTORIAL_CONTRATOS
                WHERE codigo_empresa = {empresa} AND status_historial <> {StatusAnulado}
                  AND fecha_creacion >= {inicio} AND fecha_creacion < {fin}
                UNION ALL
                SELECT CAST(fecha_pago AS date), 0, 0, 1, ISNULL(pago_interes, 0), ISNULL(pago_capital, 0), 0, 0, 0
                FROM PAGOS
                WHERE codigo_empresa = {empresa} AND fecha_pago >= {inicio} AND fecha_pago < {fin}
                UNION ALL
                SELECT CAST(fecha_pago AS date), 0, 0, 1, ISNULL(pago_interes, 0), ISNULL(pago_capital, 0), 0, 0, 0
                FROM HISTORIAL_PAGOS
                WHERE codigo_empresa = {empresa} AND fecha_pago >= {inicio} AND fecha_pago < {fin}
                UNION ALL
                SELECT CAST(fecha_ingreso AS date), 0, 0, 0, 0, 0,
                       CASE WHEN status_historial = {StatusRetirado} THEN 1 ELSE 0 END,
                       CASE WHEN status_historial = {StatusRematado} THEN 1 ELSE 0 END,
                       CASE WHEN status_historial = {StatusAnulado} THEN 1 ELSE 0 END
                FROM HISTORIAL_CONTRATOS
                WHERE codigo_empresa = {empresa} AND fecha_ingreso >= {inicio} AND fecha_ingreso < {fin}
            ) x
            GROUP BY x.Fecha
            """).ToListAsync(cancellationToken);

        return filas
            .OrderBy(f => f.Fecha)
            .Select(f => new ActividadDiaDatos(f.Fecha, f.Empenos, f.CapitalPrestado, f.Pagos, f.InteresCobrado,
                f.CapitalCobrado, f.Retiros, f.Remates, f.Anulados))
            .ToList();
    }

    public async Task<IReadOnlyList<GarantiaKilateDatos>> GetGarantiaAsync(string codigoEmpresa, CancellationToken cancellationToken)
    {
        var empresa = codigoEmpresa.Trim();

        // Piezas = cantidad_producto; las líneas con cantidad 0 son notas de la prenda anterior.
        var filas = await db.Database.SqlQuery<GarantiaFila>($"""
            SELECT CAST(d.kilates AS decimal(9, 2)) AS Kilates,
                   CAST(SUM(ISNULL(d.cantidad_producto, 0)) AS int) AS Prendas,
                   CAST(SUM(ISNULL(d.peso, 0)) AS decimal(18, 2)) AS Gramos,
                   CAST(SUM(CASE WHEN ISNULL(d.peso, 0) = 0 THEN ISNULL(d.cantidad_producto, 0) ELSE 0 END) AS int) AS PrendasSinPeso
            FROM DETALLES_CONTRATOS d
            INNER JOIN CONTRATOS c
                ON c.codigo_empresa = d.codigo_empresa AND c.codigo_grupo = d.codigo_grupo
                AND c.numero_contrato = d.numero_contrato
            WHERE c.codigo_empresa = {empresa}
            GROUP BY d.kilates
            """).ToListAsync(cancellationToken);

        return filas
            .Select(f => new GarantiaKilateDatos(f.Kilates, f.Prendas ?? 0, f.Gramos ?? 0m, f.PrendasSinPeso ?? 0))
            .ToList();
    }

    private sealed class ActividadFila
    {
        public DateTime Fecha { get; set; }
        public int Empenos { get; set; }
        public decimal CapitalPrestado { get; set; }
        public int Pagos { get; set; }
        public decimal InteresCobrado { get; set; }
        public decimal CapitalCobrado { get; set; }
        public int Retiros { get; set; }
        public int Remates { get; set; }
        public int Anulados { get; set; }
    }

    private sealed class GarantiaFila
    {
        public decimal? Kilates { get; set; }
        public int? Prendas { get; set; }
        public decimal? Gramos { get; set; }
        public int? PrendasSinPeso { get; set; }
    }
}
