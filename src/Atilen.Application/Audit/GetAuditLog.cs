using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using FluentValidation;

namespace Atilen.Application.Audit;

public sealed record GetAuditLogQuery(
    [property: Description("Desde ese día (hora de España), incluido.")]
    DateOnly? From = null,
    [property: Description("Hasta ese día (hora de España), incluido.")]
    DateOnly? To = null,
    AuditAction? Action = null,
    AuditActorKind? ActorKind = null,
    Guid? ClubId = null,
    [property: Description("Texto en el resumen, en el autor o en el detalle.")]
    string? Search = null,
    int Page = 1,
    int PageSize = 50) : IQuery<AuditLogDto>;

internal sealed class GetAuditLogValidator : AbstractValidator<GetAuditLogQuery>
{
    public GetAuditLogValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithName("Página");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200).WithName("Tamaño de página");
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From is not null && x.To is not null).WithName("Hasta");
        RuleFor(x => x.Search).MaximumLength(100).WithName("Texto");
    }
}

internal sealed class GetAuditLogHandler(IAuditReports reports, IClubStore clubs) : IQueryHandler<GetAuditLogQuery, AuditLogDto>
{
    public async Task<AuditLogDto> Handle(GetAuditLogQuery query, CancellationToken cancellationToken)
    {
        var filter = new AuditFilter(
            query.From is { } from ? SpainTime.StartOfDay(from) : null,
            query.To is { } to ? SpainTime.StartOfDay(to.AddDays(1)) : null,
            query.Action,
            query.ActorKind,
            query.ClubId,
            string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim());
        var page = await reports.SearchAsync(filter, (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);

        var clubIds = await reports.ClubIdsAsync(cancellationToken);
        var names = (await clubs.GetByIdsAsync(clubIds, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);

        var entries = page.Entries.Select(e => new AuditEntryDto(
            e.Id, e.OccurredAt, e.Action, AuditTexts.Label(e.Action), e.ActorKind, AuditTexts.Label(e.ActorKind), e.ActorName,
            e.ClubId, e.ClubId is { } clubId ? names.GetValueOrDefault(clubId) : null, e.Summary, e.Detail)).ToList();
        var actions = AuditTexts.All.Select(a => new AuditActionOptionDto(a, AuditTexts.Label(a), AuditTexts.Group(a))).ToList();
        var clubOptions = names.Select(n => new AuditClubDto(n.Key, n.Value))
            .OrderBy(c => c.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es-ES"), ignoreCase: true))
            .ToList();
        return new AuditLogDto(entries, page.Total, query.Page, query.PageSize, actions, clubOptions);
    }
}
