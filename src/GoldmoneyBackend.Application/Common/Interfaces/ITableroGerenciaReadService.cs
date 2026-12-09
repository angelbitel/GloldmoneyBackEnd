using GoldmoneyBackend.Application.Gerencia;

namespace GoldmoneyBackend.Application.Common.Interfaces;

/// <summary>Lecturas agregadas para el cuadro de mando de gerencia.</summary>
public interface ITableroGerenciaReadService
{
    /// <summary>Actividad por día de la empresa en [desde, hasta).</summary>
    Task<IReadOnlyList<ActividadDiaDatos>> GetActividadDiariaAsync(
        string codigoEmpresa, DateTime desde, DateTime hasta, CancellationToken cancellationToken);

    /// <summary>Prendas en garantía de los contratos activos, por kilataje.</summary>
    Task<IReadOnlyList<GarantiaKilateDatos>> GetGarantiaAsync(string codigoEmpresa, CancellationToken cancellationToken);
}
