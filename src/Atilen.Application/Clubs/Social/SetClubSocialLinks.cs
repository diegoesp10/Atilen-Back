using FluentValidation;
using FluentValidation.Results;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Clubs.Social;

// Cada red, vacía para quitarla. Vale el enlace del perfil (con o sin https://) o solo el usuario.
public sealed record SetClubSocialLinksCommand(
    string? Website,
    string? Instagram,
    string? X,
    string? Facebook,
    string? TikTok,
    string? YouTube) : ICommand<ClubSocialLinksDto>
{
    public string? Of(SocialNetwork network) => network switch
    {
        SocialNetwork.Website => Website,
        SocialNetwork.Instagram => Instagram,
        SocialNetwork.X => X,
        SocialNetwork.Facebook => Facebook,
        SocialNetwork.TikTok => TikTok,
        SocialNetwork.YouTube => YouTube,
        _ => null,
    };
}

// Los errores van por campo (website, instagram, x, facebook, tikTok, youTube), para que el formulario los ponga debajo de
// cada uno.
internal sealed class SetClubSocialLinksValidator : AbstractValidator<SetClubSocialLinksCommand>
{
    public SetClubSocialLinksValidator() =>
        RuleFor(x => x).Custom((command, context) =>
        {
            foreach (var network in SocialLinks.All)
            {
                if (SocialLinks.Check(network, command.Of(network)).Error is not { } code) continue;
                var label = SocialLinks.Label(network);
                context.AddFailure(new ValidationFailure(network.ToString(), ErrorCatalog.Format(code, label))
                {
                    ErrorCode = code,
                    CustomState = new object[] { label },
                });
            }
        });
}

// Solo la cuenta del club: lo que pone sale en la ficha pública de todos sus equipos.
internal sealed class SetClubSocialLinksHandler(ICurrentUser currentUser, IClubStore clubs, IUnitOfWork unitOfWork)
    : ICommandHandler<SetClubSocialLinksCommand, ClubSocialLinksDto>
{
    public async Task<ClubSocialLinksDto> Handle(SetClubSocialLinksCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        club.SetSocialLinks(ClubSocialLinks.Create(command.Website, command.Instagram, command.X, command.Facebook, command.TikTok, command.YouTube));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ClubSocialLinksDto.From(club.SocialLinks);
    }
}
