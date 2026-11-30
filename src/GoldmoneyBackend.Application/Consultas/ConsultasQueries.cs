using GoldmoneyBackend.Application.Common.Interfaces;
using MediatR;

namespace GoldmoneyBackend.Application.Consultas;

public sealed record GetConsultaDiariaQuery(TipoConsultaDiaria Tipo, string CodigoEmpresa, DateTime Fecha)
    : IRequest<ConsultaDiariaDto>;

public sealed record GetControlCajaQuery(string CodigoEmpresa, DateTime Fecha, string? Usuario)
    : IRequest<ControlCajaDto>;

public sealed class GetConsultaDiariaQueryHandler(IConsultasReadService service)
    : IRequestHandler<GetConsultaDiariaQuery, ConsultaDiariaDto>
{
    public Task<ConsultaDiariaDto> Handle(GetConsultaDiariaQuery request, CancellationToken cancellationToken) =>
        service.GetConsultaDiariaAsync(request.Tipo, request.CodigoEmpresa, request.Fecha.Date, cancellationToken);
}

public sealed class GetControlCajaQueryHandler(IConsultasReadService service)
    : IRequestHandler<GetControlCajaQuery, ControlCajaDto>
{
    public Task<ControlCajaDto> Handle(GetControlCajaQuery request, CancellationToken cancellationToken) =>
        service.GetControlCajaAsync(request.CodigoEmpresa, request.Fecha.Date, request.Usuario, cancellationToken);
}
