using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Application.Consultas;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>
/// Consultas diarias y Control de Caja del SADE. Reemplazan a sp_Consulta_de_*_Diarios y
/// sp_Movimiento_de_*_Diarios leyendo las mismas tablas: CONTRATOS / HISTORIAL_CONTRATOS,
/// PAGOS / HISTORIAL_PAGOS, COPIA_RECIBO / H_COPIAS_RECIBO y MOVIMIENTO_CAJA.
/// </summary>
public sealed class ConsultasReadService : IConsultasReadService
{
    private const string StatusRetirado = "RC";
    private const string StatusAnulado = "AC";
    private const string TransferenciaRecibida = "T+";
    private const string TransferenciaEnviada = "T-";

    /// <summary>
    /// Líneas del Control de Caja en el orden del VB6. Signo: -1 sale de caja, 1 entra, 0 no la mueve
    /// (la anulación ya borra el movimiento EN/EA del contrato, así que solo se informa).
    /// </summary>
    private static readonly (string Seccion, string Codigo, string Descripcion, int Signo)[] LineasCaja =
    [
        ("Contratos", "EN", "Nuevos", -1),
        ("Contratos", "EA", "Activos (Existentes)", -1),
        ("Abonos", "AI", "Interés en Abono", 1),
        ("Abonos", "AP", "Capital en Abono", 1),
        ("Retiros", "IR", "Interés en Retiro", 1),
        ("Retiros", "MR", "Capital en Retiro", 1),
        ("Transacciones Varias", "AC", "Anulaciones de contratos", 0),
        ("Transacciones Varias", "CR", "Copias de recibo", 1),
        ("Transacciones Varias", "DD", "Depósito de dinero", 1),
        ("Transacciones Varias", "RD", "Retiro de dinero", -1),
        // Solo con caja por usuario (TRANSFERENCIA_DINERO, tipo 1 recibe y tipo 2 entrega).
        ("Transacciones Varias", TransferenciaRecibida, "Transferencias recibidas", 1),
        ("Transacciones Varias", TransferenciaEnviada, "Transferencias enviadas", -1),
        // Filas que el VB6 muestra; el sistema nuevo aún no registra estas anulaciones (quedan vacías).
        ("Pagos Anulados", "PAI", "Interés Anulado", 0),
        ("Pagos Anulados", "PAP", "Capital Anulado", 0),
        ("Retiros Anulados", "RAI", "Retiros - Interés Anulado", 0),
        ("Retiros Anulados", "RAP", "Retiros - Capital Anulado", 0),
        ("Copias Anuladas", "CRA", "Copias de recibo anuladas", 0),
    ];

    private readonly LegacyDataDbContext _db;

    public ConsultasReadService(LegacyDataDbContext db)
    {
        _db = db;
    }

    public async Task<ConsultaDiariaDto> GetConsultaDiariaAsync(
        TipoConsultaDiaria tipo, string codigoEmpresa, DateTime fecha, CancellationToken cancellationToken)
    {
        var empresa = codigoEmpresa.Trim();
        var desde = fecha.Date;
        var hasta = desde.AddDays(1);

        var filas = tipo switch
        {
            TipoConsultaDiaria.Contratos => await ContratosAsync(empresa, desde, hasta, cancellationToken),
            TipoConsultaDiaria.Abonos => await AbonosAsync(empresa, desde, hasta, cancellationToken),
            TipoConsultaDiaria.Retiros => await RetirosAsync(empresa, desde, hasta, cancellationToken),
            TipoConsultaDiaria.Copias => await CopiasAsync(empresa, desde, hasta, cancellationToken),
            TipoConsultaDiaria.Anulaciones => await AnulacionesAsync(empresa, desde, hasta, cancellationToken),
            _ => [],
        };

        filas = await CompletarNombresAsync(filas, cancellationToken);
        filas = filas.OrderBy(f => f.Efectuado).ThenBy(f => f.NumeroContrato).ToList();

        var interes = filas.Sum(f => f.PagoInteres);
        var capital = filas.Sum(f => f.PagoCapital);
        var montoTotal = tipo switch
        {
            TipoConsultaDiaria.Contratos => filas.Sum(f => f.MontoPrestado),
            TipoConsultaDiaria.Abonos or TipoConsultaDiaria.Retiros => interes + capital,
            _ => filas.Sum(f => f.Monto),
        };

        return new ConsultaDiariaDto(tipo, empresa, desde, filas.Count, interes, capital, montoTotal, filas);
    }

    public async Task<ControlCajaDto> GetControlCajaAsync(
        string codigoEmpresa, DateTime fecha, string? usuario, CancellationToken cancellationToken)
    {
        var empresa = codigoEmpresa.Trim();
        var desde = fecha.Date;
        var hasta = desde.AddDays(1);
        var filtroUsuario = string.IsNullOrWhiteSpace(usuario) ? null : usuario.Trim();

        var nombreEmpresa = await _db.Empresas.AsNoTracking()
            .Where(x => x.CodigoEmpresa == empresa)
            .Select(x => x.NombreEmpresa)
            .FirstOrDefaultAsync(cancellationToken);

        // Caja inicial de la sesión abierta ese día (INICIO_CIERRE_SESION.valor_inicial_caja).
        var sesion = await _db.SesionesEmpresa.AsNoTracking()
            .Where(x => x.CodigoEmpresa == empresa && x.FechaApertura >= desde && x.FechaApertura < hasta)
            .OrderBy(x => x.FechaApertura)
            .Select(x => new { x.ValorInicialCaja })
            .FirstOrDefaultAsync(cancellationToken);

        var movimientosDia = await _db.MovimientosCaja.AsNoTracking()
            .Where(x => x.CodigoEmpresa == empresa && x.FechaTransaccion >= desde && x.FechaTransaccion < hasta)
            .Select(x => new
            {
                x.NumeroMovimiento,
                x.CodigoTransaccion,
                x.CodigoGrupo,
                x.NumeroContrato,
                x.MontoTransaccion,
                x.HoraTransaccion,
                x.UsuarioResponsable,
                x.MotivoTransaccion,
            })
            .ToListAsync(cancellationToken);

        var usuarios = movimientosDia
            .Select(x => x.UsuarioResponsable?.Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToList();

        var movimientos = movimientosDia
            .Where(x => filtroUsuario is null
                || string.Equals(x.UsuarioResponsable?.Trim(), filtroUsuario, StringComparison.OrdinalIgnoreCase))
            .Select(x => new ControlCajaMovimientoDto(
                x.NumeroMovimiento,
                x.CodigoTransaccion.Trim(),
                x.CodigoGrupo,
                x.NumeroContrato?.Trim(),
                x.MontoTransaccion ?? 0m,
                x.HoraTransaccion,
                x.UsuarioResponsable?.Trim(),
                x.MotivoTransaccion?.Trim()))
            .ToList();

        // Caja por usuario (VB6 "Movimiento de Caja por Usuarios"): si el usuario abrió su propia caja
        // ese día, se usa su caja inicial y se suman sus transferencias. Si no, la de la empresa.
        var cajaUsuario = filtroUsuario is null
            ? null
            : await CajaInicialUsuarioAsync(empresa, filtroUsuario, desde, hasta, cancellationToken);
        if (cajaUsuario is not null)
        {
            movimientos.AddRange(await TransferenciasUsuarioAsync(empresa, filtroUsuario!, desde, cancellationToken));
        }

        movimientos = movimientos.OrderBy(x => x.Hora).ThenBy(x => x.NumeroMovimiento).ToList();

        var conTransferencias = cajaUsuario is not null;
        var lineas = CalcularLineas(movimientos, conTransferencias);
        var valorInicial = cajaUsuario ?? sesion?.ValorInicialCaja ?? 0m;
        var valorFinal = valorInicial + lineas.Sum(l => l.Signo * l.Monto);

        // Arqueos del día: cada uno cierra un tramo; el último tramo llega hasta el fin del día.
        var arqueos = await ArqueosAsync(empresa, desde, cancellationToken);
        var tramos = new List<ControlCajaTramoDto>();
        if (arqueos.Count > 0)
        {
            var inicioTramo = TimeSpan.Zero;
            var cajaTramo = valorInicial;
            foreach (var fin in arqueos.Cast<TimeSpan?>().Append(null))
            {
                var inicio = inicioTramo;
                var del = movimientos
                    .Where(m =>
                    {
                        var hora = m.Hora?.TimeOfDay ?? TimeSpan.Zero;
                        return hora >= inicio && (fin is null || hora <= fin.Value);
                    })
                    .ToList();
                var lineasTramo = CalcularLineas(del, conTransferencias);
                var finalTramo = cajaTramo + lineasTramo.Sum(l => l.Signo * l.Monto);
                tramos.Add(new ControlCajaTramoDto(inicio, fin, cajaTramo, finalTramo, lineasTramo));
                cajaTramo = finalTramo;
                if (fin is not null) inicioTramo = fin.Value.Add(TimeSpan.FromSeconds(1));
            }
        }

        return new ControlCajaDto(
            empresa, nombreEmpresa?.Trim(), desde, filtroUsuario, sesion is not null,
            valorInicial, valorFinal, lineas, movimientos, usuarios)
        {
            Tramos = tramos,
            CajaInicialDelUsuario = cajaUsuario is not null,
        };
    }

    /// <summary>Caja inicial del usuario en la fecha (SESIONES_USUARIOS); null si no abrió caja propia.</summary>
    private async Task<decimal?> CajaInicialUsuarioAsync(
        string empresa, string usuario, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var valores = await _db.Database.SqlQuery<decimal?>($"""
            SELECT CAST(valor_inicial_caja AS decimal(18, 2)) AS Value
            FROM SESIONES_USUARIOS
            WHERE codigo_empresa = {empresa} AND RTRIM(nombre_usuario) = {usuario}
              AND fecha_apertura >= {desde} AND fecha_apertura < {hasta}
            """).ToListAsync(cancellationToken);
        return valores.Count == 0 ? null : valores.Min() ?? 0m;
    }

    /// <summary>
    /// Transferencias de dinero del usuario en la fecha, de la empresa y de las que cuadran caja con ella
    /// (sp_Movimiento_de_Transferencias_Positivas/Negativas del VB6).
    /// </summary>
    private async Task<List<ControlCajaMovimientoDto>> TransferenciasUsuarioAsync(
        string empresa, string usuario, DateTime fecha, CancellationToken cancellationToken)
    {
        var filas = await _db.Database.SqlQuery<TransferenciaFila>($"""
            SELECT RTRIM(td.tipo_transaccion) AS Tipo, CAST(ISNULL(td.monto_transferido, 0) AS decimal(18, 2)) AS Monto,
                   td.hora_transaccion AS Hora, RTRIM(td.descripcion) AS Descripcion
            FROM TRANSFERENCIA_DINERO td
            JOIN EMPRESA e ON e.codigo_empresa = td.codigo_empresa
            WHERE CAST(e.cod_empresa_caja AS varchar(10)) = {empresa} AND td.fecha_apertura = {fecha.Date}
              AND RTRIM(td.usuario_transferencia) = {usuario} AND td.tipo_transaccion IN ('1', '2')
            """).ToListAsync(cancellationToken);

        return filas
            .Select(f => new ControlCajaMovimientoDto(
                0,
                f.Tipo == "1" ? TransferenciaRecibida : TransferenciaEnviada,
                null,
                null,
                f.Monto,
                f.Hora,
                usuario,
                f.Descripcion))
            .ToList();
    }

    private sealed class TransferenciaFila
    {
        public string Tipo { get; set; } = string.Empty;
        public decimal Monto { get; set; }
        public DateTime? Hora { get; set; }
        public string? Descripcion { get; set; }
    }

    /// <summary>Totales por línea del resumen (orden y signo del VB6) sobre un conjunto de movimientos.</summary>
    /// <param name="conTransferencias">Las líneas de transferencias solo van con caja por usuario.</param>
    private static List<ControlCajaLineaDto> CalcularLineas(
        IReadOnlyCollection<ControlCajaMovimientoDto> movimientos, bool conTransferencias)
    {
        var lineas = LineasCaja
            .Where(l => conTransferencias || (l.Codigo != TransferenciaRecibida && l.Codigo != TransferenciaEnviada))
            .Select(l =>
            {
                var del = movimientos.Where(m => m.CodigoTransaccion == l.Codigo).ToList();
                return new ControlCajaLineaDto(l.Seccion, l.Codigo, l.Descripcion, del.Count, del.Sum(m => m.Monto), l.Signo);
            })
            .ToList();

        // Códigos que el VB6 no muestra en su resumen: se listan aparte para que la caja cuadre.
        var conocidos = LineasCaja.Select(l => l.Codigo).ToHashSet();
        lineas.AddRange(movimientos
            .Where(m => !conocidos.Contains(m.CodigoTransaccion))
            .GroupBy(m => m.CodigoTransaccion)
            .Select(g => new ControlCajaLineaDto(
                "Otros", g.Key, $"Movimiento {g.Key}", g.Count(), g.Sum(m => m.Monto), 1)));
        return lineas;
    }

    /// <summary>Horas de los arqueos de caja de la fecha (ARQUEO_CAJA, la misma consulta del VB6).</summary>
    private async Task<List<TimeSpan>> ArqueosAsync(string empresa, DateTime fecha, CancellationToken cancellationToken)
    {
        try
        {
            var horas = await _db.Database.SqlQuery<TimeSpan?>($"""
                SELECT TRY_CAST(hora_arqueo AS time(0)) AS Value
                FROM ARQUEO_CAJA
                WHERE codigo_empresa = {empresa} AND CAST(fecha_arqueo AS date) = {fecha.Date}
                """).ToListAsync(cancellationToken);
            return horas.Where(h => h is not null).Select(h => h!.Value).Distinct().Order().ToList();
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            // Base sin la tabla de arqueos: el día se muestra completo.
            return [];
        }
    }

    private async Task<List<ConsultaDiariaFilaDto>> ContratosAsync(
        string empresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var filas = await _db.Database.SqlQuery<ContratoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, codigo_grupo AS CodigoGrupo,
                   RTRIM(numero_contrato) AS NumeroContrato, RTRIM(id_cliente) AS Cedula,
                   fecha_creacion AS Fecha, hora_transaccion AS Hora,
                   CAST(ISNULL(capital_prestado, 0) AS decimal(18, 2)) AS MontoPrestado,
                   CAST(ISNULL(saldo_capital, 0) AS decimal(18, 2)) AS SaldoCapital,
                   CAST(ISNULL(interes, 0) AS decimal(18, 2)) AS TasaInteres,
                   CAST(ISNULL(interes_mensual, 0) AS decimal(18, 2)) AS Mensualidad,
                   CAST(ISNULL(saldo_actual, 0) AS decimal(18, 2)) AS SaldoTotal,
                   CAST(ISNULL(plazo_pago, 0) AS int) AS Plazo, fecha_vencimiento AS Vence,
                   RTRIM(usuario_responsable) AS Usuario
            FROM CONTRATOS
            WHERE codigo_empresa = {empresa} AND fecha_creacion >= {desde} AND fecha_creacion < {hasta}
            UNION ALL
            SELECT RTRIM(codigo_empresa), codigo_grupo, RTRIM(numero_contrato), RTRIM(id_cliente),
                   fecha_creacion, hora_creacion,
                   CAST(ISNULL(capital_prestado, 0) AS decimal(18, 2)),
                   CAST(ISNULL(saldo_capital, 0) AS decimal(18, 2)),
                   CAST(ISNULL(tasa_interes, 0) AS decimal(18, 2)),
                   CAST(ISNULL(interes_mensual, 0) AS decimal(18, 2)),
                   CAST(ISNULL(saldo, 0) AS decimal(18, 2)),
                   CAST(ISNULL(plazo_pago, 0) AS int), fecha_vencimiento,
                   RTRIM(usuario_creacion)
            FROM HISTORIAL_CONTRATOS
            WHERE codigo_empresa = {empresa} AND status_historial <> {StatusAnulado}
              AND fecha_creacion >= {desde} AND fecha_creacion < {hasta}
            """).ToListAsync(cancellationToken);

        return filas
            .Select(f => Fila(f.CodigoEmpresa, f.CodigoGrupo, f.NumeroContrato, f.Cedula, Unir(f.Fecha, f.Hora)) with
            {
                MontoPrestado = f.MontoPrestado,
                SaldoCapital = f.SaldoCapital,
                TasaInteres = f.TasaInteres,
                Mensualidad = f.Mensualidad,
                SaldoTotal = f.SaldoTotal,
                Plazo = f.Plazo,
                Vence = f.Vence,
                Monto = f.MontoPrestado,
                Usuario = f.Usuario,
            })
            .ToList();
    }

    private async Task<List<ConsultaDiariaFilaDto>> AbonosAsync(
        string empresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var filas = await _db.Database.SqlQuery<PagoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, codigo_grupo AS CodigoGrupo,
                   RTRIM(numero_contrato) AS NumeroContrato, fecha_pago AS Fecha, hora_transaccion AS Hora,
                   CAST(ISNULL(cantidad_pagos, 0) AS int) AS NumeroPagos,
                   CAST(ISNULL(pago_interes, 0) AS decimal(18, 2)) AS PagoInteres,
                   CAST(ISNULL(pago_capital, 0) AS decimal(18, 2)) AS PagoCapital,
                   ultima_fecha_pago AS PagadoHasta, RTRIM(usuario_responsable) AS Usuario
            FROM PAGOS
            WHERE codigo_empresa = {empresa} AND fecha_pago >= {desde} AND fecha_pago < {hasta}
            UNION ALL
            SELECT RTRIM(codigo_empresa), codigo_grupo, RTRIM(numero_contrato), fecha_pago, hora_transaccion,
                   CAST(ISNULL(cantidad_pagos, 0) AS int),
                   CAST(ISNULL(pago_interes, 0) AS decimal(18, 2)),
                   CAST(ISNULL(pago_capital, 0) AS decimal(18, 2)),
                   ultima_fecha_pago, RTRIM(usuario_responsable)
            FROM HISTORIAL_PAGOS
            WHERE codigo_empresa = {empresa} AND fecha_pago >= {desde} AND fecha_pago < {hasta}
            """).ToListAsync(cancellationToken);

        return filas
            .Select(f => Fila(f.CodigoEmpresa, f.CodigoGrupo, f.NumeroContrato, null, Unir(f.Fecha, f.Hora)) with
            {
                NumeroPagos = f.NumeroPagos,
                PagoInteres = f.PagoInteres,
                PagoCapital = f.PagoCapital,
                PagadoHasta = f.PagadoHasta,
                Monto = f.PagoInteres + f.PagoCapital,
                Usuario = f.Usuario,
            })
            .ToList();
    }

    private async Task<List<ConsultaDiariaFilaDto>> RetirosAsync(
        string empresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        // El retiro deja el contrato en HISTORIAL_CONTRATOS (RC) y su cobro en MOVIMIENTO_CAJA (IR y MR).
        var filas = await _db.Database.SqlQuery<RetiroFila>($"""
            SELECT RTRIM(h.codigo_empresa) AS CodigoEmpresa, h.codigo_grupo AS CodigoGrupo,
                   RTRIM(h.numero_contrato) AS NumeroContrato, RTRIM(h.id_cliente) AS Cedula,
                   h.fecha_ingreso AS Fecha, h.hora_ingreso AS Hora,
                   CAST(ISNULL(h.capital_prestado, 0) AS decimal(18, 2)) AS MontoPrestado,
                   CAST(ISNULL((SELECT SUM(m.monto_transaccion) FROM MOVIMIENTO_CAJA m
                        WHERE m.codigo_empresa = h.codigo_empresa AND m.codigo_grupo = h.codigo_grupo
                          AND m.numero_contrato = h.numero_contrato AND m.codigo_transaccion = 'IR'
                          AND m.fecha_transaccion >= {desde} AND m.fecha_transaccion < {hasta}), 0) AS decimal(18, 2)) AS PagoInteres,
                   CAST(ISNULL((SELECT SUM(m.monto_transaccion) FROM MOVIMIENTO_CAJA m
                        WHERE m.codigo_empresa = h.codigo_empresa AND m.codigo_grupo = h.codigo_grupo
                          AND m.numero_contrato = h.numero_contrato AND m.codigo_transaccion = 'MR'
                          AND m.fecha_transaccion >= {desde} AND m.fecha_transaccion < {hasta}), 0) AS decimal(18, 2)) AS PagoCapital,
                   RTRIM(h.usuario_responsable) AS Usuario
            FROM HISTORIAL_CONTRATOS h
            WHERE h.codigo_empresa = {empresa} AND h.status_historial = {StatusRetirado}
              AND h.fecha_ingreso >= {desde} AND h.fecha_ingreso < {hasta}
            """).ToListAsync(cancellationToken);

        return filas
            .Select(f => Fila(f.CodigoEmpresa, f.CodigoGrupo, f.NumeroContrato, f.Cedula, Unir(f.Fecha, f.Hora)) with
            {
                MontoPrestado = f.MontoPrestado,
                PagoInteres = f.PagoInteres,
                PagoCapital = f.PagoCapital,
                Monto = f.PagoInteres + f.PagoCapital,
                Usuario = f.Usuario,
            })
            .ToList();
    }

    private async Task<List<ConsultaDiariaFilaDto>> CopiasAsync(
        string empresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var filas = await _db.Database.SqlQuery<MontoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, codigo_grupo AS CodigoGrupo,
                   RTRIM(numero_contrato) AS NumeroContrato, RTRIM(id_cliente) AS Cedula,
                   fecha AS Fecha, hora AS Hora, CAST(ISNULL(capital, 0) AS decimal(18, 2)) AS Monto,
                   RTRIM(usuario_responsable) AS Usuario
            FROM COPIA_RECIBO
            WHERE codigo_empresa = {empresa} AND fecha >= {desde} AND fecha < {hasta}
            UNION ALL
            SELECT RTRIM(codigo_empresa), codigo_grupo, RTRIM(numero_contrato), RTRIM(id_cliente),
                   fecha_copia, hora_copia, CAST(ISNULL(capital, 0) AS decimal(18, 2)), RTRIM(usuario_responsable)
            FROM H_COPIAS_RECIBO
            WHERE codigo_empresa = {empresa} AND fecha_copia >= {desde} AND fecha_copia < {hasta}
            """).ToListAsync(cancellationToken);

        return filas.Select(MontoAFila).ToList();
    }

    private async Task<List<ConsultaDiariaFilaDto>> AnulacionesAsync(
        string empresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken)
    {
        var filas = await _db.Database.SqlQuery<MontoFila>($"""
            SELECT RTRIM(codigo_empresa) AS CodigoEmpresa, codigo_grupo AS CodigoGrupo,
                   RTRIM(numero_contrato) AS NumeroContrato, RTRIM(id_cliente) AS Cedula,
                   fecha_ingreso AS Fecha, hora_ingreso AS Hora,
                   CAST(ISNULL(capital_prestado, 0) AS decimal(18, 2)) AS Monto,
                   RTRIM(usuario_responsable) AS Usuario
            FROM HISTORIAL_CONTRATOS
            WHERE codigo_empresa = {empresa} AND status_historial = {StatusAnulado}
              AND fecha_ingreso >= {desde} AND fecha_ingreso < {hasta}
            """).ToListAsync(cancellationToken);

        return filas.Select(MontoAFila).ToList();
    }

    /// <summary>Agrega nombre de empresa, abreviatura del grupo y nombre del cliente.</summary>
    private async Task<List<ConsultaDiariaFilaDto>> CompletarNombresAsync(
        List<ConsultaDiariaFilaDto> filas, CancellationToken cancellationToken)
    {
        if (filas.Count == 0) return filas;

        var empresas = filas.Select(f => f.CodigoEmpresa).Distinct().ToList();
        var nombresEmpresa = (await _db.Empresas.AsNoTracking()
                .Where(x => empresas.Contains(x.CodigoEmpresa))
                .Select(x => new { x.CodigoEmpresa, x.NombreEmpresa })
                .ToListAsync(cancellationToken))
            .ToDictionary(x => x.CodigoEmpresa.Trim(), x => x.NombreEmpresa?.Trim());

        var grupos = (await _db.Grupos.AsNoTracking()
                .Where(x => empresas.Contains(x.CodigoEmpresa))
                .Select(x => new { x.CodigoEmpresa, x.CodigoGrupo, x.AbreviaturaGrupo })
                .ToListAsync(cancellationToken))
            .GroupBy(x => (x.CodigoEmpresa.Trim(), x.CodigoGrupo))
            .ToDictionary(g => g.Key, g => g.First().AbreviaturaGrupo?.Trim());

        var cedulas = filas.Where(f => !string.IsNullOrEmpty(f.Cedula)).Select(f => f.Cedula!).Distinct().ToList();
        var clientes = cedulas.Count == 0
            ? new Dictionary<string, string>()
            : (await _db.Clientes.AsNoTracking()
                    .Where(x => cedulas.Contains(x.IdCliente))
                    .Select(x => new { x.IdCliente, x.Nombre, x.Apellido })
                    .ToListAsync(cancellationToken))
                .GroupBy(x => x.IdCliente.Trim())
                .ToDictionary(
                    g => g.Key,
                    g => $"{g.First().Nombre?.Trim()} {g.First().Apellido?.Trim()}".Trim());

        return filas
            .Select(f => f with
            {
                NombreEmpresa = nombresEmpresa.GetValueOrDefault(f.CodigoEmpresa),
                Grupo = grupos.GetValueOrDefault((f.CodigoEmpresa, f.CodigoGrupo)),
                NombreCliente = f.Cedula is null ? null : clientes.GetValueOrDefault(f.Cedula),
            })
            .ToList();
    }

    private static ConsultaDiariaFilaDto Fila(
        string codigoEmpresa, int codigoGrupo, string numeroContrato, string? cedula, DateTime? efectuado) =>
        new(codigoEmpresa, null, codigoGrupo, null, numeroContrato, string.IsNullOrEmpty(cedula) ? null : cedula, null,
            efectuado, 0, 0, 0, 0, 0, 0, null, 0, 0, 0, null, 0, null);

    private static ConsultaDiariaFilaDto MontoAFila(MontoFila f) =>
        Fila(f.CodigoEmpresa, f.CodigoGrupo, f.NumeroContrato, f.Cedula, Unir(f.Fecha, f.Hora)) with
        {
            Monto = f.Monto,
            Usuario = f.Usuario,
        };

    /// <summary>El VB6 guarda la hora aparte (sobre 1899-12-30 o 1900-01-01): se une con la fecha.</summary>
    private static DateTime? Unir(DateTime? fecha, DateTime? hora) =>
        fecha is null ? null : hora is null ? fecha : fecha.Value.Date + hora.Value.TimeOfDay;

    private sealed class ContratoFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public int CodigoGrupo { get; set; }
        public string NumeroContrato { get; set; } = string.Empty;
        public string? Cedula { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public decimal MontoPrestado { get; set; }
        public decimal SaldoCapital { get; set; }
        public decimal TasaInteres { get; set; }
        public decimal Mensualidad { get; set; }
        public decimal SaldoTotal { get; set; }
        public int Plazo { get; set; }
        public DateTime? Vence { get; set; }
        public string? Usuario { get; set; }
    }

    private sealed class PagoFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public int CodigoGrupo { get; set; }
        public string NumeroContrato { get; set; } = string.Empty;
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public int NumeroPagos { get; set; }
        public decimal PagoInteres { get; set; }
        public decimal PagoCapital { get; set; }
        public DateTime? PagadoHasta { get; set; }
        public string? Usuario { get; set; }
    }

    private sealed class RetiroFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public int CodigoGrupo { get; set; }
        public string NumeroContrato { get; set; } = string.Empty;
        public string? Cedula { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public decimal MontoPrestado { get; set; }
        public decimal PagoInteres { get; set; }
        public decimal PagoCapital { get; set; }
        public string? Usuario { get; set; }
    }

    private sealed class MontoFila
    {
        public string CodigoEmpresa { get; set; } = string.Empty;
        public int CodigoGrupo { get; set; }
        public string NumeroContrato { get; set; } = string.Empty;
        public string? Cedula { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public decimal Monto { get; set; }
        public string? Usuario { get; set; }
    }
}
