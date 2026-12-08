using System.Globalization;
using System.Text;
using GoldmoneyBackend.Domain.Common;
using GoldmoneyBackend.Domain.Pagos;

namespace GoldmoneyBackend.Application.Soporte.Operaciones;

/// <summary>Códigos de BITACORA_CAMBIO.status (y de su secuencia en SECUENCIAS_EMPRESA), los del VB6 más RCJ.</summary>
public static class CodigosBitacora
{
    public const string EliminarContrato = "EE";
    public const string EliminarPago = "EP";
    public const string EliminarRetiro = "ER";
    public const string EliminarCopia = "EC";
    public const string EliminarMovimientoCaja = "EDR";
    public const string RevertirAnulacion = "EAC";
    public const string EliminarSesion = "EAS";
    public const string ModificarContrato = "MC";
    public const string ModificarPago = "MP";
    public const string ModificarRetiro = "MRT";
    public const string ModificarMontosCaja = "MCJ";
    public const string ModificarMovimientoCaja = "MDR";
    public const string CambiarCedula = "MID";
    public const string Confiscado = "PTJ";
    public const string MovimientoTemporal = "AMT";
    public const string ReconstruccionCaja = "RCJ";

    /// <summary>Secuencia de SECUENCIAS_EMPRESA para AJUSTES.numero_ajuste.</summary>
    public const string SecuenciaAjustes = "AJUSTES";

    public static readonly IReadOnlyDictionary<string, string> Descripciones = new Dictionary<string, string>
    {
        [EliminarContrato] = "Eliminación de contrato en inventario",
        [EliminarPago] = "Eliminación de pago",
        [EliminarRetiro] = "Eliminación de retiro (devuelto al inventario)",
        [EliminarCopia] = "Eliminación de copia de recibo",
        [EliminarMovimientoCaja] = "Eliminación de depósito/retiro en caja",
        [RevertirAnulacion] = "Reversión de anulación",
        [EliminarSesion] = "Eliminación de apertura de sesión",
        [ModificarContrato] = "Modificación de generales del contrato",
        [ModificarPago] = "Modificación de pago",
        [ModificarRetiro] = "Modificación de retiro",
        [ModificarMontosCaja] = "Modificación de montos diarios de caja",
        [ModificarMovimientoCaja] = "Modificación de depósito/retiro en caja",
        [CambiarCedula] = "Cambio de identificación del cliente",
        [Confiscado] = "Contrato confiscado por la policía",
        [MovimientoTemporal] = "Actualización del movimiento del día",
        [ReconstruccionCaja] = "Reconstrucción de caja",
    };

    public static string Describir(string status) =>
        Descripciones.TryGetValue(status.Trim(), out var d) ? d : status.Trim();
}

/// <summary>Tipos de AJUSTES.tipo_ajuste: AP = el dinero en caja aumenta, AN = disminuye.</summary>
public static class TiposAjuste
{
    public const string Aumenta = "AP";
    public const string Disminuye = "AN";
}

/// <summary>Ajuste de caja a registrar en AJUSTES (monto siempre positivo; el sentido lo da el tipo).</summary>
public sealed record AjusteCaja(string Tipo, decimal Monto, string Comentario);

/// <summary>Datos de un contrato para el texto de la bitácora.</summary>
public sealed record ContratoBitacora(
    string IdCliente,
    decimal? CapitalPrestado,
    decimal? Interes,
    int? PlazoPago,
    decimal? InteresMensual,
    DateTime? UltimaFechaPago,
    decimal? SaldoCapital,
    DateTime? FechaVencimiento,
    DateTime? FechaCreacion,
    string? CreadoPor,
    DateTime? HoraCreado);

public sealed record PagoBitacora(
    DateTime? FechaPago,
    decimal? CantidadPagos,
    decimal? PagoInteres,
    decimal? PagoCapital,
    decimal? SaldoCapital,
    decimal? SaldoInteres,
    DateTime? PagadoHasta,
    string? Usuario,
    DateTime? Hora);

public sealed record RetiroBitacora(
    string? IdCliente,
    DateTime? FechaPago,
    decimal? PagoCapital,
    decimal? PagoInteres,
    string? Calidad,
    string? CedulaRetirante,
    string? NombreRetirante,
    string? Responsable);

public sealed record SesionBitacora(
    DateTime FechaApertura,
    decimal? ValorInicial,
    decimal? ValorFinal,
    string? UsuarioApertura,
    string? UsuarioCierre,
    DateTime? HoraCierre);

public sealed record MovimientoManualBitacora(DateTime? Fecha, decimal Monto, string? Motivo, string? Usuario);

public sealed record ClienteBitacora(string IdCliente, string? Nombre, string? Apellido);

/// <summary>Sesión de caja (INICIO_CIERRE_SESION) para la reconstrucción.</summary>
public sealed record SesionReconstruccion(DateTime FechaApertura, decimal? ValorInicial, decimal? ValorFinal, bool Abierta);

/// <summary>Ingresos y egresos de caja de un día (suma de todas las empresas que comparten la caja).</summary>
public sealed record TotalesDia(decimal Ingresos, decimal Egresos);

/// <summary>Prenda tal como llega a la validación de integridad.</summary>
public sealed record PrendaValidacion(string? Descripcion, decimal? Kilates, decimal? Peso, int? CodigoReloj);

/// <summary>
/// Reglas puras del Módulo de Soporte (port de frmModuloControl.frm del VB6, con los errores
/// del original corregidos). Los textos de la bitácora reproducen el formato que ya existe en
/// BITACORA_CAMBIO para que el histórico y Sp_Rep_Bitacora_de_Correcciones sigan siendo legibles.
/// </summary>
public static class ReglasSoporte
{
    private const string Nl = "\r\n";
    private const int LargoObservacion = 6000;

    private static readonly string[] Meses = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];

    /// <summary>Ingresos (AI, AP, MR, IR, CR, DD) suman a la caja; egresos (EN, EA, RD) restan; el resto no la mueve.</summary>
    public static int SignoCaja(string? codigoTransaccion) => codigoTransaccion?.Trim().ToUpperInvariant() switch
    {
        "AI" or "AP" or "MR" or "IR" or "CR" or "DD" => 1,
        "EN" or "EA" or "RD" => -1,
        _ => 0,
    };

    // ---------------- Formatos ----------------

    public static string Fecha(DateTime? fecha) =>
        fecha is { } f ? $"{f.Day:00}-{Meses[f.Month - 1]}-{f.Year}" : string.Empty;

    public static string Hora(DateTime? hora) =>
        hora is { } h ? h.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty;

    public static string Hora12(DateTime? hora) =>
        hora is { } h ? h.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) : string.Empty;

    public static string Dinero(decimal? monto) =>
        "B/. " + (monto ?? 0m).ToString("#,##0.00", CultureInfo.InvariantCulture);

    public static string Numero(decimal? valor) =>
        valor is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

    private static string T(string? texto) => texto?.Trim() ?? string.Empty;

    /// <summary>Agrega quién autorizó (si no fue el usuario conectado) y recorta al largo de la columna.</summary>
    public static string Completar(string observacion, ContextoSoporte contexto)
    {
        var texto = observacion;
        if (!string.Equals(contexto.UsuarioAutoriza.Trim(), contexto.UsuarioConectado.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            texto += $"{Nl}[Autorizado por: {contexto.UsuarioAutoriza.Trim()}]";
        }

        return texto.Length > LargoObservacion ? texto[..LargoObservacion] : texto;
    }

    // ---------------- Textos de la bitácora ----------------

    private static string GeneralesEnUnaLinea(ContratoBitacora c) =>
        $"[ID del Cliente: {T(c.IdCliente)}]  [Capital Prestado: {Numero(c.CapitalPrestado)}] [Interés : {Numero(c.Interes)}]  " +
        $"[Plazo : {c.PlazoPago}] [Interés Mensual : {Dinero(c.InteresMensual)}]  [Ultima Fecha de Pago : {Fecha(c.UltimaFechaPago)}] " +
        $"[Saldo a Capital : {Dinero(c.SaldoCapital)}]  [Vencimiento : {Fecha(c.FechaVencimiento)}] [Fecha Creacion : {Fecha(c.FechaCreacion)}]  " +
        $"[Creado por: {T(c.CreadoPor)}] [Hora de Creado : {Hora(c.HoraCreado)}] ";

    private static string GeneralesEnDosLineas(ContratoBitacora c) =>
        $"[ID del Cliente: {T(c.IdCliente)}]  [Capital Prestado: {Numero(c.CapitalPrestado)}] [Interés : {Numero(c.Interes)}]  " +
        $"[Plazo : {c.PlazoPago}] [Interés Mensual : {Dinero(c.InteresMensual)}]  [Ultima Fecha de Pago : {Fecha(c.UltimaFechaPago)}] {Nl}" +
        $"[Saldo a Capital : {Dinero(c.SaldoCapital)}]  [Vencimiento : {Fecha(c.FechaVencimiento)}] [Fecha Creacion : {Fecha(c.FechaCreacion)}]  " +
        $"[Creado por: {T(c.CreadoPor)}] [Hora de Creado : {Hora(c.HoraCreado)}] ";

    public static string TextoEliminarContrato(string? empresa, string? grupo, string numeroContrato, ContratoBitacora c) =>
        $"[{T(empresa)}]  [{T(grupo)}]  [Contrato eliminado del inventario de la empresa No: {numeroContrato}]{Nl}" +
        $"Generales del Contrato: {Nl}{GeneralesEnUnaLinea(c)}";

    public static string TextoConfiscado(string? empresa, string? grupo, string numeroContrato, ContratoBitacora c) =>
        $"[{T(empresa)}]  [{T(grupo)}]  [Contrato Confiscado por la Policía No: {numeroContrato}]{Nl}" +
        $"Generales del Contrato: {Nl}{GeneralesEnDosLineas(c)}";

    public static string TextoModificarContrato(string numeroContrato, ContratoBitacora original, ContratoBitacora modificado) =>
        $"[Información Original del Contrato No: {numeroContrato}]{Nl}{GeneralesEnDosLineas(original)}{Nl}{Nl}{Nl}" +
        $"[Información Modificada del Contrato No: {numeroContrato}]{Nl}{GeneralesEnDosLineas(modificado)}{Nl}{Nl}";

    private static string BloquePago(PagoBitacora p) =>
        $"[Fecha de Pago: {Fecha(p.FechaPago)}] [No. de Pagos: {Numero(p.CantidadPagos)}] [Pago a Interes: {Dinero(p.PagoInteres)}] " +
        $"[Pago a Capital: {Dinero(p.PagoCapital)}] {Nl}[Saldo a Capital: {Dinero(p.SaldoCapital)}] [Saldo a Interés: {Dinero(p.SaldoInteres)}] " +
        $"[Pagado Hasta: {Fecha(p.PagadoHasta)}] {Nl}[Usuario Responsable: {T(p.Usuario)}] [Hora de Transacción: {Hora(p.Hora)}] ";

    public static string TextoEliminarPago(string numeroContrato, PagoBitacora p) =>
        $"[Fue Eliminado el Contrato: {numeroContrato}] {BloquePago(p)}";

    // MP corta la primera línea después del interés (EP la corta después del capital).
    private static string BloquePagoModificado(PagoBitacora p) =>
        $"[Fecha de Pago: {Fecha(p.FechaPago)}] [No. de Pagos: {Numero(p.CantidadPagos)}] [Pago a Interes: {Dinero(p.PagoInteres)}] {Nl}" +
        $"[Pago a Capital: {Dinero(p.PagoCapital)}] [Saldo a Capital: {Dinero(p.SaldoCapital)}] [Saldo a Interés: {Dinero(p.SaldoInteres)}] " +
        $"[Pagado Hasta: {Fecha(p.PagadoHasta)}] {Nl}[Usuario Responsable: {T(p.Usuario)}] [Hora de Transacción: {Hora(p.Hora)}] ";

    public static string TextoModificarPago(string numeroContrato, PagoBitacora original, PagoBitacora modificado) =>
        $"[Información Original del Pago para el Contrato No.: {numeroContrato}] {BloquePagoModificado(original)}{Nl}{Nl}{Nl}" +
        $"[Información de Pago Modificada para el Contrato No.: {numeroContrato}] {BloquePagoModificado(modificado)}{Nl}{Nl}{Nl}";

    private static string BloqueRetiro(RetiroBitacora r) =>
        $"[Cliente: {T(r.IdCliente)}] [Fecha de Pago : {Fecha(r.FechaPago)}] [Pago a Capital : {Dinero(r.PagoCapital)}] " +
        $"[Pago a Interés : {Dinero(r.PagoInteres)}] [Calidad  : {T(r.Calidad)}] {Nl}" +
        $"[Id del Retirante  : {T(r.CedulaRetirante)}] [Nombre del Retirante  : {T(r.NombreRetirante)}] [Responsable  : {T(r.Responsable)}] ";

    public static string TextoEliminarRetiro(string numeroContrato, RetiroBitacora r) =>
        $"[Fue Eliminado y Devuelto al Inventario el Retiro No: {numeroContrato}] {Nl}{BloqueRetiro(r)}";

    public static string TextoModificarRetiro(string numeroContrato, RetiroBitacora original, RetiroBitacora modificado) =>
        $"[Información Original del Contrato Retirado No: {numeroContrato}] {Nl}{BloqueRetiro(original)}{Nl}{Nl}{Nl}" +
        $"[Información Modificada del Contrato Retirado No: {numeroContrato}] {Nl}{BloqueRetiro(modificado)}";

    public static string TextoEliminarCopia(string numeroContrato, string? idCliente, DateTime ahora, DateTime? fechaCopia, decimal? monto, string? responsable) =>
        $"[Fue Eliminada la Copia del Contrato No: {numeroContrato}] {Nl}" +
        $"[Eliminado: {Fecha(ahora)}] [Hora: {Hora12(ahora)}] [Cliente: {T(idCliente)}] {Nl}" +
        $"[Fecha de Copia: {Fecha(fechaCopia)}] [Monto: {Dinero(monto)}] [Responsable: {T(responsable)}] ";

    public static string NombreTipoManual(string tipo) => tipo.Trim().ToUpperInvariant() == "RD" ? "Retiro" : "Depósito";

    public static string TextoEliminarMovimientoManual(string tipo, MovimientoManualBitacora m)
    {
        var nombre = NombreTipoManual(tipo);
        return $"Tipo de Transaccion: {nombre}{Nl}" +
            $"[Fecha de Transacción: {Fecha(m.Fecha)}] [Monto Transacción: {Dinero(m.Monto)}] [Usuario Responsable: {T(m.Usuario)}]{Nl}" +
            $"[Motivo del {nombre}: {T(m.Motivo)} ]";
    }

    public static string TextoModificarMovimientoManual(string tipo, MovimientoManualBitacora original, MovimientoManualBitacora modificado)
    {
        var nombre = NombreTipoManual(tipo);
        return $"[Información Original del {nombre}] {Nl}" +
            $"[Fecha de Transacción: {Fecha(original.Fecha)}] [Monto Transacción: {Dinero(original.Monto)}] {Nl}" +
            $"[Motivo del {nombre}: {T(original.Motivo)}] [Usuario Responsable: {T(original.Usuario)}] {Nl}{Nl}{Nl}" +
            $"[Información Modificada del {nombre}] {Nl}" +
            $"[Fecha de Transacción: {Fecha(modificado.Fecha)}] [Monto Transacción: {Dinero(modificado.Monto)}] {Nl}" +
            $"[Motivo del {nombre}: {T(modificado.Motivo)}] ";
    }

    public static string TextoRevertirAnulacion(string numeroContrato, ContratoBitacora c) =>
        $"[Contrato Devuelto al Inventario No.: {numeroContrato}] {Nl}" +
        $"[Generales de Contrato: [Capital Prestado: {Numero(c.CapitalPrestado)}] [Interés : {Numero(c.Interes)}] [Plazo : {c.PlazoPago}] " +
        $"[Interés Mensual : {Dinero(c.InteresMensual)}] [Ultima Fecha de Pago : {Fecha(c.UltimaFechaPago)}] [Saldo a Capital : {Dinero(c.SaldoCapital)}] " +
        $"[Vencimiento : {Fecha(c.FechaVencimiento)}] [Fecha Creacion : {Fecha(c.FechaCreacion)}] [Creado por el usuario : {T(c.CreadoPor)}] " +
        $"[hora de la Creación : {Hora(c.HoraCreado)}] ";

    public static string TextoEliminarSesion(string? empresa, SesionBitacora s, DateTime ahora) =>
        $"[Empresa: {T(empresa)}] [Fecha de apertura: {Fecha(s.FechaApertura)}] [Valor Inicial: {Dinero(s.ValorInicial)}] " +
        $"[Valor Final: {Dinero(s.ValorFinal)}] [Usuarios de Apertura: {T(s.UsuarioApertura)}] [Usuario de Cierre: {T(s.UsuarioCierre)}] " +
        $"[Hora de Cierre: {Hora12(s.HoraCierre)}] [Eliminado: {Fecha(ahora)}] [Hora: {Hora12(ahora)}] " +
        "[La Transacción fue eliminada satisfactoriamente ] ";

    private static string BloqueSesion(string titulo, SesionBitacora s) =>
        $"[{titulo}: {Fecha(s.FechaApertura)}] [Monto Inicial: {Dinero(s.ValorInicial)}] [Monto Final: {Dinero(s.ValorFinal)}] " +
        $"[Usuario de Apertura: {T(s.UsuarioApertura)}] {Nl}[Usuario de Cierre: {T(s.UsuarioCierre)}] [Hora de Cierre: {Hora(s.HoraCierre)}] ";

    public static string TextoModificarMontosCaja(SesionBitacora original, SesionBitacora modificada) =>
        BloqueSesion("Informacion actual para la caja del", original) + $"{Nl}{Nl}{Nl}" +
        BloqueSesion("Informacion modificada para la caja del", modificada);

    public static string TextoCambiarCedula(ClienteBitacora original, ClienteBitacora nuevo, DateTime ahora) =>
        $"[Modificación del Cliente: {T(original.Nombre)} {T(original.Apellido)}] {Nl}{Nl}" +
        $"[Fecha de Modificación: {Fecha(ahora)}] [Hora de Modificación: {Hora(ahora)}] {Nl}" +
        $"[Cliente Original: {T(original.IdCliente)} {T(original.Nombre)} {T(original.Apellido)}] {Nl}" +
        $"[Cliente Nuevo: {T(nuevo.IdCliente)} {T(nuevo.Nombre)} {T(nuevo.Apellido)}] ";

    public static string TextoMovimientoTemporal(DateTime? fechaSesion, DateTime ahora, string usuario, int movimientos) =>
        $"[Se actualizó el movimiento de transacciones diarias el día: {Fecha(fechaSesion)}] [Hora: {Hora12(ahora)}] " +
        $"[Usuario Responsable: {T(usuario)}] [Movimientos copiados: {movimientos}] ";

    public static string TextoReconstruccion(DateTime desde, int sesiones, decimal? montoAnterior, decimal? montoNuevo) =>
        $"[Reconstrucción de caja desde: {Fecha(desde)}] [Sesiones recalculadas: {sesiones}] " +
        $"[Dinero en caja anterior: {Dinero(montoAnterior)}] [Dinero en caja nuevo: {Dinero(montoNuevo)}] ";

    // ---------------- Ajustes de caja ----------------

    public static AjusteCaja AjusteEliminarContrato(decimal capital) =>
        new(TiposAjuste.Aumenta, capital, "Contrato eliminado totalmente del inventario, el dinero vuelve a la caja");

    public static AjusteCaja AjusteEliminarPago(decimal monto) =>
        new(TiposAjuste.Disminuye, monto, "Pago eliminado, el monto en caja disminuye por la eliminación del pago");

    public static AjusteCaja AjusteEliminarRetiro(decimal monto) =>
        new(TiposAjuste.Disminuye, monto, "Retiro eliminado, el monto en caja disminuye por la eliminación del retiro");

    public static AjusteCaja AjusteEliminarCopia(decimal monto) =>
        new(TiposAjuste.Disminuye, monto, "Copia eliminada, el monto en caja disminuye por la eliminación de la copia");

    public static AjusteCaja AjusteEliminarMovimientoManual(string tipo, decimal monto) =>
        tipo.Trim().ToUpperInvariant() == "RD"
            ? new(TiposAjuste.Aumenta, monto, "Retiro de dinero en caja eliminado, el monto involucrado aumenta la caja")
            : new(TiposAjuste.Disminuye, monto, "Deposito de dinero en caja eliminado, el monto involucrado disminuye la caja");

    public static AjusteCaja AjusteRevertirAnulacion(decimal capital) =>
        new(TiposAjuste.Disminuye, capital, "Contrato anulado, devuelto al inventario, el dinero sale de la caja");

    /// <summary>Ajuste por la diferencia de dinero en caja (positiva = la caja aumenta). Null si no cambia.</summary>
    public static AjusteCaja? AjustePorDiferencia(decimal diferenciaCaja, string queSeModifico)
    {
        if (diferenciaCaja == 0m) return null;
        return diferenciaCaja > 0
            ? new(TiposAjuste.Aumenta, diferenciaCaja, $"{queSeModifico} modificado, el dinero aumenta la caja")
            : new(TiposAjuste.Disminuye, -diferenciaCaja, $"{queSeModifico} modificado, el dinero disminuye de la caja");
    }

    // ---------------- Validaciones y cálculos ----------------

    /// <summary>
    /// Port de la validación de prendas de "Generales del Contrato" (Verificar_Integridad_Detalle).
    /// Grupo no prendario: basta la descripción. Prendario: según trabajar_kilates / existencia_reloj
    /// la prenda debe tener kilate y peso, reloj, o peso.
    /// </summary>
    public static void ValidarPrendas(IReadOnlyList<PrendaValidacion> prendas, bool grupoPrendario, bool trabajarKilates, bool existenciaReloj)
    {
        var validas = 0;

        for (var i = 0; i < prendas.Count; i++)
        {
            var p = prendas[i];
            var fila = i + 1;
            var tieneDescripcion = !string.IsNullOrWhiteSpace(p.Descripcion);
            var tieneKilate = p.Kilates is > 0;
            var tienePeso = p.Peso is > 0;
            var tieneReloj = p.CodigoReloj is > 0;

            if (p.Kilates is < 0 || p.Peso is < 0 || p.CodigoReloj is < 0)
                throw new DomainValidationException($"Estimado usuario, la prenda {fila} tiene valores negativos.");

            if (!tieneDescripcion)
            {
                if (tieneKilate || tienePeso || tieneReloj)
                    throw new DomainValidationException($"Estimado usuario, la prenda {fila} no tiene descripción.");
                continue;
            }

            if (!grupoPrendario)
            {
                validas++;
                continue;
            }

            if (trabajarKilates)
            {
                if (tieneKilate && tienePeso)
                {
                    validas++;
                }
                else if (tieneKilate || tienePeso)
                {
                    throw new DomainValidationException(
                        $"Estimado usuario, la prenda {fila} debe tener kilate y peso (o solo descripción).");
                }
            }
            else if (existenciaReloj)
            {
                if (tieneReloj) validas++;
            }
            else if (tienePeso)
            {
                validas++;
            }
        }

        if (validas == 0)
            throw new DomainValidationException(
                "Estimado usuario, el sistema no localizó una descripción válida para el actual contrato.");
    }

    /// <summary>Saldos del contrato a la fecha del sistema, con las mismas fórmulas del abono web.</summary>
    public static (decimal InteresMensual, decimal SaldoActual) Saldos(
        DateTime fechaCreacion, DateTime ultimaFechaPago, decimal saldoCapital, decimal tasa, DateTime fechaSistema, int diasGracia)
    {
        var meses = ReglasCobroLegacy.MesesQueDebe(fechaCreacion, ultimaFechaPago, fechaSistema, diasGracia);
        var interesMensual = ReglasCobroLegacy.Redondear(ReglasCobroLegacy.InteresMensual(saldoCapital, tasa));
        var saldoActual = saldoCapital + ReglasCobroLegacy.SaldoInteres(saldoCapital, tasa, meses);
        return (interesMensual, saldoActual);
    }

    /// <summary>Vencimiento = "pagado hasta" + plazo en meses, conservando el día de creación (Ultimo_Fecha_Pago).</summary>
    public static DateTime Vencimiento(DateTime fechaCreacion, DateTime ultimaFechaPago, int plazo) =>
        ReglasCobroLegacy.UltimaFechaPago(fechaCreacion, ultimaFechaPago, plazo);

    /// <summary>
    /// Reconstrucción de caja (port de Reconstruccion_de_Cajas + sp_Reconstruccion_de_Caja): para cada
    /// sesión desde <paramref name="desde"/>, el monto inicial es el final de la sesión anterior y el final
    /// es inicial + ingresos − egresos del día. Si no hay sesión anterior, o su final es NULL (sesión
    /// nunca cerrada), se conserva el inicial propio en lugar de dejarlo en NULL como el SP.
    /// </summary>
    public static IReadOnlyList<ReconstruccionSesionDto> CalcularReconstruccion(
        IReadOnlyList<SesionReconstruccion> sesiones,
        IReadOnlyDictionary<DateTime, TotalesDia> totalesPorDia,
        DateTime desde)
    {
        var ordenadas = sesiones.OrderBy(x => x.FechaApertura).ToList();
        var resultado = new List<ReconstruccionSesionDto>();
        decimal? finalAnterior = null;
        var hayAnterior = false;

        foreach (var s in ordenadas)
        {
            if (s.FechaApertura.Date < desde.Date)
            {
                finalAnterior = s.ValorFinal;
                hayAnterior = true;
                continue;
            }

            var inicial = hayAnterior && finalAnterior.HasValue ? finalAnterior.Value : s.ValorInicial ?? 0m;
            var totales = totalesPorDia.TryGetValue(s.FechaApertura.Date, out var t) ? t : new TotalesDia(0m, 0m);
            var final = inicial + totales.Ingresos - totales.Egresos;

            resultado.Add(new ReconstruccionSesionDto(
                s.FechaApertura.Date, s.Abierta, s.ValorInicial, s.ValorFinal, inicial, final, totales.Ingresos, totales.Egresos));

            finalAnterior = final;
            hayAnterior = true;
        }

        return resultado;
    }

    /// <summary>
    /// Recálculo del VB6 al cambiar el número de cuotas de un pago: el interés es proporcional a las
    /// cuotas originales y el "pagado hasta" se mueve los meses de diferencia.
    /// </summary>
    public static (decimal PagoInteres, DateTime PagadoHasta) RecalcularPago(
        decimal cuotasOriginales, decimal interesOriginal, DateTime pagadoHastaOriginal, DateTime fechaCreacion, decimal cuotasNuevas)
    {
        if (cuotasOriginales <= 0) return (interesOriginal, pagadoHastaOriginal);
        var interes = ReglasCobroLegacy.Redondear(interesOriginal / cuotasOriginales * cuotasNuevas);
        var diferencia = (int)Math.Round(cuotasNuevas - cuotasOriginales, MidpointRounding.AwayFromZero);
        return (interes, ReglasCobroLegacy.UltimaFechaPago(fechaCreacion, pagadoHastaOriginal, diferencia));
    }

    /// <summary>Formato de cédula panameña del VB6 (Formato_Cedula): mayúsculas y sin espacios.</summary>
    public static string NormalizarCedula(string cedula)
    {
        var sb = new StringBuilder();
        foreach (var ch in cedula.Trim().ToUpperInvariant())
        {
            if (!char.IsWhiteSpace(ch)) sb.Append(ch);
        }

        return sb.ToString();
    }
}
