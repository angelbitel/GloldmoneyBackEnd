using GoldmoneyBackend.Application.Soporte.Operaciones;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>
/// Operaciones de soporte sobre la caja (Módulo de Control del VB6): depósitos y retiros de dinero,
/// aperturas de sesión, montos diarios, movimiento del día y reconstrucción; y la consulta de la
/// bitácora de correcciones y de los ajustes de caja.
/// </summary>
public sealed class SoporteCajaRepository : ISoporteCajaRepository
{
    private const int MaximoBitacora = 500;
    private static readonly DateTime FechaMinima = new(1900, 1, 1);
    private static readonly DateTime FechaMaxima = new(2100, 1, 1);

    private readonly LegacyDataDbContext _db;

    public SoporteCajaRepository(LegacyDataDbContext db)
    {
        _db = db;
    }

    // =====================================================================
    // Consultas
    // =====================================================================

    public async Task<IReadOnlyList<MovimientoManualSoporteDto>> GetMovimientosManualesAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken ct)
    {
        var filas = await _db.Database.SqlQuery<MovimientoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento, RTRIM(codigo_transaccion) AS CodigoTransaccion,
                   codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, CAST(ISNULL(monto_transaccion, 0) AS decimal(18, 2)) AS Monto,
                   fecha_transaccion AS Fecha, hora_transaccion AS Hora, RTRIM(motivo_transaccion) AS Motivo, RTRIM(usuario_responsable) AS Usuario
            FROM MOVIMIENTO_CAJA
            WHERE codigo_empresa = {codigoEmpresa} AND codigo_transaccion IN ('DD', 'RD')
              AND fecha_transaccion >= {desde.Date} AND fecha_transaccion < {hasta.Date.AddDays(1)}
            ORDER BY fecha_transaccion, hora_transaccion, numero_movimiento
            """).ToListAsync(ct);

        return filas.Select(f => new MovimientoManualSoporteDto(
            f.CodigoEmpresa, f.NumeroMovimiento, f.CodigoTransaccion, f.Monto, f.Fecha, f.Hora, f.Motivo, f.Usuario)).ToList();
    }

    public async Task<IReadOnlyList<SesionCajaSoporteDto>> GetSesionesAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken ct)
    {
        var caja = await SoporteLegacy.ResolverCajaAsync(_db, codigoEmpresa, ct);
        var sesiones = await _db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == caja.CodigoCaja && x.FechaApertura >= desde.Date && x.FechaApertura < hasta.Date.AddDays(1))
            .OrderBy(x => x.FechaApertura)
            .ToListAsync(ct);

        var resultado = new List<SesionCajaSoporteDto>();
        foreach (var s in sesiones)
            resultado.Add(await ADtoAsync(caja, s, ct));
        return resultado;
    }

    public async Task<SesionCajaSoporteDto?> GetUltimaSesionAsync(string codigoEmpresa, CancellationToken ct)
    {
        var caja = await SoporteLegacy.ResolverCajaAsync(_db, codigoEmpresa, ct);
        var ultima = await UltimaSesionAsync(caja.CodigoCaja, ct);
        return ultima is null ? null : await ADtoAsync(caja, ultima, ct);
    }

    public async Task<MovimientoTemporalResumenDto> GetMovimientoTemporalAsync(string codigoEmpresa, CancellationToken ct)
    {
        var caja = await SoporteLegacy.ResolverCajaAsync(_db, codigoEmpresa, ct);
        var fecha = await SoporteLegacy.SesionAbiertaAsync(_db, caja.CodigoCaja, ct);
        if (fecha is null)
            return new MovimientoTemporalResumenDto(caja.CodigoCaja, null, 0, 0, [], []);

        var enCaja = new List<MovimientoFila>();
        var enTemporal = new List<MovimientoFila>();
        foreach (var empresa in caja.Empresas)
        {
            enCaja.AddRange(await MovimientosDelDiaAsync(empresa, fecha.Value, temporal: false, ct));
            enTemporal.AddRange(await MovimientosDelDiaAsync(empresa, fecha.Value, temporal: true, ct));
        }

        static string Clave(MovimientoFila m) => $"{m.CodigoEmpresa.Trim()}|{m.NumeroMovimiento}|{m.CodigoTransaccion.Trim()}";
        var clavesCaja = enCaja.Select(Clave).ToHashSet();
        var clavesTemporal = enTemporal.Select(Clave).ToHashSet();

        return new MovimientoTemporalResumenDto(
            caja.CodigoCaja, fecha, enCaja.Count, enTemporal.Count,
            enCaja.Where(m => !clavesTemporal.Contains(Clave(m))).Select(m => m.ADto()).ToList(),
            enTemporal.Where(m => !clavesCaja.Contains(Clave(m))).Select(m => m.ADto()).ToList());
    }

    public Task<ReconstruccionCajaDto> PrevisualizarReconstruccionAsync(string codigoEmpresa, DateTime desde, CancellationToken ct) =>
        SoporteLegacy.PrevisualizarReconstruccionAsync(_db, codigoEmpresa, desde, ct);

    private sealed class BitacoraFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int Secuencia { get; set; }
        public int? CodigoGrupo { get; set; }
        public string? NumeroContrato { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public string? Usuario { get; set; }
        public string? Observacion { get; set; }
    }

    public async Task<IReadOnlyList<BitacoraResumenDto>> GetBitacoraAsync(FiltroBitacora filtro, CancellationToken ct)
    {
        var desde = filtro.Desde?.Date ?? FechaMinima;
        var hasta = (filtro.Hasta?.Date ?? FechaMaxima).AddDays(1);
        var status = filtro.Status?.Trim().ToUpperInvariant() ?? string.Empty;
        var contrato = filtro.NumeroContrato?.Trim() ?? string.Empty;
        var empresa = filtro.CodigoEmpresa?.Trim() ?? string.Empty;

        var filas = await _db.Database.SqlQuery<BitacoraFila>($"""
            SELECT TOP ({MaximoBitacora}) RTRIM(codigo_empresa) AS CodigoEmpresa, RTRIM(status) AS Status, secuencia_contrato AS Secuencia,
                   codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, fecha_transaccion AS Fecha,
                   hora_transaccion AS Hora, RTRIM(nombre_usuario) AS Usuario, LEFT(observacion, 300) AS Observacion
            FROM BITACORA_CAMBIO
            WHERE fecha_transaccion >= {desde} AND fecha_transaccion < {hasta}
              AND ({status} = '' OR status = {status})
              AND ({contrato} = '' OR numero_contrato = {contrato})
              AND ({empresa} = '' OR codigo_empresa = {empresa})
            ORDER BY fecha_transaccion DESC, hora_transaccion DESC, secuencia_contrato DESC
            """).ToListAsync(ct);

        return filas.Select(f => new BitacoraResumenDto(
            f.CodigoEmpresa, f.Status, CodigosBitacora.Describir(f.Status), f.Secuencia, f.CodigoGrupo, f.NumeroContrato,
            f.Fecha, f.Hora, f.Usuario, f.Observacion)).ToList();
    }

    private sealed class PrendaBitacoraFila
    {
        public int Secuencia { get; set; }
        public string? Descripcion { get; set; }
        public decimal? Kilates { get; set; }
        public decimal? Peso { get; set; }
    }

    public async Task<BitacoraDetalleDto?> GetBitacoraDetalleAsync(string codigoEmpresa, string status, int secuencia, CancellationToken ct)
    {
        var fila = (await _db.Database.SqlQuery<BitacoraFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, RTRIM(status) AS Status, secuencia_contrato AS Secuencia,
                   codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, fecha_transaccion AS Fecha,
                   hora_transaccion AS Hora, RTRIM(nombre_usuario) AS Usuario, observacion AS Observacion
            FROM BITACORA_CAMBIO
            WHERE codigo_empresa = {codigoEmpresa} AND status = {status} AND secuencia_contrato = {secuencia}
            """).ToListAsync(ct)).FirstOrDefault();
        if (fila is null) return null;

        var prendas = await _db.Database.SqlQuery<PrendaBitacoraFila>($"""
            SELECT secuencia_detalle AS Secuencia, RTRIM(descripcion) AS Descripcion, kilates AS Kilates, peso AS Peso
            FROM DETALLE_BITACORA_CAMBIO
            WHERE codigo_empresa = {codigoEmpresa} AND status = {status} AND secuencia_contrato = {secuencia}
            ORDER BY secuencia_detalle
            """).ToListAsync(ct);

        var nombreEmpresa = await _db.Empresas.AsNoTracking().Where(x => x.CodigoEmpresa == codigoEmpresa)
            .Select(x => x.NombreEmpresa).FirstOrDefaultAsync(ct);

        return new BitacoraDetalleDto(
            fila.CodigoEmpresa, nombreEmpresa?.Trim(), fila.Status, CodigosBitacora.Describir(fila.Status), fila.Secuencia, fila.CodigoGrupo,
            fila.NumeroContrato, fila.Fecha, fila.Hora, fila.Usuario, fila.Observacion,
            prendas.Select(p => new PrendaBitacoraDto(p.Secuencia, p.Descripcion, p.Kilates, p.Peso)).ToList());
    }

    private sealed class AjusteFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public int NumeroMovimiento { get; set; }
        public string CodigoTransaccion { get; set; } = string.Empty;
        public int NumeroAjuste { get; set; }
        public string? TipoAjuste { get; set; }
        public decimal? Monto { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public string? Comentario { get; set; }
        public string? Usuario { get; set; }
    }

    public async Task<IReadOnlyList<AjusteSoporteDto>> GetAjustesAsync(DateTime desde, DateTime hasta, string? codigoEmpresa, CancellationToken ct)
    {
        var empresa = codigoEmpresa?.Trim() ?? string.Empty;
        var filas = await _db.Database.SqlQuery<AjusteFila>($"""
            SELECT TOP ({MaximoBitacora}) RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento,
                   RTRIM(codigo_transaccion) AS CodigoTransaccion, numero_ajuste AS NumeroAjuste, RTRIM(tipo_ajuste) AS TipoAjuste,
                   CAST(monto_ajuste AS decimal(18, 2)) AS Monto, fecha_ajuste AS Fecha, hora_ajuste AS Hora, comentario AS Comentario,
                   RTRIM(usuario_ajuste) AS Usuario
            FROM AJUSTES
            WHERE fecha_ajuste >= {desde.Date} AND fecha_ajuste < {hasta.Date.AddDays(1)}
              AND ({empresa} = '' OR codigo_empresa = {empresa})
            ORDER BY fecha_ajuste DESC, hora_ajuste DESC, numero_ajuste DESC
            """).ToListAsync(ct);

        return filas.Select(f => new AjusteSoporteDto(
            f.CodigoEmpresa, f.NumeroMovimiento, f.CodigoTransaccion, f.NumeroAjuste, f.TipoAjuste, f.Monto, f.Fecha, f.Hora,
            f.Comentario, f.Usuario)).ToList();
    }

    // =====================================================================
    // Operaciones
    // =====================================================================

    /// <summary>Op. 5 — elimina depósitos (DD) y retiros (RD) de dinero, solo de la empresa indicada.</summary>
    public Task<ResultadoSoporteDto> EliminarMovimientosManualesAsync(EliminarMovimientosManualesDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var bitacoras = new List<BitacoraRegistradaDto>();
            var cambios = new List<CambioCaja>();

            foreach (var clave in datos.Movimientos)
            {
                var m = await MovimientoManualAsync(datos.CodigoEmpresa, clave.NumeroMovimiento, clave.Tipo, ct);
                bitacoras.Add(await SoporteLegacy.RegistrarBitacoraAsync(_db, datos.CodigoEmpresa, CodigosBitacora.EliminarMovimientoCaja, null, null,
                    ReglasSoporte.TextoEliminarMovimientoManual(m.CodigoTransaccion, new MovimientoManualBitacora(m.Fecha, m.Monto, m.Motivo, m.Usuario)),
                    ctx, ct));
                await SoporteLegacy.RegistrarAjusteAsync(_db, datos.CodigoEmpresa, m.NumeroMovimiento, m.CodigoTransaccion,
                    SoporteLegacy.AjusteAlEliminar(m), ctx, ct);
                await SoporteLegacy.EliminarMovimientoAsync(_db, m, ct);
                cambios.Add(m.AlEliminar());
            }

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, datos.CodigoEmpresa, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"Se eliminaron {datos.Movimientos.Count} depósito(s)/retiro(s) de caja.", bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 7 — elimina la última apertura de sesión, solo si ese día no tiene movimientos.</summary>
    public Task<ResultadoSoporteDto> EliminarSesionAsync(EliminarSesionDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var caja = await SoporteLegacy.ResolverCajaAsync(_db, datos.CodigoEmpresa, ct);
            var ultima = await UltimaSesionAsync(caja.CodigoCaja, ct)
                ?? throw new NotFoundDomainException("Estimado usuario, la caja no tiene sesiones registradas.");

            if (ultima.FechaApertura.Date != datos.FechaApertura.Date)
                throw new ConflictDomainException(
                    $"Estimado usuario, solo se puede eliminar la última apertura de sesión ({ReglasSoporte.Fecha(ultima.FechaApertura)}).");

            var movimientos = await ContarMovimientosDelDiaAsync(caja, ultima.FechaApertura, ct);
            if (movimientos > 0)
                throw new ConflictDomainException(
                    $"Estimado usuario, la sesión del {ReglasSoporte.Fecha(ultima.FechaApertura)} tiene {movimientos} movimiento(s) de caja; elimínelos antes de eliminar la apertura.");

            var nombre = await _db.Empresas.AsNoTracking().Where(x => x.CodigoEmpresa == caja.CodigoCaja).Select(x => x.NombreEmpresa).FirstOrDefaultAsync(ct);
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, caja.CodigoCaja, CodigosBitacora.EliminarSesion, null, null,
                ReglasSoporte.TextoEliminarSesion(nombre, ASesionBitacora(ultima), ctx.Ahora), ctx, ct);

            var filas = await _db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM INICIO_CIERRE_SESION WHERE codigo_empresa = {caja.CodigoCaja} AND fecha_apertura = {ultima.FechaApertura}
                """, ct);
            if (filas != 1)
                throw new ConflictDomainException("Estimado usuario, no fue posible eliminar la apertura de sesión.");

            return new ResultadoSoporteDto($"La apertura de sesión del {ReglasSoporte.Fecha(ultima.FechaApertura)} fue eliminada.", [b], null);
        }, cancellationToken);

    /// <summary>
    /// Op. 11 — montos inicial y final de las sesiones. Si cambia la última sesión, el dinero en caja
    /// se ajusta por la diferencia (inicial si está abierta, final si está cerrada).
    /// </summary>
    public Task<ResultadoSoporteDto> ModificarSesionesAsync(ModificarSesionesDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var caja = await SoporteLegacy.ResolverCajaAsync(_db, datos.CodigoEmpresa, ct);
            var ultima = await UltimaSesionAsync(caja.CodigoCaja, ct);
            var montoAnterior = await SoporteLegacy.MontoCajaAsync(_db, caja.CodigoCaja, ct);
            var bitacoras = new List<BitacoraRegistradaDto>();
            var delta = 0m;

            foreach (var cambio in datos.Sesiones)
            {
                var s = await _db.SesionesEmpresa.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.CodigoEmpresa == caja.CodigoCaja && x.FechaApertura == cambio.FechaApertura, ct)
                    ?? throw new NotFoundDomainException($"Estimado usuario, no existe la sesión del {ReglasSoporte.Fecha(cambio.FechaApertura)}.");

                var esUltima = ultima is not null && s.FechaApertura == ultima.FechaApertura;
                var abierta = esUltima && s.HoraCierre is null;
                var nuevoFinal = abierta ? s.ValorFinalCaja : cambio.ValorFinal;
                if (!abierta && nuevoFinal is null)
                    throw new DomainValidationException(
                        $"Estimado usuario, indique el monto final de la sesión cerrada del {ReglasSoporte.Fecha(s.FechaApertura)}.");

                if (s.ValorInicialCaja == cambio.ValorInicial && s.ValorFinalCaja == nuevoFinal) continue;

                var original = ASesionBitacora(s);
                bitacoras.Add(await SoporteLegacy.RegistrarBitacoraAsync(_db, caja.CodigoCaja, CodigosBitacora.ModificarMontosCaja, null, null,
                    ReglasSoporte.TextoModificarMontosCaja(original, original with { ValorInicial = cambio.ValorInicial, ValorFinal = nuevoFinal }),
                    ctx, ct));

                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE INICIO_CIERRE_SESION SET valor_inicial_caja = {cambio.ValorInicial}, valor_final_caja = {nuevoFinal}
                    WHERE codigo_empresa = {caja.CodigoCaja} AND fecha_apertura = {s.FechaApertura}
                    """, ct);

                if (esUltima)
                    delta += abierta ? cambio.ValorInicial - (s.ValorInicialCaja ?? 0m) : (nuevoFinal ?? 0m) - (s.ValorFinalCaja ?? 0m);
            }

            if (bitacoras.Count == 0)
                throw new DomainValidationException("Estimado usuario, no hay cambios en los montos de las sesiones.");

            if (delta != 0m)
            {
                await OperacionesCajaLegacy.ActualizarCajaEmpresaAsync(_db, caja.CodigoCaja, delta, ct);
                await SoporteLegacy.RegistrarAjusteAsync(_db, caja.CodigoCaja, 0, CodigosBitacora.ModificarMontosCaja,
                    ReglasSoporte.AjustePorDiferencia(delta, "Monto de la sesión de caja"), ctx, ct);
            }

            var montoNuevo = await SoporteLegacy.MontoCajaAsync(_db, caja.CodigoCaja, ct);
            return new ResultadoSoporteDto($"Se modificaron los montos de {bitacoras.Count} sesión(es) de caja.", bitacoras,
                new CajaAfectadaDto(caja.CodigoCaja, montoAnterior, montoNuevo, null, []));
        }, cancellationToken);

    /// <summary>Op. 12 — fecha, monto y motivo de un depósito o retiro de dinero.</summary>
    public Task<ResultadoSoporteDto> ModificarMovimientoManualAsync(ModificarMovimientoManualDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var m = await MovimientoManualAsync(datos.CodigoEmpresa, datos.NumeroMovimiento, datos.Tipo, ct);
            var nombre = ReglasSoporte.NombreTipoManual(m.CodigoTransaccion);

            if (m.Monto == datos.Monto && m.Fecha?.Date == datos.Fecha.Date && (m.Motivo ?? string.Empty) == datos.Motivo)
                throw new DomainValidationException($"Estimado usuario, no hay cambios en el {nombre.ToLowerInvariant()}.");

            var bitacoras = new List<BitacoraRegistradaDto>
            {
                await SoporteLegacy.RegistrarBitacoraAsync(_db, datos.CodigoEmpresa, CodigosBitacora.ModificarMovimientoCaja, null, null,
                    ReglasSoporte.TextoModificarMovimientoManual(m.CodigoTransaccion,
                        new MovimientoManualBitacora(m.Fecha, m.Monto, m.Motivo, m.Usuario),
                        new MovimientoManualBitacora(datos.Fecha, datos.Monto, datos.Motivo, ctx.UsuarioConectado)), ctx, ct),
            };

            await SoporteLegacy.ModificarMovimientoAsync(_db, m, datos.Fecha, datos.Monto, datos.Motivo, ct);

            var signo = ReglasSoporte.SignoCaja(m.CodigoTransaccion);
            var cambios = new List<CambioCaja>
            {
                new((m.Fecha ?? datos.Fecha).Date, -signo * m.Monto),
                new(datos.Fecha.Date, signo * datos.Monto),
            };
            await SoporteLegacy.RegistrarAjusteAsync(_db, datos.CodigoEmpresa, m.NumeroMovimiento, m.CodigoTransaccion,
                ReglasSoporte.AjustePorDiferencia(signo * (datos.Monto - m.Monto), nombre + " de dinero en caja"), ctx, ct);

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, datos.CodigoEmpresa, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"El {nombre.ToLowerInvariant()} {m.NumeroMovimiento} fue modificado.", bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 15 — copia a MOVIMIENTO_TEMPORAL los movimientos del día de la sesión abierta (empresas de la caja).</summary>
    public Task<ResultadoSoporteDto> ActualizarMovimientoTemporalAsync(ActualizarMovimientoTemporalDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var caja = await SoporteLegacy.ResolverCajaAsync(_db, datos.CodigoEmpresa, ct);
            var fecha = await SoporteLegacy.SesionAbiertaAsync(_db, caja.CodigoCaja, ct)
                ?? throw new DomainValidationException("Estimado usuario, la caja no tiene una sesión abierta.");
            var siguiente = fecha.AddDays(1);

            var copiados = 0;
            foreach (var empresa in caja.Empresas)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM MOVIMIENTO_TEMPORAL
                    WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {fecha} AND fecha_transaccion < {siguiente}
                    """, ct);

                copiados += await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO MOVIMIENTO_TEMPORAL (codigo_empresa, numero_movimiento, codigo_transaccion, codigo_grupo, numero_contrato,
                        monto_transaccion, fecha_transaccion, hora_transaccion, motivo_transaccion, usuario_responsable)
                    SELECT codigo_empresa, numero_movimiento, codigo_transaccion, codigo_grupo, numero_contrato,
                        monto_transaccion, fecha_transaccion, hora_transaccion, motivo_transaccion, usuario_responsable
                    FROM MOVIMIENTO_CAJA
                    WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {fecha} AND fecha_transaccion < {siguiente}
                    """, ct);
            }

            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, caja.CodigoCaja, CodigosBitacora.MovimientoTemporal, null, null,
                ReglasSoporte.TextoMovimientoTemporal(fecha, ctx.Ahora, ctx.UsuarioConectado, copiados), ctx, ct);

            return new ResultadoSoporteDto(
                $"Se actualizó el movimiento del día {ReglasSoporte.Fecha(fecha)}: {copiados} movimiento(s) copiado(s).", [b], null);
        }, cancellationToken);

    /// <summary>Reconstrucción de caja desde una fecha (Reconstruccion_de_Cajas del VB6).</summary>
    public Task<ResultadoSoporteDto> ReconstruirCajaAsync(ReconstruirCajaDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var ctx = datos.Contexto;
            var vista = await SoporteLegacy.AplicarReconstruccionAsync(_db, datos.CodigoEmpresa, datos.Desde, ct);
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, vista.CodigoEmpresaCaja, CodigosBitacora.ReconstruccionCaja, null, null,
                ReglasSoporte.TextoReconstruccion(datos.Desde, vista.Sesiones.Count, vista.MontoCajaActual, vista.MontoCajaNuevo), ctx, ct);

            return new ResultadoSoporteDto(
                $"Se reconstruyó la caja desde el {ReglasSoporte.Fecha(datos.Desde)} ({vista.Sesiones.Count} sesión(es)).", [b],
                new CajaAfectadaDto(vista.CodigoEmpresaCaja, vista.MontoCajaActual, vista.MontoCajaNuevo, datos.Desde, []));
        }, cancellationToken);

    // =====================================================================
    // Ayudantes
    // =====================================================================

    private async Task<MovimientoFila> MovimientoManualAsync(string codigoEmpresa, int numero, string tipo, CancellationToken ct)
    {
        if (tipo is not ("DD" or "RD"))
            throw new DomainValidationException("Estimado usuario, solo se pueden modificar depósitos (DD) y retiros (RD) de dinero.");

        return await SoporteLegacy.MovimientoAsync(_db, codigoEmpresa, numero, tipo, ct)
            ?? throw new NotFoundDomainException(
                $"Estimado usuario, no existe el {ReglasSoporte.NombreTipoManual(tipo).ToLowerInvariant()} {numero} en la empresa {codigoEmpresa}.");
    }

    private Task<Legacy.Entities.IniciarCierreSesionDb?> UltimaSesionAsync(string codigoCaja, CancellationToken ct) =>
        _db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == codigoCaja)
            .OrderByDescending(x => x.FechaApertura)
            .FirstOrDefaultAsync(ct);

    private static SesionBitacora ASesionBitacora(Legacy.Entities.IniciarCierreSesionDb s) =>
        new(s.FechaApertura, s.ValorInicialCaja, s.ValorFinalCaja, s.UsuarioApertura, s.UsuarioCierre, s.HoraCierre);

    private async Task<SesionCajaSoporteDto> ADtoAsync(CajaEmpresa caja, Legacy.Entities.IniciarCierreSesionDb s, CancellationToken ct)
    {
        var ultima = await UltimaSesionAsync(caja.CodigoCaja, ct);
        var nombre = await _db.Empresas.AsNoTracking().Where(x => x.CodigoEmpresa == caja.CodigoCaja).Select(x => x.NombreEmpresa).FirstOrDefaultAsync(ct);
        var abierta = ultima is not null && ultima.FechaApertura == s.FechaApertura && s.HoraCierre is null;
        return new SesionCajaSoporteDto(
            caja.CodigoCaja, nombre?.Trim(), s.FechaApertura, s.ValorInicialCaja, s.ValorFinalCaja, s.UsuarioApertura?.Trim(),
            s.UsuarioCierre?.Trim(), s.HoraCierre, s.StatusSesion, abierta, await ContarMovimientosDelDiaAsync(caja, s.FechaApertura, ct));
    }

    /// <summary>Movimientos de caja y transferencias del día en las empresas de la caja.</summary>
    private async Task<int> ContarMovimientosDelDiaAsync(CajaEmpresa caja, DateTime fecha, CancellationToken ct)
    {
        var dia = fecha.Date;
        var siguiente = dia.AddDays(1);
        var total = 0;
        foreach (var empresa in caja.Empresas)
        {
            total += await _db.Database.SqlQuery<int>($"""
                SELECT (SELECT COUNT(*) FROM MOVIMIENTO_CAJA
                        WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {dia} AND fecha_transaccion < {siguiente})
                     + (CASE WHEN OBJECT_ID('dbo.TRANSFERENCIA_DINERO', 'U') IS NULL THEN 0
                             ELSE (SELECT COUNT(*) FROM TRANSFERENCIA_DINERO WHERE codigo_empresa = {empresa} AND fecha_apertura = {dia}) END) AS Value
                """).SingleAsync(ct);
        }

        return total;
    }

    private Task<List<MovimientoFila>> MovimientosDelDiaAsync(string empresa, DateTime fecha, bool temporal, CancellationToken ct)
    {
        var dia = fecha.Date;
        var siguiente = dia.AddDays(1);
        return temporal
            ? _db.Database.SqlQuery<MovimientoFila>($"""
                SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento, RTRIM(codigo_transaccion) AS CodigoTransaccion,
                       codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, CAST(ISNULL(monto_transaccion, 0) AS decimal(18, 2)) AS Monto,
                       fecha_transaccion AS Fecha, hora_transaccion AS Hora, RTRIM(motivo_transaccion) AS Motivo, RTRIM(usuario_responsable) AS Usuario
                FROM MOVIMIENTO_TEMPORAL
                WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {dia} AND fecha_transaccion < {siguiente}
                """).ToListAsync(ct)
            : _db.Database.SqlQuery<MovimientoFila>($"""
                SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, numero_movimiento AS NumeroMovimiento, RTRIM(codigo_transaccion) AS CodigoTransaccion,
                       codigo_grupo AS CodigoGrupo, RTRIM(numero_contrato) AS NumeroContrato, CAST(ISNULL(monto_transaccion, 0) AS decimal(18, 2)) AS Monto,
                       fecha_transaccion AS Fecha, hora_transaccion AS Hora, RTRIM(motivo_transaccion) AS Motivo, RTRIM(usuario_responsable) AS Usuario
                FROM MOVIMIENTO_CAJA
                WHERE codigo_empresa = {empresa} AND fecha_transaccion >= {dia} AND fecha_transaccion < {siguiente}
                """).ToListAsync(ct);
    }
}
