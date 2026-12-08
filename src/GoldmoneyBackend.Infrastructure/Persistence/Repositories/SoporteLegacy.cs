using GoldmoneyBackend.Application.Soporte.Operaciones;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>De dónde se copian las prendas al detalle de la bitácora.</summary>
internal enum OrigenPrendas
{
    Contrato,
    Historial,
}

/// <summary>Cambio de dinero en caja provocado por una operación de soporte, en la fecha del movimiento.</summary>
internal sealed record CambioCaja(DateTime Fecha, decimal Delta);

/// <summary>Caja que maneja una empresa y empresas que la comparten (cursor de sp_Reconstruccion_de_Caja).</summary>
internal sealed record CajaEmpresa(string CodigoCaja, IReadOnlyList<string> Empresas);

/// <summary>Movimiento de MOVIMIENTO_CAJA leído con SQL crudo.</summary>
internal sealed class MovimientoFila
{
    public string CodigoEmpresa { get; set; } = string.Empty;
    public int NumeroMovimiento { get; set; }
    public string CodigoTransaccion { get; set; } = string.Empty;
    public int? CodigoGrupo { get; set; }
    public string? NumeroContrato { get; set; }
    public decimal Monto { get; set; }
    public DateTime? Fecha { get; set; }
    public DateTime? Hora { get; set; }
    public string? Motivo { get; set; }
    public string? Usuario { get; set; }

    public MovimientoSoporteDto ADto() =>
        new(CodigoEmpresa.Trim(), NumeroMovimiento, CodigoTransaccion.Trim(), CodigoGrupo, NumeroContrato?.Trim(), Monto, Fecha, Hora,
            Motivo?.Trim(), Usuario?.Trim());

    /// <summary>Lo que cambia la caja si este movimiento desaparece.</summary>
    public CambioCaja AlEliminar() => new((Fecha ?? DateTime.MinValue).Date, -ReglasSoporte.SignoCaja(CodigoTransaccion) * Monto);
}

/// <summary>
/// Escrituras compartidas por las operaciones de soporte: bitácora (BITACORA_CAMBIO y su detalle),
/// ajustes de caja (AJUSTES), movimientos de caja y el ajuste/reconstrucción del dinero en caja.
/// Todo se ejecuta dentro de la transacción de la operación.
/// </summary>
internal static class SoporteLegacy
{
    // Las horas de BITACORA_CAMBIO y AJUSTES se guardan sobre el 30/12/1899 (fecha cero de VB6).
    private static readonly DateTime BaseHoraVb6 = new(1899, 12, 30);

    // Menor fecha que acepta un datetime de SQL Server.
    private static readonly DateTime FechaMinimaSql = new(1753, 1, 1);

    public static DateTime HoraBitacora(DateTime ahora) => BaseHoraVb6.Add(new TimeSpan(ahora.Hour, ahora.Minute, ahora.Second));

    public static string Recortar(string? texto, int largo)
    {
        var valor = texto?.Trim() ?? string.Empty;
        return valor.Length > largo ? valor[..largo] : valor;
    }

    // ---------------- Secuencias ----------------

    /// <summary>
    /// Siguiente valor de SECUENCIAS_EMPRESA, saltando por encima de lo que ya existe en la tabla
    /// destino: en la base hay secuencias atrasadas (SEC_CAJA está por debajo del último movimiento).
    /// </summary>
    private static async Task<int> SecuenciaSeguraAsync(
        LegacyDataDbContext db, string codigoEmpresa, string codigoSecuencia, Func<Task<int>> maximoExistente, CancellationToken ct)
    {
        var siguiente = await OperacionesCajaLegacy.SiguienteSecuenciaAsync(db, codigoEmpresa, codigoSecuencia, ct);
        var maximo = await maximoExistente();
        if (siguiente > maximo) return siguiente;

        var nuevo = maximo + 1;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE SECUENCIAS_EMPRESA SET secuencia_actual = {nuevo}
            WHERE LTRIM(RTRIM(codigo_empresa)) = {codigoEmpresa} AND LTRIM(RTRIM(codigo_secuencia)) = {codigoSecuencia}
            """, ct);
        return nuevo;
    }

    /// <summary>Número para un movimiento nuevo de caja (SEC_CAJA, nunca por debajo del máximo existente).</summary>
    public static Task<int> NuevoNumeroMovimientoAsync(LegacyDataDbContext db, string codigoEmpresa, CancellationToken ct) =>
        SecuenciaSeguraAsync(db, codigoEmpresa, OperacionesCajaLegacy.SecuenciaCaja, () =>
            db.Database.SqlQuery<int>($"""
                SELECT ISNULL(MAX(n), 0) AS Value FROM (
                    SELECT MAX(numero_movimiento) AS n FROM MOVIMIENTO_CAJA WITH (UPDLOCK, HOLDLOCK) WHERE codigo_empresa = {codigoEmpresa}
                    UNION ALL
                    SELECT MAX(numero_movimiento) FROM MOVIMIENTO_TEMPORAL WITH (UPDLOCK, HOLDLOCK) WHERE codigo_empresa = {codigoEmpresa}) x
                """).SingleAsync(ct), ct);

    /// <summary>Movimiento en MOVIMIENTO_CAJA y su copia en MOVIMIENTO_TEMPORAL (sp_ad_Movimiento_Caja).</summary>
    public static async Task<int> AgregarMovimientoAsync(
        LegacyDataDbContext db, string codigoEmpresa, int? codigoGrupo, string? numeroContrato, string codigoTransaccion,
        decimal monto, DateTime fecha, DateTime hora, string motivo, string usuario, CancellationToken ct)
    {
        var numero = await NuevoNumeroMovimientoAsync(db, codigoEmpresa, ct);
        var horaLegacy = OperacionesCajaLegacy.SoloHora(hora);
        var responsable = Recortar(usuario, 14);
        var motivoCorto = Recortar(motivo, 60);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO MOVIMIENTO_CAJA (codigo_empresa, numero_movimiento, codigo_transaccion, codigo_grupo, numero_contrato,
                monto_transaccion, fecha_transaccion, hora_transaccion, motivo_transaccion, usuario_responsable)
            VALUES ({codigoEmpresa}, {numero}, {codigoTransaccion}, {codigoGrupo}, {numeroContrato},
                {monto}, {fecha.Date}, {horaLegacy}, {motivoCorto}, {responsable});

            INSERT INTO MOVIMIENTO_TEMPORAL (codigo_empresa, numero_movimiento, codigo_transaccion, codigo_grupo, numero_contrato,
                monto_transaccion, fecha_transaccion, hora_transaccion, motivo_transaccion, usuario_responsable)
            VALUES ({codigoEmpresa}, {numero}, {codigoTransaccion}, {codigoGrupo}, {numeroContrato},
                {monto}, {fecha.Date}, {horaLegacy}, {motivoCorto}, {responsable});
            """, ct);

        return numero;
    }

    /// <summary>Elimina un movimiento de MOVIMIENTO_CAJA y su copia en MOVIMIENTO_TEMPORAL.</summary>
    public static async Task EliminarMovimientoAsync(LegacyDataDbContext db, MovimientoFila m, CancellationToken ct)
    {
        var filas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM MOVIMIENTO_CAJA WHERE codigo_empresa = {m.CodigoEmpresa} AND numero_movimiento = {m.NumeroMovimiento}
              AND codigo_transaccion = {m.CodigoTransaccion}
            """, ct);
        if (filas != 1)
            throw new ConflictDomainException($"Estimado usuario, el movimiento de caja {m.NumeroMovimiento} ya no existe.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM MOVIMIENTO_TEMPORAL WHERE codigo_empresa = {m.CodigoEmpresa} AND numero_movimiento = {m.NumeroMovimiento}
              AND codigo_transaccion = {m.CodigoTransaccion}
            """, ct);
    }

    /// <summary>Cambia fecha, monto y motivo de un movimiento (y de su copia en MOVIMIENTO_TEMPORAL).</summary>
    public static async Task ModificarMovimientoAsync(
        LegacyDataDbContext db, MovimientoFila m, DateTime fecha, decimal monto, string? motivo, CancellationToken ct)
    {
        var motivoCorto = motivo is null ? m.Motivo : Recortar(motivo, 60);
        // Si el día no cambia se conserva la fecha original (los registros web guardan también la hora).
        var nuevaFecha = m.Fecha is { } original && original.Date == fecha.Date ? original : fecha.Date;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE MOVIMIENTO_CAJA SET fecha_transaccion = {nuevaFecha}, monto_transaccion = {monto}, motivo_transaccion = {motivoCorto}
            WHERE codigo_empresa = {m.CodigoEmpresa} AND numero_movimiento = {m.NumeroMovimiento} AND codigo_transaccion = {m.CodigoTransaccion};

            UPDATE MOVIMIENTO_TEMPORAL SET fecha_transaccion = {nuevaFecha}, monto_transaccion = {monto}, motivo_transaccion = {motivoCorto}
            WHERE codigo_empresa = {m.CodigoEmpresa} AND numero_movimiento = {m.NumeroMovimiento} AND codigo_transaccion = {m.CodigoTransaccion};
            """, ct);
    }

    /// <summary>Movimientos de caja de un contrato (todas las transacciones).</summary>
    public static Task<List<MovimientoFila>> MovimientosContratoAsync(
        LegacyDataDbContext db, string codigoEmpresa, int codigoGrupo, string numeroContrato, CancellationToken ct) =>
        db.Database.SqlQuery<MovimientoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento, RTRIM(codigo_transaccion) AS CodigoTransaccion,
                   codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, CAST(ISNULL(monto_transaccion, 0) AS decimal(18, 2)) AS Monto,
                   fecha_transaccion AS Fecha, hora_transaccion AS Hora, RTRIM(motivo_transaccion) AS Motivo, RTRIM(usuario_responsable) AS Usuario
            FROM MOVIMIENTO_CAJA
            WHERE codigo_empresa = {codigoEmpresa} AND codigo_grupo = {codigoGrupo} AND numero_contrato = {numeroContrato}
            """).ToListAsync(ct);

    public static async Task<MovimientoFila?> MovimientoAsync(
        LegacyDataDbContext db, string codigoEmpresa, int numeroMovimiento, string codigoTransaccion, CancellationToken ct) =>
        (await db.Database.SqlQuery<MovimientoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento, RTRIM(codigo_transaccion) AS CodigoTransaccion,
                   codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, CAST(ISNULL(monto_transaccion, 0) AS decimal(18, 2)) AS Monto,
                   fecha_transaccion AS Fecha, hora_transaccion AS Hora, RTRIM(motivo_transaccion) AS Motivo, RTRIM(usuario_responsable) AS Usuario
            FROM MOVIMIENTO_CAJA WITH (UPDLOCK, ROWLOCK)
            WHERE codigo_empresa = {codigoEmpresa} AND numero_movimiento = {numeroMovimiento} AND codigo_transaccion = {codigoTransaccion}
            """).ToListAsync(ct)).FirstOrDefault();

    // ---------------- Bitácora y ajustes ----------------

    /// <summary>Registro en BITACORA_CAMBIO; la secuencia sale de SECUENCIAS_EMPRESA con el código = status.</summary>
    public static async Task<BitacoraRegistradaDto> RegistrarBitacoraAsync(
        LegacyDataDbContext db, string codigoEmpresa, string status, int? codigoGrupo, string? numeroContrato,
        string observacion, ContextoSoporte ctx, CancellationToken ct)
    {
        var secuencia = await SecuenciaSeguraAsync(db, codigoEmpresa, status, () =>
            db.Database.SqlQuery<int>($"""
                SELECT ISNULL(MAX(secuencia_contrato), 0) AS Value FROM BITACORA_CAMBIO WITH (UPDLOCK, HOLDLOCK)
                WHERE codigo_empresa = {codigoEmpresa} AND status = {status}
                """).SingleAsync(ct), ct);

        var texto = ReglasSoporte.Completar(observacion, ctx);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO BITACORA_CAMBIO (codigo_empresa, codigo_grupo, numero_contrato, secuencia_contrato, status,
                fecha_transaccion, hora_transaccion, observacion, nombre_usuario)
            VALUES ({codigoEmpresa}, {codigoGrupo}, {numeroContrato}, {secuencia}, {status},
                {ctx.Ahora.Date}, {HoraBitacora(ctx.Ahora)}, {texto}, {Recortar(ctx.UsuarioConectado, 15)})
            """, ct);

        return new BitacoraRegistradaDto(codigoEmpresa, status, secuencia);
    }

    /// <summary>Copia las prendas del contrato (o de su historial) a DETALLE_BITACORA_CAMBIO.</summary>
    public static Task RegistrarDetalleBitacoraAsync(
        LegacyDataDbContext db, BitacoraRegistradaDto bitacora, int codigoGrupo, string numeroContrato, OrigenPrendas origen, CancellationToken ct) =>
        origen == OrigenPrendas.Contrato
            ? db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO DETALLE_BITACORA_CAMBIO (codigo_empresa, codigo_grupo, numero_contrato, secuencia_contrato, secuencia_detalle,
                    descripcion, kilates, peso, status)
                SELECT codigo_empresa, codigo_grupo, numero_contrato, {bitacora.Secuencia}, secuencia_contratos,
                    LEFT(descripcion, 200), kilates, peso, {bitacora.Status}
                FROM DETALLES_CONTRATOS
                WHERE codigo_empresa = {bitacora.CodigoEmpresa} AND codigo_grupo = {codigoGrupo} AND numero_contrato = {numeroContrato}
                """, ct)
            : db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO DETALLE_BITACORA_CAMBIO (codigo_empresa, codigo_grupo, numero_contrato, secuencia_contrato, secuencia_detalle,
                    descripcion, kilates, peso, status)
                SELECT codigo_empresa, codigo_grupo, numero_contrato, {bitacora.Secuencia}, numero_detalle,
                    LEFT(descripcion, 200), kilates, peso, {bitacora.Status}
                FROM H_DETALLES_CONTRATOS
                WHERE codigo_empresa = {bitacora.CodigoEmpresa} AND codigo_grupo = {codigoGrupo} AND numero_contrato = {numeroContrato}
                """, ct);

    /// <summary>
    /// Registro en AJUSTES ligado al movimiento de caja involucrado (o al código de la bitácora con
    /// movimiento 0 si no hay uno). numero_ajuste sale de la secuencia AJUSTES.
    /// </summary>
    public static async Task RegistrarAjusteAsync(
        LegacyDataDbContext db, string codigoEmpresa, int numeroMovimiento, string codigoTransaccion, AjusteCaja? ajuste,
        ContextoSoporte ctx, CancellationToken ct)
    {
        if (ajuste is null || ajuste.Monto == 0m) return;

        var numeroAjuste = await SecuenciaSeguraAsync(db, codigoEmpresa, CodigosBitacora.SecuenciaAjustes, () =>
            db.Database.SqlQuery<int>($"""
                SELECT ISNULL(MAX(numero_ajuste), 0) AS Value FROM AJUSTES WITH (UPDLOCK, HOLDLOCK) WHERE codigo_empresa = {codigoEmpresa}
                """).SingleAsync(ct), ct);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO AJUSTES (codigo_empresa, numero_movimiento, codigo_transaccion, numero_ajuste, tipo_ajuste, monto_ajuste,
                fecha_ajuste, hora_ajuste, comentario, usuario_ajuste)
            VALUES ({codigoEmpresa}, {numeroMovimiento}, {codigoTransaccion}, {numeroAjuste}, {ajuste.Tipo}, {ajuste.Monto},
                {ctx.Ahora.Date}, {HoraBitacora(ctx.Ahora)}, {Recortar(ajuste.Comentario, 550)}, {Recortar(ctx.UsuarioConectado, 14)})
            """, ct);
    }

    /// <summary>Ajuste por el movimiento eliminado, con el comentario del VB6 según su tipo.</summary>
    public static AjusteCaja? AjusteAlEliminar(MovimientoFila m)
    {
        if (m.Monto == 0m) return null;
        return m.CodigoTransaccion.Trim().ToUpperInvariant() switch
        {
            "EN" or "EA" => ReglasSoporte.AjusteEliminarContrato(m.Monto),
            "AI" or "AP" => ReglasSoporte.AjusteEliminarPago(m.Monto),
            "MR" or "IR" => ReglasSoporte.AjusteEliminarRetiro(m.Monto),
            "CR" => ReglasSoporte.AjusteEliminarCopia(m.Monto),
            "DD" or "RD" => ReglasSoporte.AjusteEliminarMovimientoManual(m.CodigoTransaccion, m.Monto),
            _ => null,
        };
    }

    // ---------------- Caja ----------------

    public static async Task<CajaEmpresa> ResolverCajaAsync(LegacyDataDbContext db, string codigoEmpresa, CancellationToken ct)
    {
        var empresas = await db.Empresas.AsNoTracking()
            .Select(e => new { e.CodigoEmpresa, e.CodEmpresaCaja, e.ManejoCajaDep })
            .ToListAsync(ct);
        var codigos = empresas.Select(e => e.CodigoEmpresa.Trim()).ToHashSet();

        // Igual que los flujos normales (TransaccionesContratoRepository.ResolverEmpresaCajaAsync): una
        // empresa usa la caja de cod_empresa_caja solo si manejo_caja_dep = 1 (y esa empresa existe);
        // si no, maneja su propia caja.
        string CajaDe(string codigo, int? manejoCajaDep, int? codEmpresaCaja) =>
            manejoCajaDep == 1 && codEmpresaCaja is { } cod && codigos.Contains(cod.ToString()) ? cod.ToString() : codigo;

        var propia = empresas.FirstOrDefault(e => e.CodigoEmpresa.Trim() == codigoEmpresa.Trim())
            ?? throw new NotFoundDomainException($"Estimado usuario, la empresa {codigoEmpresa} no existe.");
        var caja = CajaDe(propia.CodigoEmpresa.Trim(), propia.ManejoCajaDep, propia.CodEmpresaCaja);

        // Miembros: la dueña de la caja y todas las que dependen de ella.
        var miembros = empresas
            .Select(e => new { Codigo = e.CodigoEmpresa.Trim(), Caja = CajaDe(e.CodigoEmpresa.Trim(), e.ManejoCajaDep, e.CodEmpresaCaja) })
            .Where(e => e.Caja == caja)
            .Select(e => e.Codigo)
            .Distinct()
            .ToList();
        return new CajaEmpresa(caja, miembros);
    }

    public static async Task<decimal?> MontoCajaAsync(LegacyDataDbContext db, string codigoCaja, CancellationToken ct) =>
        (await db.Database.SqlQuery<decimal?>($"""
            SELECT CAST(monto_auxiliar AS decimal(18, 2)) AS Value FROM EMPRESA WHERE codigo_empresa = {codigoCaja}
            """).ToListAsync(ct)).FirstOrDefault();

    /// <summary>Fecha de la sesión abierta de la caja: la última sesión, si no tiene hora de cierre.</summary>
    public static async Task<DateTime?> SesionAbiertaAsync(LegacyDataDbContext db, string codigoCaja, CancellationToken ct)
    {
        var ultima = await db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == codigoCaja)
            .OrderByDescending(x => x.FechaApertura)
            .Select(x => new { x.FechaApertura, x.HoraCierre })
            .FirstOrDefaultAsync(ct);
        return ultima is { HoraCierre: null } ? ultima.FechaApertura.Date : null;
    }

    /// <summary>Fecha del sistema: la sesión abierta de la caja o, si no hay, la fecha local de la empresa.</summary>
    public static async Task<DateTime> FechaSistemaAsync(LegacyDataDbContext db, string codigoEmpresa, DateTime ahora, CancellationToken ct)
    {
        var caja = await ResolverCajaAsync(db, codigoEmpresa, ct);
        return await SesionAbiertaAsync(db, caja.CodigoCaja, ct) ?? ahora.Date;
    }

    private sealed class TotalFila
    {
        public DateTime Fecha { get; set; }
        public decimal Ingresos { get; set; }
        public decimal Egresos { get; set; }
    }

    private static async Task<Dictionary<DateTime, TotalesDia>> TotalesPorDiaAsync(
        LegacyDataDbContext db, CajaEmpresa caja, DateTime desde, CancellationToken ct)
    {
        var totales = new Dictionary<DateTime, TotalesDia>();
        foreach (var empresa in caja.Empresas)
        {
            var filas = await db.Database.SqlQuery<TotalFila>($"""
                SELECT CAST(CAST(fecha_transaccion AS date) AS datetime) AS Fecha,
                       CAST(ISNULL(SUM(CASE WHEN codigo_transaccion IN ('AI', 'AP', 'MR', 'IR', 'CR', 'DD') THEN monto_transaccion ELSE 0 END), 0) AS decimal(18, 2)) AS Ingresos,
                       CAST(ISNULL(SUM(CASE WHEN codigo_transaccion IN ('EN', 'EA', 'RD') THEN monto_transaccion ELSE 0 END), 0) AS decimal(18, 2)) AS Egresos
                FROM MOVIMIENTO_CAJA
                WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {desde.Date}
                GROUP BY CAST(fecha_transaccion AS date)
                """).ToListAsync(ct);

            foreach (var f in filas)
            {
                var dia = f.Fecha.Date;
                totales[dia] = totales.TryGetValue(dia, out var t)
                    ? new TotalesDia(t.Ingresos + f.Ingresos, t.Egresos + f.Egresos)
                    : new TotalesDia(f.Ingresos, f.Egresos);
            }
        }

        return totales;
    }

    /// <summary>Vista previa de la reconstrucción: sesiones desde la fecha (y la anterior como punto de partida).</summary>
    public static async Task<ReconstruccionCajaDto> PrevisualizarReconstruccionAsync(
        LegacyDataDbContext db, string codigoEmpresa, DateTime desde, CancellationToken ct)
    {
        var caja = await ResolverCajaAsync(db, codigoEmpresa, ct);
        var inicio = desde.Date;

        var anterior = await db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == caja.CodigoCaja && x.FechaApertura < inicio)
            .OrderByDescending(x => x.FechaApertura)
            .Select(x => new { x.FechaApertura, x.ValorInicialCaja, x.ValorFinalCaja, x.HoraCierre })
            .FirstOrDefaultAsync(ct);

        var desdeFecha = await db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == caja.CodigoCaja && x.FechaApertura >= inicio)
            .OrderBy(x => x.FechaApertura)
            .Select(x => new { x.FechaApertura, x.ValorInicialCaja, x.ValorFinalCaja, x.HoraCierre })
            .ToListAsync(ct);

        var ultimaFecha = desdeFecha.Count > 0 ? desdeFecha[^1].FechaApertura : (DateTime?)null;
        var sesiones = new List<SesionReconstruccion>();
        if (anterior is not null)
            sesiones.Add(new SesionReconstruccion(anterior.FechaApertura, anterior.ValorInicialCaja, anterior.ValorFinalCaja, false));
        sesiones.AddRange(desdeFecha.Select(s => new SesionReconstruccion(
            s.FechaApertura, s.ValorInicialCaja, s.ValorFinalCaja, s.HoraCierre is null && s.FechaApertura == ultimaFecha)));

        var totales = await TotalesPorDiaAsync(db, caja, inicio, ct);
        var calculo = ReglasSoporte.CalcularReconstruccion(sesiones, totales, inicio);
        var montoActual = await MontoCajaAsync(db, caja.CodigoCaja, ct);
        var montoNuevo = calculo.Count > 0 ? calculo[^1].FinalNuevo : montoActual;

        return new ReconstruccionCajaDto(caja.CodigoCaja, inicio, montoActual, montoNuevo, calculo);
    }

    /// <summary>
    /// Aplica la reconstrucción (sp_Reconstruccion_de_Caja para cada fecha): reescribe el inicial y el
    /// final de cada sesión desde la fecha y deja monto_auxiliar en el final de la última. La sesión
    /// abierta conserva su valor final (lo escribe el cierre).
    /// </summary>
    public static async Task<ReconstruccionCajaDto> AplicarReconstruccionAsync(
        LegacyDataDbContext db, string codigoEmpresa, DateTime desde, CancellationToken ct)
    {
        var vista = await PrevisualizarReconstruccionAsync(db, codigoEmpresa, desde, ct);
        if (vista.Sesiones.Count == 0)
            throw new DomainValidationException(
                $"Estimado usuario, no hay sesiones de caja desde el {ReglasSoporte.Fecha(desde)} para reconstruir.");

        foreach (var s in vista.Sesiones)
        {
            if (s.Abierta)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE INICIO_CIERRE_SESION SET valor_inicial_caja = {s.InicialNuevo}
                    WHERE codigo_empresa = {vista.CodigoEmpresaCaja} AND fecha_apertura = {s.FechaApertura}
                    """, ct);
            }
            else
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE INICIO_CIERRE_SESION SET valor_inicial_caja = {s.InicialNuevo}, valor_final_caja = {s.FinalNuevo}
                    WHERE codigo_empresa = {vista.CodigoEmpresaCaja} AND fecha_apertura = {s.FechaApertura}
                    """, ct);
            }
        }

        var filas = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE EMPRESA SET monto_auxiliar = {vista.MontoCajaNuevo} WHERE codigo_empresa = {vista.CodigoEmpresaCaja}
            """, ct);
        if (filas != 1)
            throw new ConflictDomainException("Estimado usuario, no fue posible actualizar el dinero en caja.");

        return vista;
    }

    /// <summary>
    /// Lleva los cambios de dinero de la operación a la caja: los del día de la sesión abierta se suman
    /// a monto_auxiliar; los de días anteriores solo si se pidió reconstruir (desde la fecha más antigua,
    /// lo que ya incluye los del día). Si no, se devuelven como fechas pendientes de reconstrucción.
    /// </summary>
    public static async Task<CajaAfectadaDto> AplicarCambiosCajaAsync(
        LegacyDataDbContext db, string codigoEmpresa, IReadOnlyCollection<CambioCaja> cambios, bool reconstruir,
        ContextoSoporte ctx, List<BitacoraRegistradaDto> bitacoras, CancellationToken ct)
    {
        var caja = await ResolverCajaAsync(db, codigoEmpresa, ct);
        var montoAnterior = await MontoCajaAsync(db, caja.CodigoCaja, ct);
        var abierta = await SesionAbiertaAsync(db, caja.CodigoCaja, ct);

        // Un movimiento sin fecha válida (legacy) no se puede ubicar en la historia de la caja.
        var conEfecto = cambios.Where(c => c.Delta != 0m && c.Fecha >= FechaMinimaSql).ToList();
        var pasados = conEfecto.Where(c => abierta is null || c.Fecha.Date < abierta.Value).ToList();
        var actuales = conEfecto.Where(c => abierta is not null && c.Fecha.Date >= abierta.Value).ToList();

        if (reconstruir && pasados.Count > 0)
        {
            var desde = pasados.Min(c => c.Fecha.Date);
            var vista = await AplicarReconstruccionAsync(db, codigoEmpresa, desde, ct);
            bitacoras.Add(await RegistrarBitacoraAsync(db, caja.CodigoCaja, CodigosBitacora.ReconstruccionCaja, null, null,
                ReglasSoporte.TextoReconstruccion(desde, vista.Sesiones.Count, vista.MontoCajaActual, vista.MontoCajaNuevo), ctx, ct));
            return new CajaAfectadaDto(caja.CodigoCaja, montoAnterior, vista.MontoCajaNuevo, desde, []);
        }

        var delta = actuales.Sum(c => c.Delta);
        if (delta != 0m)
            await OperacionesCajaLegacy.ActualizarCajaEmpresaAsync(db, caja.CodigoCaja, delta, ct);

        var pendientes = pasados.Select(c => c.Fecha.Date).Distinct().OrderBy(f => f).ToList();
        return new CajaAfectadaDto(caja.CodigoCaja, montoAnterior, (montoAnterior ?? 0m) + delta, null, pendientes);
    }
}
