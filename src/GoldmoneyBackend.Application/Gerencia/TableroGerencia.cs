using GoldmoneyBackend.Application.Common.Interfaces;
using GoldmoneyBackend.Application.Empenios.Vencidos;
using GoldmoneyBackend.Domain.Common;
using MediatR;

namespace GoldmoneyBackend.Application.Gerencia;

public sealed record GetTableroGerenciaQuery(string CodigoEmpresa) : IRequest<TableroGerenciaDto>;

public sealed class GetTableroGerenciaQueryHandler(
    IContratosVencidosRepository contratos,
    ITableroGerenciaReadService lecturas)
    : IRequestHandler<GetTableroGerenciaQuery, TableroGerenciaDto>
{
    public async Task<TableroGerenciaDto> Handle(GetTableroGerenciaQuery request, CancellationToken cancellationToken)
    {
        var empresa = request.CodigoEmpresa?.Trim();
        if (string.IsNullOrEmpty(empresa))
            throw new DomainValidationException("Estimado usuario, no ha seleccionado una empresa.");

        var leido = await contratos.GetContextoAsync(empresa, cancellationToken);
        var fecha = (leido.FechaSistema ?? DateTime.Today).Date;
        var contexto = leido with { FechaSistema = fecha };

        var activos = await contratos.GetContratosAsync(
            new FiltroContratosVencidos(empresa, null, ModoVencidos.Vencidos, TipoFechaFiltro.Todos, null, null,
                FiltroMeses.Todos, OperadorMeses.Igual, 0),
            cancellationToken);

        var (desde, hasta) = TableroGerencia.RangoActividad(fecha);
        var actividad = await lecturas.GetActividadDiariaAsync(empresa, desde, hasta, cancellationToken);
        var garantia = await lecturas.GetGarantiaAsync(empresa, cancellationToken);

        return TableroGerencia.Construir(
            empresa, contexto, activos.Select(c => ContratosVencidosMapper.ToDto(c, contexto)).ToList(),
            actividad, garantia);
    }
}

/// <summary>Cálculos del cuadro de mando (sin acceso a datos, para poder probarlos).</summary>
public static class TableroGerencia
{
    public const int MesesTendencia = 12;
    public const int MaximoVencidos = 8;

    private static readonly (string Tramo, int Desde, int? Hasta)[] Tramos =
    [
        ("Al día", 0, 0),
        ("1 mes", 1, 1),
        ("2 meses", 2, 2),
        ("3 meses", 3, 3),
        ("4 a 6 meses", 4, 6),
        ("Más de 6 meses", 7, null),
    ];

    /// <summary>Del día 1 de hace 11 meses al día siguiente a la fecha del sistema (exclusivo).</summary>
    public static (DateTime Desde, DateTime Hasta) RangoActividad(DateTime fechaSistema)
    {
        var fecha = fechaSistema.Date;
        return (InicioMes(fecha).AddMonths(-(MesesTendencia - 1)), fecha.AddDays(1));
    }

    public static TableroGerenciaDto Construir(
        string codigoEmpresa,
        ContextoVencimiento contexto,
        IReadOnlyCollection<ContratoVencidoDto> activos,
        IReadOnlyCollection<ActividadDiaDatos> actividad,
        IReadOnlyCollection<GarantiaKilateDatos> garantia)
    {
        var fecha = (contexto.FechaSistema ?? DateTime.Today).Date;
        var vencidos = activos.Where(c => ReglasVencimiento.EstaVencido(c.MesesDebe, c.PlazoPago)).ToList();
        var capital = activos.Sum(c => c.SaldoCapital);

        var cartera = new CarteraTableroDto(
            activos.Count,
            activos.Select(c => c.IdCliente?.Trim()).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count(),
            capital,
            activos.Sum(c => Math.Max(c.SaldoInteres, 0m)),
            activos.Count == 0 ? 0m : Math.Round(capital / activos.Count, 2),
            vencidos.Count,
            vencidos.Sum(c => c.SaldoCapital),
            vencidos.Sum(c => Math.Max(c.SaldoInteres, 0m)));

        var mora = Tramos
            .Select(t =>
            {
                var enTramo = activos.Where(c => EnTramo(c.MesesDebe, t.Desde, t.Hasta)).ToList();
                return new TramoMoraDto(t.Tramo, t.Desde, t.Hasta, enTramo.Count,
                    enTramo.Sum(c => c.SaldoCapital), enTramo.Sum(c => Math.Max(c.SaldoInteres, 0m)));
            })
            .ToList();

        var inicioMes = InicioMes(fecha);
        var inicioAnterior = inicioMes.AddMonths(-1);
        var finAnterior = inicioAnterior.AddDays(
            Math.Min(fecha.Day, DateTime.DaysInMonth(inicioAnterior.Year, inicioAnterior.Month)) - 1);

        var tendencia = Enumerable.Range(0, MesesTendencia)
            .Select(i => inicioMes.AddMonths(i - (MesesTendencia - 1)))
            .Select(mes =>
            {
                var p = Periodo(actividad, mes, mes.AddMonths(1).AddDays(-1));
                return new ActividadMesDto(mes.Year, mes.Month, p.Empenos, p.CapitalPrestado, p.Pagos,
                    p.InteresCobrado, p.CapitalCobrado, p.Retiros, p.Remates, p.Anulados);
            })
            .ToList();

        var mayoresVencidos = vencidos
            .OrderByDescending(c => c.SaldoCapital)
            .ThenByDescending(c => c.MesesDebe)
            .Take(MaximoVencidos)
            .Select(c => new ContratoVencidoTableroDto(c.CodigoEmpresa, c.CodigoGrupo, c.NumeroContrato, c.IdCliente,
                c.Cliente, c.MesesDebe, c.SaldoCapital, Math.Max(c.SaldoInteres, 0m), c.UltimaFechaPago))
            .ToList();

        var porKilate = garantia
            .Where(g => g.Kilates is > 0)
            .GroupBy(g => g.Kilates!.Value)
            .Select(g => new GarantiaKilateDto(g.Key, g.Sum(x => x.Prendas), g.Sum(x => x.Gramos)))
            .OrderBy(g => g.Kilates)
            .ToList();

        return new TableroGerenciaDto(
            codigoEmpresa, fecha, contexto.DiasGracia, cartera, mora,
            new GarantiaTableroDto(garantia.Sum(g => g.Prendas), garantia.Sum(g => g.Gramos),
                garantia.Sum(g => g.PrendasSinPeso), porKilate),
            Periodo(actividad, fecha, fecha),
            Periodo(actividad, inicioMes, fecha),
            Periodo(actividad, inicioAnterior, finAnterior),
            tendencia,
            mayoresVencidos);
    }

    /// <summary>Al día incluye a quien pagó por adelantado (meses que debe negativos).</summary>
    private static bool EnTramo(int mesesDebe, int desde, int? hasta) =>
        desde == 0 ? mesesDebe <= 0 : mesesDebe >= desde && (hasta is null || mesesDebe <= hasta);

    private static ActividadPeriodoDto Periodo(IEnumerable<ActividadDiaDatos> actividad, DateTime desde, DateTime hasta)
    {
        var dias = actividad.Where(d => d.Fecha.Date >= desde && d.Fecha.Date <= hasta).ToList();
        return new ActividadPeriodoDto(desde, hasta,
            dias.Sum(d => d.Empenos), dias.Sum(d => d.CapitalPrestado),
            dias.Sum(d => d.Pagos), dias.Sum(d => d.InteresCobrado), dias.Sum(d => d.CapitalCobrado),
            dias.Sum(d => d.Retiros), dias.Sum(d => d.Remates), dias.Sum(d => d.Anulados));
    }

    private static DateTime InicioMes(DateTime fecha) => new(fecha.Year, fecha.Month, 1);
}
