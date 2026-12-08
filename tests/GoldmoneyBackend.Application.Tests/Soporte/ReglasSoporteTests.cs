using FluentAssertions;
using GoldmoneyBackend.Application.Soporte.Operaciones;
using GoldmoneyBackend.Domain.Common;

namespace GoldmoneyBackend.Application.Tests.Soporte;

public sealed class ReglasSoporteTests
{
    private static readonly DateTime Hora = new(1899, 12, 30, 16, 15, 31);

    private static ContextoSoporte Ctx(string conectado, string autoriza) => new(conectado, autoriza, new DateTime(2026, 12, 7, 10, 0, 0));

    // ---------------- Textos de la bitácora (muestras reales de BITACORA_CAMBIO) ----------------

    [Fact]
    public void TextoEliminarPago_ReproduceElFormatoDelVb6()
    {
        var pago = new PagoBitacora(new DateTime(2019, 6, 20), 1, 3m, 0m, 30m, 6m, new DateTime(2019, 5, 10), "hernaldo      ", Hora);

        ReglasSoporte.TextoEliminarPago("110000066910", pago).Should().Be(
            "[Fue Eliminado el Contrato: 110000066910] [Fecha de Pago: 20-jun-2019] [No. de Pagos: 1] [Pago a Interes: B/. 3.00] " +
            "[Pago a Capital: B/. 0.00] \r\n[Saldo a Capital: B/. 30.00] [Saldo a Interés: B/. 6.00] [Pagado Hasta: 10-may-2019] \r\n" +
            "[Usuario Responsable: hernaldo] [Hora de Transacción: 16:15:31] ");
    }

    [Fact]
    public void TextoModificarPago_ReproduceElFormatoDelVb6()
    {
        var hora = new DateTime(1899, 12, 30, 8, 55, 33);
        var original = new PagoBitacora(new DateTime(2019, 11, 30), 4, 16m, 4m, 36m, 0m, new DateTime(2019, 12, 21), "hernaldo", hora);
        var modificado = original with { FechaPago = new DateTime(2019, 12, 2) };

        const string bloque1 =
            "[Fecha de Pago: 30-nov-2019] [No. de Pagos: 4] [Pago a Interes: B/. 16.00] \r\n[Pago a Capital: B/. 4.00] " +
            "[Saldo a Capital: B/. 36.00] [Saldo a Interés: B/. 0.00] [Pagado Hasta: 21-dic-2019] \r\n" +
            "[Usuario Responsable: hernaldo] [Hora de Transacción: 08:55:33] ";

        ReglasSoporte.TextoModificarPago("110000066736", original, modificado).Should().Be(
            "[Información Original del Pago para el Contrato No.: 110000066736] " + bloque1 + "\r\n\r\n\r\n" +
            "[Información de Pago Modificada para el Contrato No.: 110000066736] " + bloque1.Replace("30-nov-2019", "02-dic-2019") + "\r\n\r\n\r\n");
    }

    [Fact]
    public void TextoEliminarContrato_ReproduceElFormatoDelVb6()
    {
        var contrato = new ContratoBitacora("004-0749-01403", 70m, 10m, 6, 7m, new DateTime(2019, 2, 1), 70m, new DateTime(2019, 8, 1),
            new DateTime(2019, 2, 1), "daryelis      ", new DateTime(1900, 1, 1, 16, 19, 53));

        ReglasSoporte.TextoEliminarContrato("Más Plata", "ORO", "110000066313", contrato).Should().Be(
            "[Más Plata]  [ORO]  [Contrato eliminado del inventario de la empresa No: 110000066313]\r\nGenerales del Contrato: \r\n" +
            "[ID del Cliente: 004-0749-01403]  [Capital Prestado: 70] [Interés : 10]  [Plazo : 6] [Interés Mensual : B/. 7.00]  " +
            "[Ultima Fecha de Pago : 01-feb-2019] [Saldo a Capital : B/. 70.00]  [Vencimiento : 01-ago-2019] [Fecha Creacion : 01-feb-2019]  " +
            "[Creado por: daryelis] [Hora de Creado : 16:19:53] ");
    }

    [Fact]
    public void TextoConfiscado_UsaDosLineasComoElVb6()
    {
        var contrato = new ContratoBitacora("004-0741-01998", 240m, 10m, 6, 24m, new DateTime(2014, 9, 15), 240m, new DateTime(2015, 3, 15),
            new DateTime(2014, 9, 15), "HERNALDO", new DateTime(1900, 1, 1, 15, 1, 27));

        ReglasSoporte.TextoConfiscado("America", "A", "110000051101", contrato).Should().Be(
            "[America]  [A]  [Contrato Confiscado por la Policía No: 110000051101]\r\nGenerales del Contrato: \r\n" +
            "[ID del Cliente: 004-0741-01998]  [Capital Prestado: 240] [Interés : 10]  [Plazo : 6] [Interés Mensual : B/. 24.00]  " +
            "[Ultima Fecha de Pago : 15-sep-2014] \r\n[Saldo a Capital : B/. 240.00]  [Vencimiento : 15-mar-2015] [Fecha Creacion : 15-sep-2014]  " +
            "[Creado por: HERNALDO] [Hora de Creado : 15:01:27] ");
    }

    [Fact]
    public void TextoEliminarRetiro_ReproduceElFormatoDelVb6()
    {
        var retiro = new RetiroBitacora("004-0203-00554", new DateTime(2019, 1, 22), 20m, 2m, "Original  ", "004-0203-00554", "004-0203-00554", "daryelis");

        ReglasSoporte.TextoEliminarRetiro("110000059576", retiro).Should().Be(
            "[Fue Eliminado y Devuelto al Inventario el Retiro No: 110000059576] \r\n" +
            "[Cliente: 004-0203-00554] [Fecha de Pago : 22-ene-2019] [Pago a Capital : B/. 20.00] [Pago a Interés : B/. 2.00] [Calidad  : Original] \r\n" +
            "[Id del Retirante  : 004-0203-00554] [Nombre del Retirante  : 004-0203-00554] [Responsable  : daryelis] ");
    }

    [Fact]
    public void Completar_AgregaQuienAutorizaSoloSiNoEsElUsuarioConectado()
    {
        ReglasSoporte.Completar("texto", Ctx("ber", "BER")).Should().Be("texto");
        ReglasSoporte.Completar("texto", Ctx("mary", "soporte")).Should().Be("texto\r\n[Autorizado por: soporte]");
        ReglasSoporte.Completar(new string('x', 7000), Ctx("ber", "ber")).Should().HaveLength(6000);
    }

    [Fact]
    public void Fecha_UsaMesesEnEspanolYMinusculas()
    {
        ReglasSoporte.Fecha(new DateTime(2019, 12, 2)).Should().Be("02-dic-2019");
        ReglasSoporte.Fecha(null).Should().BeEmpty();
        ReglasSoporte.Dinero(1234.5m).Should().Be("B/. 1,234.50");
    }

    // ---------------- Ajustes de caja ----------------

    [Fact]
    public void Ajustes_TienenElSentidoDeLaCaja()
    {
        ReglasSoporte.AjusteEliminarContrato(100m).Tipo.Should().Be(TiposAjuste.Aumenta);
        ReglasSoporte.AjusteEliminarPago(10m).Tipo.Should().Be(TiposAjuste.Disminuye);
        ReglasSoporte.AjusteEliminarRetiro(10m).Tipo.Should().Be(TiposAjuste.Disminuye);
        ReglasSoporte.AjusteEliminarCopia(1m).Tipo.Should().Be(TiposAjuste.Disminuye);
        ReglasSoporte.AjusteEliminarMovimientoManual("rd", 5m).Tipo.Should().Be(TiposAjuste.Aumenta);
        ReglasSoporte.AjusteEliminarMovimientoManual("DD", 5m).Tipo.Should().Be(TiposAjuste.Disminuye);
        ReglasSoporte.AjusteRevertirAnulacion(50m).Tipo.Should().Be(TiposAjuste.Disminuye);
    }

    [Fact]
    public void AjustePorDiferencia_EsNuloSinCambioYSiemprePositivo()
    {
        ReglasSoporte.AjustePorDiferencia(0m, "Pago").Should().BeNull();

        var sube = ReglasSoporte.AjustePorDiferencia(15m, "Pago")!;
        sube.Tipo.Should().Be(TiposAjuste.Aumenta);
        sube.Monto.Should().Be(15m);

        var baja = ReglasSoporte.AjustePorDiferencia(-20m, "Contrato")!;
        baja.Tipo.Should().Be(TiposAjuste.Disminuye);
        baja.Monto.Should().Be(20m);
    }

    [Theory]
    [InlineData("AI", 1)]
    [InlineData("ap", 1)]
    [InlineData("MR", 1)]
    [InlineData("IR", 1)]
    [InlineData("CR", 1)]
    [InlineData("DD", 1)]
    [InlineData("EN", -1)]
    [InlineData("EA", -1)]
    [InlineData("RD", -1)]
    [InlineData("AC", 0)]
    [InlineData("T+", 0)]
    public void SignoCaja_SigueAlSpDeReconstruccion(string codigo, int signo) =>
        ReglasSoporte.SignoCaja(codigo).Should().Be(signo);

    // ---------------- Reconstrucción ----------------

    [Fact]
    public void CalcularReconstruccion_EncadenaElFinalDeCadaSesionConElInicialDeLaSiguiente()
    {
        var d1 = new DateTime(2026, 11, 16);
        var d2 = new DateTime(2026, 11, 17);
        var d3 = new DateTime(2026, 11, 18);
        var sesiones = new[]
        {
            new SesionReconstruccion(d1, 50m, 100m, false),
            new SesionReconstruccion(d2, 999m, 999m, false),
            new SesionReconstruccion(d3, 0m, null, true),
        };
        var totales = new Dictionary<DateTime, TotalesDia>
        {
            [d2] = new(50m, 20m),
            [d3] = new(10m, 0m),
        };

        var r = ReglasSoporte.CalcularReconstruccion(sesiones, totales, d2);

        r.Should().HaveCount(2);
        r[0].InicialNuevo.Should().Be(100m);
        r[0].FinalNuevo.Should().Be(130m);
        r[1].InicialNuevo.Should().Be(130m);
        r[1].FinalNuevo.Should().Be(140m);
        r[1].Abierta.Should().BeTrue();
    }

    [Fact]
    public void CalcularReconstruccion_ConservaElInicialSiNoHayFinalAnterior()
    {
        var d1 = new DateTime(2026, 11, 16);
        var d2 = new DateTime(2026, 11, 17);
        var sesiones = new[]
        {
            new SesionReconstruccion(d1, 50m, null, false),
            new SesionReconstruccion(d2, 70m, 70m, false),
        };

        var r = ReglasSoporte.CalcularReconstruccion(sesiones, new Dictionary<DateTime, TotalesDia>(), d2);

        r.Single().InicialNuevo.Should().Be(70m);
        r.Single().FinalNuevo.Should().Be(70m);

        var sinAnterior = ReglasSoporte.CalcularReconstruccion([sesiones[1]], new Dictionary<DateTime, TotalesDia> { [d2] = new(5m, 0m) }, d1);
        sinAnterior.Single().InicialNuevo.Should().Be(70m);
        sinAnterior.Single().FinalNuevo.Should().Be(75m);
    }

    // ---------------- Prendas ----------------

    [Fact]
    public void ValidarPrendas_GrupoNoPrendarioSoloExigeDescripcion()
    {
        var act = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Televisor", null, null, null)], false, true, false);
        act.Should().NotThrow();
    }

    [Fact]
    public void ValidarPrendas_TrabajandoKilatesExigeKilateYPeso()
    {
        var incompleta = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Anillo", 14m, null, null)], true, true, false);
        incompleta.Should().Throw<DomainValidationException>().WithMessage("*kilate y peso*");

        var soloDescripcion = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Anillo", null, null, null)], true, true, false);
        soloDescripcion.Should().Throw<DomainValidationException>().WithMessage("*descripción válida*");

        var completa = () => ReglasSoporte.ValidarPrendas(
            [new PrendaValidacion("Anillo", 14m, 2.3m, null), new PrendaValidacion("Estuche", null, null, null)], true, true, false);
        completa.Should().NotThrow();
    }

    [Fact]
    public void ValidarPrendas_ConRelojExigeCodigoDeReloj()
    {
        var sinReloj = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Reloj", null, 10m, null)], true, false, true);
        sinReloj.Should().Throw<DomainValidationException>();

        var conReloj = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Reloj", null, null, 3)], true, false, true);
        conReloj.Should().NotThrow();
    }

    [Fact]
    public void ValidarPrendas_PrendarioSinKilatesNiRelojExigePeso()
    {
        var conPeso = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("Cadena", null, 4m, null)], true, false, false);
        conPeso.Should().NotThrow();

        var sinDescripcion = () => ReglasSoporte.ValidarPrendas([new PrendaValidacion("", null, 4m, null)], true, false, false);
        sinDescripcion.Should().Throw<DomainValidationException>().WithMessage("*no tiene descripción*");
    }

    // ---------------- Fechas y cálculos ----------------

    [Fact]
    public void Vencimiento_SumaElPlazoConservandoElDiaDeCreacion()
    {
        ReglasSoporte.Vencimiento(new DateTime(2014, 9, 15), new DateTime(2014, 9, 15), 6).Should().Be(new DateTime(2015, 3, 15));
        ReglasSoporte.Vencimiento(new DateTime(2026, 1, 31), new DateTime(2026, 1, 31), 1).Should().Be(new DateTime(2026, 2, 28));
        ReglasSoporte.Vencimiento(new DateTime(2026, 1, 31), new DateTime(2026, 2, 28), 1).Should().Be(new DateTime(2026, 3, 31));
    }

    [Fact]
    public void RecalcularPago_EsProporcionalALasCuotas()
    {
        var (interes, pagadoHasta) = ReglasSoporte.RecalcularPago(4m, 16m, new DateTime(2019, 12, 21), new DateTime(2019, 8, 21), 2m);

        interes.Should().Be(8m);
        pagadoHasta.Should().Be(new DateTime(2019, 10, 21));
    }

    [Fact]
    public void NormalizarCedula_QuitaEspaciosYPasaAMayusculas() =>
        ReglasSoporte.NormalizarCedula(" 8-123- 456 pe ").Should().Be("8-123-456PE");
}
