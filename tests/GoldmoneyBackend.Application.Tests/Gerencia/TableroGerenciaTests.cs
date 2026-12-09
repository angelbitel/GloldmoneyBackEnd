using FluentAssertions;
using GoldmoneyBackend.Application.Empenios.Vencidos;
using GoldmoneyBackend.Application.Gerencia;

namespace GoldmoneyBackend.Application.Tests.Gerencia;

public sealed class TableroGerenciaTests
{
    private static readonly DateTime Fecha = new(2020, 3, 31);
    private static readonly ContextoVencimiento Contexto = new(Fecha, 5);

    private static ContratoVencidoDto Contrato(string numero, int mesesDebe, decimal capital, decimal interes,
        string? cliente = "8-1-1", int plazo = 6) =>
        new("1", 1, "G", numero, numero, cliente, "Cliente " + numero, 0, mesesDebe, plazo, capital, capital,
            interes, Fecha.AddMonths(-mesesDebe), null, null, null, null);

    private static ActividadDiaDatos Dia(DateTime fecha, int empenos = 0, decimal prestado = 0, decimal interes = 0,
        int retiros = 0) =>
        new(fecha, empenos, prestado, interes > 0 ? 1 : 0, interes, 0, retiros, 0, 0);

    private static TableroGerenciaDto Construir(
        IReadOnlyCollection<ContratoVencidoDto>? activos = null,
        IReadOnlyCollection<ActividadDiaDatos>? actividad = null,
        IReadOnlyCollection<GarantiaKilateDatos>? garantia = null) =>
        TableroGerencia.Construir("1", Contexto, activos ?? [], actividad ?? [], garantia ?? []);

    [Fact]
    public void Cartera_Usa_La_Regla_De_Vencidos_Y_No_Suma_Interes_Negativo()
    {
        var tablero = Construir([
            Contrato("A", -1, 100, -5),
            Contrato("B", 2, 200, 40),
            Contrato("C", 7, 300, 210),
            Contrato("D", 6, 50, 30, cliente: "8-1-2"),
        ]);

        tablero.Cartera.Should().Be(new CarteraTableroDto(4, 2, 650, 280, 162.5m, 1, 300, 210));
    }

    [Fact]
    public void Mora_Agrupa_Por_Meses_Que_Debe_Con_Adelantados_Al_Dia()
    {
        var tablero = Construir([
            Contrato("A", -2, 10, 0),
            Contrato("B", 0, 20, 0),
            Contrato("C", 1, 30, 3),
            Contrato("D", 5, 40, 20),
            Contrato("E", 9, 50, 45),
        ]);

        tablero.Mora.Select(t => (t.Tramo, t.Contratos, t.Capital)).Should().Equal(
            ("Al día", 2, 30m), ("1 mes", 1, 30m), ("2 meses", 0, 0m), ("3 meses", 0, 0m),
            ("4 a 6 meses", 1, 40m), ("Más de 6 meses", 1, 50m));
        tablero.Mora.Sum(t => t.Contratos).Should().Be(5);
    }

    [Fact]
    public void Mayores_Vencidos_Ordena_Por_Capital_Y_Corta_En_Ocho()
    {
        var activos = Enumerable.Range(1, 10).Select(i => Contrato($"V{i}", 7 + i, i * 10, 1)).ToList();
        activos.Add(Contrato("AlDia", 0, 9999, 0));

        var tablero = Construir(activos);

        tablero.MayoresVencidos.Should().HaveCount(TableroGerencia.MaximoVencidos);
        tablero.MayoresVencidos.Select(c => c.NumeroContrato).Should().StartWith(["V10", "V9"]);
        tablero.MayoresVencidos.Should().NotContain(c => c.NumeroContrato == "AlDia");
    }

    [Fact]
    public void Actividad_Separa_Hoy_Mes_Y_Mismo_Periodo_Del_Mes_Anterior()
    {
        var tablero = Construir(actividad: [
            Dia(Fecha, empenos: 2, prestado: 300, interes: 10),
            Dia(new DateTime(2020, 3, 1), empenos: 1, prestado: 100),
            Dia(new DateTime(2020, 2, 29), interes: 7, retiros: 1),
            Dia(new DateTime(2020, 2, 1), empenos: 4, prestado: 400),
            Dia(new DateTime(2020, 1, 31), empenos: 9, prestado: 900),
        ]);

        tablero.Hoy.Should().Be(new ActividadPeriodoDto(Fecha, Fecha, 2, 300, 1, 10, 0, 0, 0, 0));
        tablero.MesEnCurso.Empenos.Should().Be(3);
        tablero.MesEnCurso.CapitalPrestado.Should().Be(400);
        // Marzo 31 → febrero llega solo hasta el 29 (2020 es bisiesto).
        tablero.MesAnteriorMismoPeriodo.Desde.Should().Be(new DateTime(2020, 2, 1));
        tablero.MesAnteriorMismoPeriodo.Hasta.Should().Be(new DateTime(2020, 2, 29));
        tablero.MesAnteriorMismoPeriodo.Empenos.Should().Be(4);
        tablero.MesAnteriorMismoPeriodo.InteresCobrado.Should().Be(7);
        tablero.MesAnteriorMismoPeriodo.Retiros.Should().Be(1);
    }

    [Fact]
    public void Mes_Anterior_Se_Compara_Hasta_El_Mismo_Dia()
    {
        var contexto = new ContextoVencimiento(new DateTime(2020, 1, 8), 5);
        var tablero = TableroGerencia.Construir("1", contexto, [], [
            Dia(new DateTime(2019, 12, 8), empenos: 1),
            Dia(new DateTime(2019, 12, 9), empenos: 5),
        ], []);

        tablero.MesAnteriorMismoPeriodo.Desde.Should().Be(new DateTime(2019, 12, 1));
        tablero.MesAnteriorMismoPeriodo.Hasta.Should().Be(new DateTime(2019, 12, 8));
        tablero.MesAnteriorMismoPeriodo.Empenos.Should().Be(1);
    }

    [Fact]
    public void Tendencia_Trae_Doce_Meses_Hasta_El_Mes_De_La_Fecha_Del_Sistema()
    {
        var tablero = Construir(actividad: [
            Dia(new DateTime(2019, 4, 15), empenos: 1, prestado: 50),
            Dia(new DateTime(2019, 3, 31), empenos: 7),
            Dia(Fecha, empenos: 2),
        ]);

        tablero.Tendencia.Should().HaveCount(12);
        tablero.Tendencia[0].Should().Match<ActividadMesDto>(m => m.Anio == 2019 && m.Mes == 4 && m.Empenos == 1);
        tablero.Tendencia[^1].Should().Match<ActividadMesDto>(m => m.Anio == 2020 && m.Mes == 3 && m.Empenos == 2);
        tablero.Tendencia.Sum(m => m.Empenos).Should().Be(3);
        TableroGerencia.RangoActividad(Fecha).Should().Be((new DateTime(2019, 4, 1), new DateTime(2020, 4, 1)));
    }

    [Fact]
    public void Garantia_Suma_Gramos_Y_Separa_Prendas_Sin_Kilataje()
    {
        var tablero = Construir(garantia: [
            new GarantiaKilateDatos(14, 3, 12.5m, 0),
            new GarantiaKilateDatos(10, 2, 4, 1),
            new GarantiaKilateDatos(null, 4, 0, 4),
            new GarantiaKilateDatos(0, 1, 0, 1),
        ]);

        tablero.Garantia.Prendas.Should().Be(10);
        tablero.Garantia.Gramos.Should().Be(16.5m);
        tablero.Garantia.PrendasSinPeso.Should().Be(6);
        tablero.Garantia.PorKilate.Select(k => k.Kilates).Should().Equal(10m, 14m);
    }
}
