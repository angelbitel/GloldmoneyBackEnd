using GoldmoneyBackend.Application.Empenios.Transacciones;
using GoldmoneyBackend.Application.Soporte.Operaciones;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy;
using GoldmoneyBackend.Infrastructure.Persistence.Legacy.Entities;
using Microsoft.EntityFrameworkCore;

namespace GoldmoneyBackend.Infrastructure.Persistence.Repositories;

/// <summary>
/// Operaciones del Módulo de Control (VB6) sobre contratos, pagos, retiros, copias, anulaciones,
/// clientes y confiscados. Cada escritura corre en una transacción y deja su bitácora; si mueve
/// dinero, registra el ajuste y lleva el cambio a la caja (ver <see cref="SoporteLegacy.AplicarCambiosCajaAsync"/>).
/// </summary>
public sealed class SoporteOperacionesRepository : ISoporteOperacionesRepository
{
    private const string StatusRetirado = "RC";
    private const string StatusAnulado = "AC";
    private const string StatusPagoHistorial = "AI";
    private const int GrupoPrendario = 1;

    private readonly LegacyDataDbContext _db;

    public SoporteOperacionesRepository(LegacyDataDbContext db)
    {
        _db = db;
    }

    // =====================================================================
    // Consultas
    // =====================================================================

    public async Task<ContratoSoporteDto?> GetContratoAsync(ContratoClave clave, CancellationToken ct)
    {
        var (emp, grp, num) = (clave.CodigoEmpresa, clave.CodigoGrupo, clave.NumeroContrato);
        var c = await _db.Contratos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.CodigoEmpresa == emp && x.CodigoGrupo == grp && x.NumeroContrato == num, ct);
        if (c is null) return null;

        var cab = await CabeceraAsync(emp, grp, ct);
        var reglas = await ReglasAsync(emp, grp, ct);
        var ahora = OperacionesCajaLegacy.AhoraLocal();
        var fechaSistema = await SoporteLegacy.FechaSistemaAsync(_db, emp, ahora, ct);

        return new ContratoSoporteDto(
            c.CodigoEmpresa.Trim(), cab.Empresa, c.CodigoGrupo, cab.Grupo, c.NumeroContrato.Trim(), c.IdCliente.Trim(),
            await NombreClienteAsync(c.IdCliente, ct),
            c.FechaCreacion, c.CapitalPrestado, c.Interes, c.PlazoPago, c.SaldoCapital, c.SaldoActual, c.InteresMensual, c.MontoMaximo,
            c.UltimaFechaPago, c.FechaVencimiento, c.Observacion?.Trim(), c.UsuarioResponsable?.Trim(), c.HoraTransaccion,
            reglas.Reglas, fechaSistema, reglas.DiasGracia,
            (await PrendasAsync(emp, grp, num, OrigenPrendas.Contrato, ct)).Select(p => p.ADto()).ToList(),
            (await PagosAsync(emp, grp, num, ct)).Select(p => p.ADto()).ToList(),
            (await CopiasAsync(emp, grp, num, ct)).Select(x => x.ADto()).ToList(),
            (await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct)).OrderBy(m => m.NumeroMovimiento).Select(m => m.ADto()).ToList());
    }

    public async Task<RetiroSoporteDto?> GetRetiroAsync(ContratoClave clave, CancellationToken ct)
    {
        var (emp, grp, num) = (clave.CodigoEmpresa, clave.CodigoGrupo, clave.NumeroContrato);
        var r = await RetiroAsync(emp, grp, num, ct);
        if (r is null) return null;

        var h = await HistorialAsync(emp, grp, num, StatusRetirado, ct);
        var cab = await CabeceraAsync(emp, grp, ct);

        return new RetiroSoporteDto(
            emp, cab.Empresa, grp, cab.Grupo, num, r.IdCliente.Trim(), await NombreClienteAsync(r.IdCliente, ct),
            r.FechaPago, r.PagoCapital, r.PagoInteres, r.Comentario?.Trim(), r.CedulaRetirante?.Trim(), r.CalidadRecibo?.Trim(),
            r.NombreRetirante?.Trim(), r.UsuarioResponsable?.Trim(), r.SecuenciaRecibo, h?.TasaInteres, h?.CapitalPrestado, h?.FechaCreacion,
            (await PrendasAsync(emp, grp, num, OrigenPrendas.Historial, ct)).Select(p => p.ADto()).ToList(),
            (await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct)).OrderBy(m => m.NumeroMovimiento).Select(m => m.ADto()).ToList());
    }

    public async Task<ContratoAnuladoSoporteDto?> GetAnuladoAsync(ContratoClave clave, CancellationToken ct)
    {
        var (emp, grp, num) = (clave.CodigoEmpresa, clave.CodigoGrupo, clave.NumeroContrato);
        var h = await HistorialAsync(emp, grp, num, StatusAnulado, ct);
        if (h is null) return null;

        var cab = await CabeceraAsync(emp, grp, ct);
        return new ContratoAnuladoSoporteDto(
            emp, cab.Empresa, grp, cab.Grupo, num, h.IdCliente?.Trim(), h.IdCliente is null ? null : await NombreClienteAsync(h.IdCliente, ct),
            h.FechaCreacion, h.CapitalPrestado, h.TasaInteres, h.PlazoPago, h.InteresMensual, h.SaldoCapital, h.Saldo, h.UltimaFechaPago,
            h.FechaVencimiento, h.FechaIngreso, h.UsuarioResponsable?.Trim(), h.UsuarioCreacion?.Trim(), h.HoraCreacion,
            (await PrendasAsync(emp, grp, num, OrigenPrendas.Historial, ct)).Select(p => p.ADto()).ToList(),
            (await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct)).OrderBy(m => m.NumeroMovimiento).Select(m => m.ADto()).ToList());
    }

    public async Task<ClienteResumenSoporteDto?> GetClienteAsync(string idCliente, CancellationToken ct)
    {
        var cliente = await _db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.IdCliente == idCliente, ct);
        if (cliente is null) return null;

        var conteo = await ConteoClienteAsync(idCliente, ct);
        return new ClienteResumenSoporteDto(
            cliente.IdCliente.Trim(), cliente.Nombre?.Trim(), cliente.Apellido?.Trim(), cliente.Telefono?.Trim(),
            conteo.Contratos, conteo.Historial, conteo.Retiros, conteo.Copias, conteo.HCopias, conteo.Confiscados, conteo.Prorrogas);
    }

    // =====================================================================
    // Eliminación
    // =====================================================================

    /// <summary>Op. 1 — elimina el contrato del inventario con sus pagos, copias y movimientos de caja.</summary>
    public Task<ResultadoSoporteDto> EliminarContratoAsync(EliminarContratoDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            var pagos = await PagosAsync(emp, grp, num, ct);
            if (pagos.Count > 0 && !datos.ConfirmarConPagos)
                throw new ConflictDomainException(
                    $"Estimado usuario, el contrato {num} tiene {pagos.Count} pago(s) registrado(s). Confirme que desea eliminarlo junto con sus pagos.");

            var cab = await CabeceraAsync(emp, grp, ct);
            var bitacoras = new List<BitacoraRegistradaDto>();
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.EliminarContrato, grp, num,
                ReglasSoporte.TextoEliminarContrato(cab.Empresa, cab.Grupo, num, ABitacora(c)), ctx, ct);
            await SoporteLegacy.RegistrarDetalleBitacoraAsync(_db, b, grp, num, OrigenPrendas.Contrato, ct);
            bitacoras.Add(b);

            var cambios = await EliminarMovimientosAsync(await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct), ctx, ct);

            // Las FK en cascada eliminan DETALLES_CONTRATOS, PAGOS, COPIA_RECIBO, DESCUENTOS_INTERES y PRORROGA_VENCIMIENTO.
            var eliminados = await _db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM CONTRATOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}", ct);
            if (eliminados != 1)
                throw new ConflictDomainException($"Estimado usuario, no fue posible eliminar el contrato {num}.");

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto(
                $"El contrato {num} fue eliminado del inventario junto con {pagos.Count} pago(s) y {cambios.Count} movimiento(s) de caja.",
                bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 2 — elimina pagos con sus movimientos AI/AP; si eran los últimos, el contrato vuelve al estado anterior.</summary>
    public Task<ResultadoSoporteDto> EliminarPagosAsync(EliminarPagosDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            var pagos = await PagosAsync(emp, grp, num, ct);
            var seleccion = pagos.Where(p => datos.NumerosPago.Contains(p.NumeroPago)).ToList();
            var faltantes = datos.NumerosPago.Except(seleccion.Select(p => p.NumeroPago)).ToList();
            if (faltantes.Count > 0)
                throw new NotFoundDomainException(
                    $"Estimado usuario, el contrato {num} no tiene los pagos: {string.Join(", ", faltantes)}.");

            var movimientos = await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct);
            var usados = new HashSet<int>();
            var bitacoras = new List<BitacoraRegistradaDto>();
            var cambios = new List<CambioCaja>();
            var sinMovimiento = 0;

            foreach (var p in seleccion)
            {
                bitacoras.Add(await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.EliminarPago, grp, num,
                    ReglasSoporte.TextoEliminarPago(num, p.ABitacora()), ctx, ct));

                foreach (var (codigo, monto) in new[] { ("AI", p.PagoInteres ?? 0m), ("AP", p.PagoCapital ?? 0m) })
                {
                    if (monto == 0m) continue;
                    var m = BuscarMovimiento(movimientos, usados, codigo, p.FechaPago, monto, p.HoraTransaccion);
                    if (m is null)
                    {
                        sinMovimiento++;
                        continue;
                    }

                    cambios.AddRange(await EliminarMovimientosAsync([m], ctx, ct));
                }

                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM PAGOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
                      AND numero_pagos = {p.NumeroPago}
                    """, ct);
            }

            var restantes = pagos.Except(seleccion).ToList();
            var eranLosUltimos = restantes.Count == 0 || seleccion.Min(p => p.NumeroPago) > restantes.Max(p => p.NumeroPago);
            var mensaje = $"Se eliminaron {seleccion.Count} pago(s) del contrato {num}.";
            if (datos.RevertirSaldos && eranLosUltimos)
            {
                await RestaurarEstadoContratoAsync(c, restantes.LastOrDefault(), ctx, ct);
                mensaje += " El contrato volvió a la fecha de pago y al saldo anteriores.";
            }
            else if (datos.RevertirSaldos)
            {
                mensaje += " Los saldos del contrato no se modificaron porque los pagos eliminados no eran los últimos.";
            }

            if (sinMovimiento > 0)
                mensaje += $" {sinMovimiento} movimiento(s) de caja del pago no se encontraron.";

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto(mensaje, bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 3 — elimina el retiro y devuelve el contrato al inventario con sus pagos y copias.</summary>
    public Task<ResultadoSoporteDto> EliminarRetiroAsync(EliminarRetiroDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            await ValidarNoActivoAsync(emp, grp, num, ct);

            var r = await RetiroAsync(emp, grp, num, ct)
                ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {num} no tiene un retiro registrado.");
            _ = await HistorialAsync(emp, grp, num, StatusRetirado, ct)
                ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {num} no se encuentra en el historial de retirados.");

            var bitacoras = new List<BitacoraRegistradaDto>();
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.EliminarRetiro, grp, num,
                ReglasSoporte.TextoEliminarRetiro(num, r.ABitacora()), ctx, ct);
            await SoporteLegacy.RegistrarDetalleBitacoraAsync(_db, b, grp, num, OrigenPrendas.Historial, ct);
            bitacoras.Add(b);

            await RestablecerDesdeHistorialAsync(emp, grp, num, StatusRetirado, ct);

            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM RETIROS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}", ct);

            var movimientos = (await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct))
                .Where(m => m.CodigoTransaccion is "MR" or "IR")
                .ToList();
            var cambios = await EliminarMovimientosAsync(movimientos, ctx, ct);

            // El retiro dejó el contrato en cero: vuelve al estado del último pago (o al inicial).
            var contrato = await ContratoBloqueadoAsync(datos.Contrato, ct);
            var pagos = await PagosAsync(emp, grp, num, ct);
            await RestaurarEstadoContratoAsync(contrato, pagos.LastOrDefault(), ctx, ct);

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto(
                $"El retiro del contrato {num} fue eliminado y el contrato volvió al inventario con {pagos.Count} pago(s).", bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 4 — elimina copias de recibo (por número de copia) con su movimiento CR.</summary>
    public Task<ResultadoSoporteDto> EliminarCopiasAsync(EliminarCopiasDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            var copias = await CopiasAsync(emp, grp, num, ct);
            var seleccion = copias.Where(x => datos.NumerosCopia.Contains(x.NumeroCopia)).ToList();
            var faltantes = datos.NumerosCopia.Except(seleccion.Select(x => x.NumeroCopia)).ToList();
            if (faltantes.Count > 0)
                throw new NotFoundDomainException(
                    $"Estimado usuario, el contrato {num} no tiene las copias: {string.Join(", ", faltantes)}.");

            var movimientos = await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct);
            var usados = new HashSet<int>();
            var bitacoras = new List<BitacoraRegistradaDto>();
            var cambios = new List<CambioCaja>();

            foreach (var copia in seleccion)
            {
                bitacoras.Add(await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.EliminarCopia, grp, num,
                    ReglasSoporte.TextoEliminarCopia(num, copia.IdCliente ?? c.IdCliente, ctx.Ahora, copia.Fecha, copia.Monto, copia.UsuarioResponsable),
                    ctx, ct));

                var m = BuscarMovimiento(movimientos, usados, "CR", copia.Fecha, copia.Monto ?? 0m, copia.Hora);
                if (m is not null)
                    cambios.AddRange(await EliminarMovimientosAsync([m], ctx, ct));

                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM COPIA_RECIBO WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
                      AND numero_copia = {copia.NumeroCopia}
                    """, ct);
            }

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"Se eliminaron {seleccion.Count} copia(s) de recibo del contrato {num}.", bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 6 — devuelve al inventario un contrato anulado: recrea su EN y elimina el AC.</summary>
    public Task<ResultadoSoporteDto> RevertirAnulacionAsync(RevertirAnulacionDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            await ValidarNoActivoAsync(emp, grp, num, ct);

            var h = await HistorialAsync(emp, grp, num, StatusAnulado, ct)
                ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {num} no se encuentra entre los contratos anulados.");

            var bitacoras = new List<BitacoraRegistradaDto>();
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.RevertirAnulacion, grp, num,
                ReglasSoporte.TextoRevertirAnulacion(num, new ContratoBitacora(
                    h.IdCliente ?? string.Empty, h.CapitalPrestado, h.TasaInteres, h.PlazoPago, h.InteresMensual, h.UltimaFechaPago,
                    h.SaldoCapital, h.FechaVencimiento, h.FechaCreacion, h.UsuarioCreacion, h.HoraCreacion)), ctx, ct);
            await SoporteLegacy.RegistrarDetalleBitacoraAsync(_db, b, grp, num, OrigenPrendas.Historial, ct);
            bitacoras.Add(b);

            await RestablecerDesdeHistorialAsync(emp, grp, num, StatusAnulado, ct);

            // El movimiento AC no mueve la caja: se elimina sin ajuste.
            foreach (var ac in (await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct)).Where(m => m.CodigoTransaccion == "AC"))
                await SoporteLegacy.EliminarMovimientoAsync(_db, ac, ct);

            // El préstamo vuelve a salir de la caja en la fecha de creación del contrato.
            var capital = h.CapitalPrestado ?? 0m;
            var fecha = (h.FechaCreacion ?? ctx.Ahora).Date;
            var cambios = new List<CambioCaja>();
            if (capital > 0m)
            {
                var numero = await SoporteLegacy.AgregarMovimientoAsync(_db, emp, grp, num, "EN", capital, fecha,
                    h.HoraCreacion ?? ctx.Ahora, OperacionesCajaLegacy.MotivoMovimientoContrato, h.UsuarioCreacion ?? ctx.UsuarioConectado, ct);
                await SoporteLegacy.RegistrarAjusteAsync(_db, emp, numero, "EN", ReglasSoporte.AjusteRevertirAnulacion(capital), ctx, ct);
                cambios.Add(new CambioCaja(fecha, -capital));
            }

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"El contrato anulado {num} volvió al inventario.", bitacoras, caja);
        }, cancellationToken);

    // =====================================================================
    // Modificación
    // =====================================================================

    /// <summary>Op. 8 — generales del contrato y sus prendas; el EN acompaña al capital y a la fecha de creación.</summary>
    public Task<ResultadoSoporteDto> ModificarContratoAsync(ModificarContratoDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            if (!await _db.Clientes.AsNoTracking().AnyAsync(x => x.IdCliente == datos.IdCliente, ct))
                throw new DomainValidationException($"Estimado usuario, la identificación {datos.IdCliente} no está registrada como cliente.");

            if (datos.SaldoCapital > datos.CapitalPrestado)
                throw new DomainValidationException("Estimado usuario, el saldo a capital no puede ser mayor que el capital prestado.");

            if (datos.UltimaFechaPago < datos.FechaCreacion)
                throw new DomainValidationException("Estimado usuario, la última fecha de pago no puede ser anterior a la fecha de creación.");

            var reglas = await ReglasAsync(emp, grp, ct);
            ReglasSoporte.ValidarPrendas(
                datos.Prendas.Select(p => new PrendaValidacion(p.Descripcion, p.Kilates, p.Peso, p.CodigoReloj)).ToList(),
                reglas.Reglas.GrupoPrendario, reglas.Reglas.TrabajarKilates, reglas.Reglas.ExistenciaReloj);

            var fechaSistema = await SoporteLegacy.FechaSistemaAsync(_db, emp, ctx.Ahora, ct);
            var vencimiento = ReglasSoporte.Vencimiento(datos.FechaCreacion, datos.UltimaFechaPago, datos.PlazoPago);
            var (interesMensual, saldoActual) = ReglasSoporte.Saldos(
                datos.FechaCreacion, datos.UltimaFechaPago, datos.SaldoCapital, datos.Interes, fechaSistema, reglas.DiasGracia);

            var modificado = new ContratoBitacora(
                datos.IdCliente, datos.CapitalPrestado, datos.Interes, datos.PlazoPago, interesMensual, datos.UltimaFechaPago,
                datos.SaldoCapital, vencimiento, datos.FechaCreacion, c.UsuarioResponsable, c.HoraTransaccion);

            var bitacoras = new List<BitacoraRegistradaDto>();
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.ModificarContrato, grp, num,
                ReglasSoporte.TextoModificarContrato(num, ABitacora(c), modificado), ctx, ct);
            await SoporteLegacy.RegistrarDetalleBitacoraAsync(_db, b, grp, num, OrigenPrendas.Contrato, ct);
            bitacoras.Add(b);

            // La fecha de creación conserva la hora original (los contratos web la guardan con hora).
            var fechaCreacion = datos.FechaCreacion.Date + (c.FechaCreacion?.TimeOfDay ?? TimeSpan.Zero);
            var ultimaFechaPago = c.UltimaFechaPago is { } u && u.Date == datos.UltimaFechaPago.Date ? u : datos.UltimaFechaPago;
            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE CONTRATOS SET id_cliente = {datos.IdCliente}, fecha_creacion = {fechaCreacion}, capital_prestado = {datos.CapitalPrestado},
                    interes = {datos.Interes}, plazo_pago = {datos.PlazoPago}, saldo_capital = {datos.SaldoCapital},
                    monto_maximo = {datos.MontoMaximo}, ultima_fecha_pago = {ultimaFechaPago}, fecha_vencimiento = {vencimiento},
                    interes_mensual = {interesMensual}, saldo_actual = {saldoActual}
                WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
                """, ct);

            // Si cambió el cliente, sus copias de recibo y prórrogas lo siguen (igual que el cambio de cédula).
            if (!string.Equals(c.IdCliente?.Trim(), datos.IdCliente.Trim(), StringComparison.OrdinalIgnoreCase))
                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE COPIA_RECIBO SET id_cliente = {datos.IdCliente}
                    WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};
                    UPDATE PRORROGA_VENCIMIENTO SET id_cliente = {datos.IdCliente}
                    WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};
                    """, ct);

            await ReemplazarPrendasAsync(emp, grp, num, datos.Prendas, ct);

            // El EN refleja el préstamo: si cambian el capital o la fecha, el movimiento cambia con ellos.
            var cambios = new List<CambioCaja>();
            var mensaje = $"El contrato {num} fue modificado.";
            var capitalAnterior = c.CapitalPrestado ?? 0m;
            var fechaAnterior = c.FechaCreacion?.Date;
            if (capitalAnterior != datos.CapitalPrestado || fechaAnterior != datos.FechaCreacion.Date)
            {
                var movimientos = await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct);
                var en = movimientos.Where(m => m.CodigoTransaccion == "EN").OrderBy(m => m.NumeroMovimiento).FirstOrDefault();
                var adicionales = movimientos.Where(m => m.CodigoTransaccion == "EA").Sum(m => m.Monto);
                var montoEn = datos.CapitalPrestado - adicionales;
                if (en is null)
                {
                    mensaje += " El contrato no tiene movimiento de préstamo (EN) en caja; la caja no se modificó.";
                }
                else if (montoEn <= 0m)
                {
                    throw new DomainValidationException(
                        $"Estimado usuario, el capital no puede ser menor que los aumentos de capital registrados ({ReglasSoporte.Dinero(adicionales)}).");
                }
                else
                {
                    await SoporteLegacy.ModificarMovimientoAsync(_db, en, datos.FechaCreacion, montoEn, null, ct);
                    cambios.Add(new CambioCaja((en.Fecha ?? datos.FechaCreacion).Date, en.Monto));
                    cambios.Add(new CambioCaja(datos.FechaCreacion.Date, -montoEn));
                    await SoporteLegacy.RegistrarAjusteAsync(_db, emp, en.NumeroMovimiento, "EN",
                        ReglasSoporte.AjustePorDiferencia(en.Monto - montoEn, "Contrato en inventario"), ctx, ct);
                }
            }

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto(mensaje, bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 9 — un pago y sus movimientos AI/AP; recalcula el saldo de los pagos siguientes y del contrato.</summary>
    public Task<ResultadoSoporteDto> ModificarPagoAsync(ModificarPagoDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            var pagos = await PagosAsync(emp, grp, num, ct);
            var p = pagos.FirstOrDefault(x => x.NumeroPago == datos.NumeroPago)
                ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {num} no tiene el pago {datos.NumeroPago}.");
            var indice = pagos.IndexOf(p);
            var saldoAntes = indice > 0 ? pagos[indice - 1].SaldoCapital ?? 0m : c.CapitalPrestado ?? 0m;

            if (datos.PagoCapital > saldoAntes)
                throw new DomainValidationException(
                    $"Estimado usuario, el pago a capital no puede superar el saldo a capital antes del pago ({ReglasSoporte.Dinero(saldoAntes)}).");
            if (c.FechaCreacion is { } fc && datos.FechaPago < fc.Date)
                throw new DomainValidationException("Estimado usuario, la fecha de pago no puede ser anterior a la creación del contrato.");

            var nuevoSaldo = saldoAntes - datos.PagoCapital;
            var modificado = new PagoBitacora(datos.FechaPago, datos.CantidadPagos, datos.PagoInteres, datos.PagoCapital, nuevoSaldo,
                p.SaldoInteres, datos.PagadoHasta, p.UsuarioResponsable, p.HoraTransaccion);

            var bitacoras = new List<BitacoraRegistradaDto>
            {
                await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.ModificarPago, grp, num,
                    ReglasSoporte.TextoModificarPago(num, p.ABitacora(), modificado), ctx, ct),
            };

            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE PAGOS SET fecha_pago = {datos.FechaPago}, cantidad_pagos = {datos.CantidadPagos}, pago_interes = {datos.PagoInteres},
                    pago_capital = {datos.PagoCapital}, saldo_capital = {nuevoSaldo}, ultima_fecha_pago = {datos.PagadoHasta}
                WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num} AND numero_pagos = {p.NumeroPago}
                """, ct);

            // Saldo a capital encadenado en los pagos siguientes.
            var saldo = nuevoSaldo;
            foreach (var siguiente in pagos.Skip(indice + 1))
            {
                saldo = Math.Max(0m, saldo - (siguiente.PagoCapital ?? 0m));
                if (saldo != siguiente.SaldoCapital)
                {
                    await _db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE PAGOS SET saldo_capital = {saldo}
                        WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num} AND numero_pagos = {siguiente.NumeroPago}
                        """, ct);
                }
            }

            var movimientos = await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct);
            var usados = new HashSet<int>();
            var cambios = new List<CambioCaja>();
            await SincronizarMovimientoAsync(datos.Contrato, movimientos, usados, "AI", p.FechaPago, p.PagoInteres ?? 0m, p.HoraTransaccion,
                datos.FechaPago, datos.PagoInteres, "Pago", ctx, cambios, ct);
            await SincronizarMovimientoAsync(datos.Contrato, movimientos, usados, "AP", p.FechaPago, p.PagoCapital ?? 0m, p.HoraTransaccion,
                datos.FechaPago, datos.PagoCapital, "Pago", ctx, cambios, ct);

            var actualizados = await PagosAsync(emp, grp, num, ct);
            await RestaurarEstadoContratoAsync(c, actualizados.LastOrDefault(), ctx, ct);

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"El pago {p.NumeroPago} del contrato {num} fue modificado.", bitacoras, caja);
        }, cancellationToken);

    /// <summary>Op. 10 — fecha y montos del retiro, con sus movimientos MR (capital) e IR (interés).</summary>
    public Task<ResultadoSoporteDto> ModificarRetiroAsync(ModificarRetiroDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var r = await RetiroAsync(emp, grp, num, ct)
                ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {num} no tiene un retiro registrado.");

            var modificado = r.ABitacora() with { FechaPago = datos.FechaPago, PagoCapital = datos.PagoCapital, PagoInteres = datos.PagoInteres };
            var bitacoras = new List<BitacoraRegistradaDto>
            {
                await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.ModificarRetiro, grp, num,
                    ReglasSoporte.TextoModificarRetiro(num, r.ABitacora(), modificado), ctx, ct),
            };

            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE RETIROS SET fecha_pago = {datos.FechaPago}, pago_capital = {datos.PagoCapital}, pago_interes = {datos.PagoInteres}
                WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

                UPDATE HISTORIAL_CONTRATOS SET fecha_ingreso = {datos.FechaPago}
                WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num} AND status_historial = {StatusRetirado};
                """, ct);

            var movimientos = await SoporteLegacy.MovimientosContratoAsync(_db, emp, grp, num, ct);
            var usados = new HashSet<int>();
            var cambios = new List<CambioCaja>();
            await SincronizarMovimientoAsync(datos.Contrato, movimientos, usados, "MR", r.FechaPago, r.PagoCapital ?? 0m, null,
                datos.FechaPago, datos.PagoCapital, "Retiro", ctx, cambios, ct);
            await SincronizarMovimientoAsync(datos.Contrato, movimientos, usados, "IR", r.FechaPago, r.PagoInteres ?? 0m, null,
                datos.FechaPago, datos.PagoInteres, "Retiro", ctx, cambios, ct);

            var caja = await SoporteLegacy.AplicarCambiosCajaAsync(_db, emp, cambios, datos.ReconstruirCaja, ctx, bitacoras, ct);
            return new ResultadoSoporteDto($"El retiro del contrato {num} fue modificado.", bitacoras, caja);
        }, cancellationToken);

    /// <summary>
    /// Op. 13 — cambia la identificación del cliente en todas las tablas (sp_Cambiar_Id_Clientes, más
    /// COPIA_RECIBO, PRORROGA_VENCIMIENTO y Cobros). Si la nueva no existe, se crea con los datos del cliente actual.
    /// </summary>
    public Task<ResultadoSoporteDto> CambiarCedulaAsync(CambiarCedulaDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (viejo, nuevo, ctx) = (datos.IdAnterior, datos.IdNuevo, datos.Contexto);
            if (!await _db.Empresas.AsNoTracking().AnyAsync(x => x.CodigoEmpresa == datos.CodigoEmpresa, ct))
                throw new DomainValidationException($"Estimado usuario, la empresa {datos.CodigoEmpresa} no existe.");

            var original = await _db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.IdCliente == viejo, ct)
                ?? throw new NotFoundDomainException($"Estimado usuario, la identificación {viejo} no está registrada como cliente.");
            var destino = await _db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.IdCliente == nuevo, ct);

            if (destino is null)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO CLIENTES (id_cliente, apellido, nombre, telefono, estatus, direccion, comentario,
                        codigo_pais, codigo_provincia, codigo_distrito, codigo_corregimiento)
                    SELECT {nuevo}, apellido, nombre, telefono, estatus, direccion, comentario,
                        codigo_pais, codigo_provincia, codigo_distrito, codigo_corregimiento
                    FROM CLIENTES WHERE id_cliente = {viejo}
                    """, ct);
            }

            var conteo = await ConteoClienteAsync(viejo, ct);
            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE CONTRATOS SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE H_COPIAS_RECIBO SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE H_CONTRATOS_PTJ SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE HISTORIAL_CONTRATOS SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE RETIROS SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE COPIA_RECIBO SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                UPDATE PRORROGA_VENCIMIENTO SET id_cliente = {nuevo} WHERE id_cliente = {viejo};
                IF OBJECT_ID('dbo.Cobros', 'U') IS NOT NULL
                    EXEC sp_executesql N'UPDATE dbo.Cobros SET IdCliente = @nuevo WHERE IdCliente = @viejo',
                        N'@nuevo varchar(14), @viejo varchar(14)', @nuevo = {nuevo}, @viejo = {viejo};
                DELETE FROM CLIENTES WHERE id_cliente = {viejo};
                """, ct);

            var final = destino ?? original;
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, datos.CodigoEmpresa, CodigosBitacora.CambiarCedula, null, null,
                ReglasSoporte.TextoCambiarCedula(
                    new ClienteBitacora(viejo, original.Nombre, original.Apellido),
                    new ClienteBitacora(nuevo, final.Nombre, final.Apellido), ctx.Ahora), ctx, ct);

            var registros = conteo.Contratos + conteo.Historial + conteo.Retiros + conteo.Copias + conteo.HCopias + conteo.Confiscados + conteo.Prorrogas;
            var mensaje = destino is null
                ? $"La identificación {viejo} se cambió por {nuevo} en {registros} registro(s)."
                : $"Los registros de {viejo} ({registros}) se unieron al cliente existente {nuevo}.";
            return new ResultadoSoporteDto(mensaje, [b], null);
        }, cancellationToken);

    /// <summary>Op. 14 — el contrato pasa a H_CONTRATOS_PTJ; los movimientos de caja se conservan (el préstamo sí salió).</summary>
    public Task<ResultadoSoporteDto> ConfiscarContratoAsync(ConfiscarContratoDatos datos, CancellationToken cancellationToken) =>
        OperacionesCajaLegacy.EnTransaccionAsync(_db, async ct =>
        {
            var (emp, grp, num) = (datos.Contrato.CodigoEmpresa, datos.Contrato.CodigoGrupo, datos.Contrato.NumeroContrato);
            var ctx = datos.Contexto;
            var c = await ContratoBloqueadoAsync(datos.Contrato, ct);

            var yaConfiscado = await _db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS Value FROM H_CONTRATOS_PTJ WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
                """).SingleAsync(ct);
            if (yaConfiscado > 0)
                throw new ConflictDomainException($"Estimado usuario, el contrato {num} ya está registrado como confiscado.");

            var cab = await CabeceraAsync(emp, grp, ct);
            var b = await SoporteLegacy.RegistrarBitacoraAsync(_db, emp, CodigosBitacora.Confiscado, grp, num,
                ReglasSoporte.TextoConfiscado(cab.Empresa, cab.Grupo, num, ABitacora(c)), ctx, ct);
            await SoporteLegacy.RegistrarDetalleBitacoraAsync(_db, b, grp, num, OrigenPrendas.Contrato, ct);

            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO H_CONTRATOS_PTJ (codigo_empresa, codigo_grupo, numero_contrato, id_cliente, fecha_creacion, fecha_vencimiento,
                    capital_prestado, saldo, saldo_capital, tasa_interes, plazo_pago, interes_mensual, observacion, ultima_fecha_pago,
                    fecha_ingreso, hora_ingreso)
                SELECT codigo_empresa, codigo_grupo, numero_contrato, id_cliente, fecha_creacion, fecha_vencimiento,
                    capital_prestado, saldo_actual, saldo_capital, interes, plazo_pago, interes_mensual, LEFT(observacion, 60), ultima_fecha_pago,
                    {ctx.Ahora.Date}, {ctx.Ahora}
                FROM CONTRATOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

                INSERT INTO H_DETALLES_PTJ (codigo_empresa, codigo_grupo, numero_contrato, numero_detalle, descripcion,
                    kilates, peso, codigo_reloj, cantidad_producto, codigo_categoria_prenda)
                SELECT codigo_empresa, codigo_grupo, numero_contrato, secuencia_contratos, descripcion,
                    kilates, peso, codigo_reloj, cantidad_producto, codigo_categoria_prenda
                FROM DETALLES_CONTRATOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

                INSERT INTO HISTORIAL_PAGOS (codigo_empresa, numero_pagos, codigo_grupo, numero_contrato, status_h_pagos,
                    fecha_pago, cantidad_pagos, pago_capital, pago_interes, saldo_capital, saldo_interes,
                    ultima_fecha_pago, usuario_responsable, secuencia_recibo, hora_transaccion)
                SELECT codigo_empresa, numero_pagos, codigo_grupo, numero_contrato, {StatusPagoHistorial},
                    fecha_pago, cantidad_pagos, pago_capital, pago_interes, saldo_capital, saldo_interes,
                    ultima_fecha_pago, usuario_responsable, secuencia_recibo, hora_transaccion
                FROM PAGOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

                INSERT INTO H_COPIAS_RECIBO (codigo_empresa, numero_copia, codigo_grupo, numero_contrato, id_cliente,
                    fecha_copia, hora_copia, capital, usuario_responsable, secuencia_recibo)
                SELECT codigo_empresa, numero_copia, codigo_grupo, numero_contrato, id_cliente,
                    fecha, hora, capital, usuario_responsable, secuencia_recibo
                FROM COPIA_RECIBO WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};
                """, ct);

            var eliminados = await _db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM CONTRATOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}", ct);
            if (eliminados != 1)
                throw new ConflictDomainException($"Estimado usuario, no fue posible registrar el contrato {num} como confiscado.");

            return new ResultadoSoporteDto($"El contrato {num} quedó registrado como confiscado por la policía.", [b], null);
        }, cancellationToken);

    // =====================================================================
    // Ayudantes
    // =====================================================================

    private async Task<ContratoDb> ContratoBloqueadoAsync(ContratoClave clave, CancellationToken ct) =>
        await _db.Contratos
            .FromSqlInterpolated($"""
                SELECT * FROM CONTRATOS WITH (UPDLOCK, ROWLOCK)
                WHERE codigo_empresa = {clave.CodigoEmpresa} AND codigo_grupo = {clave.CodigoGrupo} AND numero_contrato = {clave.NumeroContrato}
                """)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundDomainException($"Estimado usuario, el contrato {clave.NumeroContrato} no se encuentra en el inventario.");

    private async Task ValidarNoActivoAsync(string emp, int grp, string num, CancellationToken ct)
    {
        if (await _db.Contratos.AsNoTracking().AnyAsync(x => x.CodigoEmpresa == emp && x.CodigoGrupo == grp && x.NumeroContrato == num, ct))
            throw new ConflictDomainException($"Estimado usuario, el contrato {num} ya se encuentra activo en el inventario.");
    }

    private static ContratoBitacora ABitacora(ContratoDb c) =>
        new(c.IdCliente, c.CapitalPrestado, c.Interes, c.PlazoPago, c.InteresMensual, c.UltimaFechaPago, c.SaldoCapital,
            c.FechaVencimiento, c.FechaCreacion, c.UsuarioResponsable, c.HoraTransaccion);

    private async Task<(string? Empresa, string? Grupo)> CabeceraAsync(string emp, int grp, CancellationToken ct)
    {
        var empresa = await _db.Empresas.AsNoTracking().Where(x => x.CodigoEmpresa == emp).Select(x => x.NombreEmpresa).FirstOrDefaultAsync(ct);
        var grupo = await _db.Grupos.AsNoTracking().Where(x => x.CodigoEmpresa == emp && x.CodigoGrupo == grp)
            .Select(x => x.AbreviaturaGrupo).FirstOrDefaultAsync(ct);
        return (empresa?.Trim(), grupo?.Trim());
    }

    private async Task<(ReglasPrendasDto Reglas, int DiasGracia)> ReglasAsync(string emp, int grp, CancellationToken ct)
    {
        var caracteristica = await _db.Grupos.AsNoTracking().Where(x => x.CodigoEmpresa == emp && x.CodigoGrupo == grp)
            .Select(x => x.CaracteristicaGrupo).FirstOrDefaultAsync(ct);
        var p = await _db.ParametrosEmpresa.AsNoTracking().Where(x => x.CodigoEmpresa == emp)
            .Select(x => new { x.TrabajarKilates, x.ExistenciaReloj, x.DiasGracia }).FirstOrDefaultAsync(ct);
        return (new ReglasPrendasDto(caracteristica == GrupoPrendario, p?.TrabajarKilates == 1m, p?.ExistenciaReloj == 1m),
            (int)(p?.DiasGracia ?? 0m));
    }

    private async Task<string?> NombreClienteAsync(string idCliente, CancellationToken ct)
    {
        var cliente = await _db.Clientes.AsNoTracking().Where(x => x.IdCliente == idCliente)
            .Select(x => new { x.Nombre, x.Apellido }).FirstOrDefaultAsync(ct);
        return cliente is null ? null : $"{cliente.Nombre?.Trim()} {cliente.Apellido?.Trim()}".Trim();
    }

    private Task<HistorialContratoDb?> HistorialAsync(string emp, int grp, string num, string status, CancellationToken ct) =>
        _db.HistorialContratos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.CodigoEmpresa == emp && x.CodigoGrupo == grp && x.NumeroContrato == num && x.StatusHistorial == status, ct);

    /// <summary>Contrato, prendas, pagos y copias de vuelta del historial (retirado o anulado) al inventario.</summary>
    private async Task RestablecerDesdeHistorialAsync(string emp, int grp, string num, string status, CancellationToken ct)
    {
        var filas = await _db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO CONTRATOS (codigo_empresa, codigo_grupo, numero_contrato, id_cliente, serie, fecha_creacion,
                capital_prestado, interes, saldo_actual, interes_mensual, observacion, ultima_fecha_pago,
                saldo_capital, fecha_vencimiento, plazo_pago, usuario_responsable, hora_transaccion, monto_maximo)
            SELECT codigo_empresa, codigo_grupo, numero_contrato, id_cliente, RIGHT(RTRIM(numero_contrato), 10), fecha_creacion,
                capital_prestado, tasa_interes, saldo, interes_mensual, NULL, ultima_fecha_pago,
                saldo_capital, fecha_vencimiento, plazo_pago, usuario_creacion, hora_creacion, monto_maximo
            FROM HISTORIAL_CONTRATOS
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num} AND status_historial = {status}
            """, ct);
        if (filas != 1)
            throw new ConflictDomainException($"Estimado usuario, no fue posible devolver el contrato {num} al inventario.");

        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO DETALLES_CONTRATOS (codigo_empresa, codigo_grupo, numero_contrato, secuencia_contratos, descripcion,
                kilates, peso, codigo_reloj, cantidad_producto, codigo_categoria_prenda)
            SELECT codigo_empresa, codigo_grupo, numero_contrato, numero_detalle, descripcion,
                kilates, peso, codigo_reloj, cantidad_producto, codigo_categoria_prenda
            FROM H_DETALLES_CONTRATOS
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

            INSERT INTO PAGOS (codigo_empresa, numero_pagos, codigo_grupo, numero_contrato, fecha_pago, cantidad_pagos,
                pago_interes, pago_capital, saldo_capital, saldo_interes, ultima_fecha_pago, usuario_responsable,
                secuencia_recibo, hora_transaccion)
            SELECT codigo_empresa, numero_pagos, codigo_grupo, numero_contrato, fecha_pago, cantidad_pagos,
                pago_interes, pago_capital, saldo_capital, saldo_interes, ultima_fecha_pago, usuario_responsable,
                secuencia_recibo, hora_transaccion
            FROM HISTORIAL_PAGOS
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

            DELETE FROM HISTORIAL_PAGOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

            INSERT INTO COPIA_RECIBO (codigo_empresa, numero_copia, codigo_grupo, numero_contrato, id_cliente,
                fecha, hora, capital, usuario_responsable, secuencia_recibo)
            SELECT codigo_empresa, numero_copia, codigo_grupo, numero_contrato, id_cliente,
                fecha_copia, hora_copia, capital, usuario_responsable, secuencia_recibo
            FROM H_COPIAS_RECIBO
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};

            DELETE FROM H_COPIAS_RECIBO WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num};
            """, ct);

        // La FK en cascada elimina H_DETALLES_CONTRATOS.
        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM HISTORIAL_CONTRATOS
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num} AND status_historial = {status}
            """, ct);
    }

    /// <summary>
    /// Deja el contrato como quedó con su último pago (o como se creó, si no tiene): pagado hasta,
    /// saldo a capital, vencimiento, interés mensual y saldo actual a la fecha del sistema.
    /// </summary>
    private async Task RestaurarEstadoContratoAsync(ContratoDb c, PagoFila? ultimoPago, ContextoSoporte ctx, CancellationToken ct)
    {
        if (c.FechaCreacion is not { } fechaCreacion) return;

        var ultimaFecha = ultimoPago?.PagadoHasta ?? fechaCreacion;
        var saldoCapital = ultimoPago?.SaldoCapital ?? c.CapitalPrestado ?? 0m;
        var (_, diasGracia) = await ReglasAsync(c.CodigoEmpresa, c.CodigoGrupo, ct);
        var fechaSistema = await SoporteLegacy.FechaSistemaAsync(_db, c.CodigoEmpresa, ctx.Ahora, ct);
        // Si el "pagado hasta" no cambia se conserva el vencimiento (puede venir de una prórroga).
        var vencimiento = c.UltimaFechaPago?.Date == ultimaFecha.Date && c.FechaVencimiento is { } actual
            ? actual
            : ReglasSoporte.Vencimiento(fechaCreacion, ultimaFecha, c.PlazoPago ?? 0);
        var (interesMensual, saldoActual) = ReglasSoporte.Saldos(fechaCreacion, ultimaFecha, saldoCapital, c.Interes ?? 0m, fechaSistema, diasGracia);

        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE CONTRATOS SET ultima_fecha_pago = {ultimaFecha}, saldo_capital = {saldoCapital}, fecha_vencimiento = {vencimiento},
                interes_mensual = {interesMensual}, saldo_actual = {saldoActual}
            WHERE codigo_empresa = {c.CodigoEmpresa} AND codigo_grupo = {c.CodigoGrupo} AND numero_contrato = {c.NumeroContrato}
            """, ct);
    }

    private async Task ReemplazarPrendasAsync(string emp, int grp, string num, IReadOnlyList<PrendaModificada> prendas, CancellationToken ct)
    {
        // DETALLES_CONTRATOS.codigo_categoria_prenda se lee como no nulo: sin categoría se usa la de la prenda original.
        var originales = await PrendasAsync(emp, grp, num, OrigenPrendas.Contrato, ct);
        var categoriaPorDefecto = originales.Select(p => p.CodigoCategoriaPrenda).FirstOrDefault(x => x.HasValue)
            ?? await _db.CategoriasPrenda.AsNoTracking().OrderBy(x => x.CodigoCategoriaPrenda).Select(x => (int?)x.CodigoCategoriaPrenda).FirstOrDefaultAsync(ct)
            ?? 0;

        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM DETALLES_CONTRATOS WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}", ct);

        for (var i = 0; i < prendas.Count; i++)
        {
            var p = prendas[i];
            var categoria = p.CodigoCategoriaPrenda ?? (i < originales.Count ? originales[i].CodigoCategoriaPrenda : null) ?? categoriaPorDefecto;
            await _db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO DETALLES_CONTRATOS (codigo_empresa, codigo_grupo, numero_contrato, secuencia_contratos, descripcion,
                    kilates, peso, codigo_reloj, cantidad_producto, codigo_categoria_prenda)
                VALUES ({emp}, {grp}, {num}, {i + 1}, {SoporteLegacy.Recortar(p.Descripcion, 300)},
                    {p.Kilates}, {p.Peso}, {p.CodigoReloj}, {p.CantidadProducto ?? 1}, {categoria})
                """, ct);
        }
    }

    /// <summary>Elimina movimientos de caja registrando el ajuste de cada uno; devuelve el cambio en caja.</summary>
    private async Task<List<CambioCaja>> EliminarMovimientosAsync(IEnumerable<MovimientoFila> movimientos, ContextoSoporte ctx, CancellationToken ct)
    {
        var cambios = new List<CambioCaja>();
        foreach (var m in movimientos)
        {
            await SoporteLegacy.RegistrarAjusteAsync(_db, m.CodigoEmpresa, m.NumeroMovimiento, m.CodigoTransaccion, SoporteLegacy.AjusteAlEliminar(m), ctx, ct);
            await SoporteLegacy.EliminarMovimientoAsync(_db, m, ct);
            cambios.Add(m.AlEliminar());
        }

        return cambios;
    }

    /// <summary>
    /// Movimiento de un pago/copia/retiro: mismo código, fecha y monto; si hay varios, el de la misma hora.
    /// (El VB6 borraba todos los movimientos del día del contrato.)
    /// </summary>
    private static MovimientoFila? BuscarMovimiento(
        IEnumerable<MovimientoFila> movimientos, HashSet<int> usados, string codigo, DateTime? fecha, decimal monto, DateTime? hora)
    {
        var candidatos = movimientos
            .Where(m => m.CodigoTransaccion == codigo && m.Fecha?.Date == fecha?.Date && m.Monto == monto && !usados.Contains(m.NumeroMovimiento))
            .OrderBy(m => hora is { } h && m.Hora is { } mh && Math.Abs((mh.TimeOfDay - h.TimeOfDay).TotalSeconds) < 1 ? 0 : 1)
            .ThenBy(m => m.NumeroMovimiento)
            .ToList();

        var elegido = candidatos.FirstOrDefault();
        if (elegido is not null) usados.Add(elegido.NumeroMovimiento);
        return elegido;
    }

    /// <summary>
    /// Lleva un movimiento de pago/retiro al nuevo monto y fecha: lo modifica, lo elimina si el monto
    /// pasa a 0 o lo crea si antes era 0. Registra el ajuste y el cambio en caja.
    /// </summary>
    private async Task SincronizarMovimientoAsync(
        ContratoClave c, List<MovimientoFila> movimientos, HashSet<int> usados, string codigo,
        DateTime? fechaAnterior, decimal montoAnterior, DateTime? horaAnterior, DateTime fechaNueva, decimal montoNuevo,
        string queSeModifico, ContextoSoporte ctx, List<CambioCaja> cambios, CancellationToken ct)
    {
        var signo = ReglasSoporte.SignoCaja(codigo);
        var m = montoAnterior > 0m ? BuscarMovimiento(movimientos, usados, codigo, fechaAnterior, montoAnterior, horaAnterior) : null;

        if (m is null)
        {
            if (montoNuevo <= 0m) return;
            var numero = await SoporteLegacy.AgregarMovimientoAsync(_db, c.CodigoEmpresa, c.CodigoGrupo, c.NumeroContrato, codigo, montoNuevo,
                fechaNueva, ctx.Ahora, OperacionesCajaLegacy.MotivoMovimientoContrato, ctx.UsuarioConectado, ct);
            cambios.Add(new CambioCaja(fechaNueva.Date, signo * montoNuevo));
            await SoporteLegacy.RegistrarAjusteAsync(_db, c.CodigoEmpresa, numero, codigo,
                ReglasSoporte.AjustePorDiferencia(signo * montoNuevo, queSeModifico), ctx, ct);
            return;
        }

        if (montoNuevo <= 0m)
        {
            cambios.AddRange(await EliminarMovimientosAsync([m], ctx, ct));
            return;
        }

        if (m.Monto == montoNuevo && m.Fecha?.Date == fechaNueva.Date) return;

        await SoporteLegacy.ModificarMovimientoAsync(_db, m, fechaNueva, montoNuevo, null, ct);
        cambios.Add(new CambioCaja((m.Fecha ?? fechaNueva).Date, -signo * m.Monto));
        cambios.Add(new CambioCaja(fechaNueva.Date, signo * montoNuevo));
        await SoporteLegacy.RegistrarAjusteAsync(_db, c.CodigoEmpresa, m.NumeroMovimiento, codigo,
            ReglasSoporte.AjustePorDiferencia(signo * (montoNuevo - m.Monto), queSeModifico), ctx, ct);
    }

    private sealed record ConteoCliente(int Contratos, int Historial, int Retiros, int Copias, int HCopias, int Confiscados, int Prorrogas);

    private sealed class ConteoFila
    {
        public int Contratos { get; set; }
        public int Historial { get; set; }
        public int Retiros { get; set; }
        public int Copias { get; set; }
        public int HCopias { get; set; }
        public int Confiscados { get; set; }
        public int Prorrogas { get; set; }
    }

    private async Task<ConteoCliente> ConteoClienteAsync(string idCliente, CancellationToken ct)
    {
        var f = (await _db.Database.SqlQuery<ConteoFila>($"""
            SELECT (SELECT COUNT(*) FROM CONTRATOS WHERE id_cliente = {idCliente}) AS Contratos,
                   (SELECT COUNT(*) FROM HISTORIAL_CONTRATOS WHERE id_cliente = {idCliente}) AS Historial,
                   (SELECT COUNT(*) FROM RETIROS WHERE id_cliente = {idCliente}) AS Retiros,
                   (SELECT COUNT(*) FROM COPIA_RECIBO WHERE id_cliente = {idCliente}) AS Copias,
                   (SELECT COUNT(*) FROM H_COPIAS_RECIBO WHERE id_cliente = {idCliente}) AS HCopias,
                   (SELECT COUNT(*) FROM H_CONTRATOS_PTJ WHERE id_cliente = {idCliente}) AS Confiscados,
                   (SELECT COUNT(*) FROM PRORROGA_VENCIMIENTO WHERE id_cliente = {idCliente}) AS Prorrogas
            """).ToListAsync(ct)).Single();
        return new ConteoCliente(f.Contratos, f.Historial, f.Retiros, f.Copias, f.HCopias, f.Confiscados, f.Prorrogas);
    }

    // ---------------- Lecturas con SQL crudo (columnas nulas que las entidades no admiten) ----------------

    private sealed class PrendaFila
    {
        public int Secuencia { get; set; }
        public string? Descripcion { get; set; }
        public decimal? Kilates { get; set; }
        public decimal? Peso { get; set; }
        public int? CodigoReloj { get; set; }
        public int? CantidadProducto { get; set; }
        public int? CodigoCategoriaPrenda { get; set; }
        public string? Categoria { get; set; }

        public PrendaSoporteDto ADto() =>
            new(Secuencia, Descripcion?.Trim(), Kilates, Peso, CodigoReloj, CantidadProducto, CodigoCategoriaPrenda, Categoria?.Trim());
    }

    private Task<List<PrendaFila>> PrendasAsync(string emp, int grp, string num, OrigenPrendas origen, CancellationToken ct) =>
        origen == OrigenPrendas.Contrato
            ? _db.Database.SqlQuery<PrendaFila>($"""
                SELECT d.secuencia_contratos AS Secuencia, d.descripcion AS Descripcion, d.kilates AS Kilates, d.peso AS Peso,
                       d.codigo_reloj AS CodigoReloj, d.cantidad_producto AS CantidadProducto,
                       d.codigo_categoria_prenda AS CodigoCategoriaPrenda, cp.nombre_categoria_prenda AS Categoria
                FROM DETALLES_CONTRATOS d
                LEFT JOIN CATEGORIAS_PRENDA cp ON cp.codigo_categoria_prenda = d.codigo_categoria_prenda
                WHERE d.codigo_empresa = {emp} AND d.codigo_grupo = {grp} AND d.numero_contrato = {num}
                ORDER BY d.secuencia_contratos
                """).ToListAsync(ct)
            : _db.Database.SqlQuery<PrendaFila>($"""
                SELECT d.numero_detalle AS Secuencia, d.descripcion AS Descripcion, d.kilates AS Kilates, d.peso AS Peso,
                       d.codigo_reloj AS CodigoReloj, d.cantidad_producto AS CantidadProducto,
                       d.codigo_categoria_prenda AS CodigoCategoriaPrenda, cp.nombre_categoria_prenda AS Categoria
                FROM H_DETALLES_CONTRATOS d
                LEFT JOIN CATEGORIAS_PRENDA cp ON cp.codigo_categoria_prenda = d.codigo_categoria_prenda
                WHERE d.codigo_empresa = {emp} AND d.codigo_grupo = {grp} AND d.numero_contrato = {num}
                ORDER BY d.numero_detalle
                """).ToListAsync(ct);

    private sealed class PagoFila
    {
        public int NumeroPago { get; set; }
        public DateTime? FechaPago { get; set; }
        public decimal? CantidadPagos { get; set; }
        public decimal? PagoInteres { get; set; }
        public decimal? PagoCapital { get; set; }
        public decimal? SaldoCapital { get; set; }
        public decimal? SaldoInteres { get; set; }
        public DateTime? PagadoHasta { get; set; }
        public string? UsuarioResponsable { get; set; }
        public int? SecuenciaRecibo { get; set; }
        public DateTime? HoraTransaccion { get; set; }

        public PagoSoporteDto ADto() =>
            new(NumeroPago, FechaPago, CantidadPagos, PagoInteres, PagoCapital, SaldoCapital, SaldoInteres, PagadoHasta,
                UsuarioResponsable?.Trim(), SecuenciaRecibo, HoraTransaccion);

        public PagoBitacora ABitacora() =>
            new(FechaPago, CantidadPagos, PagoInteres, PagoCapital, SaldoCapital, SaldoInteres, PagadoHasta, UsuarioResponsable, HoraTransaccion);
    }

    private Task<List<PagoFila>> PagosAsync(string emp, int grp, string num, CancellationToken ct) =>
        _db.Database.SqlQuery<PagoFila>($"""
            SELECT numero_pagos AS NumeroPago, fecha_pago AS FechaPago, cantidad_pagos AS CantidadPagos, pago_interes AS PagoInteres,
                   pago_capital AS PagoCapital, saldo_capital AS SaldoCapital, saldo_interes AS SaldoInteres, ultima_fecha_pago AS PagadoHasta,
                   usuario_responsable AS UsuarioResponsable, secuencia_recibo AS SecuenciaRecibo, hora_transaccion AS HoraTransaccion
            FROM PAGOS
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
            ORDER BY numero_pagos
            """).ToListAsync(ct);

    private sealed class CopiaFila
    {
        public int NumeroCopia { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Hora { get; set; }
        public decimal? Monto { get; set; }
        public string? UsuarioResponsable { get; set; }
        public int? SecuenciaRecibo { get; set; }
        public string? IdCliente { get; set; }

        public CopiaSoporteDto ADto() => new(NumeroCopia, Fecha, Hora, Monto, UsuarioResponsable?.Trim(), SecuenciaRecibo);
    }

    private Task<List<CopiaFila>> CopiasAsync(string emp, int grp, string num, CancellationToken ct) =>
        _db.Database.SqlQuery<CopiaFila>($"""
            SELECT numero_copia AS NumeroCopia, fecha AS Fecha, hora AS Hora, CAST(capital AS decimal(18, 2)) AS Monto,
                   usuario_responsable AS UsuarioResponsable, secuencia_recibo AS SecuenciaRecibo, id_cliente AS IdCliente
            FROM COPIA_RECIBO
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
            ORDER BY numero_copia
            """).ToListAsync(ct);

    private sealed class RetiroFila
    {
        public string IdCliente { get; set; } = string.Empty;
        public DateTime? FechaPago { get; set; }
        public string? Comentario { get; set; }
        public decimal? PagoCapital { get; set; }
        public decimal? PagoInteres { get; set; }
        public string? CedulaRetirante { get; set; }
        public string? CalidadRecibo { get; set; }
        public string? NombreRetirante { get; set; }
        public string? UsuarioResponsable { get; set; }
        public int? SecuenciaRecibo { get; set; }

        public RetiroBitacora ABitacora() =>
            new(IdCliente, FechaPago, PagoCapital, PagoInteres, CalidadRecibo, CedulaRetirante, NombreRetirante, UsuarioResponsable);
    }

    private async Task<RetiroFila?> RetiroAsync(string emp, int grp, string num, CancellationToken ct) =>
        (await _db.Database.SqlQuery<RetiroFila>($"""
            SELECT id_cliente AS IdCliente, fecha_pago AS FechaPago, comentario AS Comentario, pago_capital AS PagoCapital,
                   pago_interes AS PagoInteres, cedula_retirante AS CedulaRetirante, calidad_recibo AS CalidadRecibo,
                   nombre_retirante AS NombreRetirante, usuario_responsable AS UsuarioResponsable, secuencia_recibo AS SecuenciaRecibo
            FROM RETIROS WITH (UPDLOCK, ROWLOCK)
            WHERE codigo_empresa = {emp} AND codigo_grupo = {grp} AND numero_contrato = {num}
            """).ToListAsync(ct)).FirstOrDefault();
}
