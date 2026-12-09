using System.Reflection;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Clubs;
using Atilen.Application.Clubs.Social;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests;

// Las redes sociales del club: solo la cuenta del club las pone (ni el cuerpo técnico ni los jugadores), los errores salen
// por campo y lo público solo las lleva si el club ha puesto alguna.
public class ClubSocialLinksTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_club_saves_its_links_already_normalized_and_can_clear_them()
    {
        var club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
        var saves = new CountingSaves();
        var handler = new SetClubSocialLinksHandler(new User(club.UserId, AccountType.Club), Clubs(club), saves);

        var saved = await handler.Handle(new SetClubSocialLinksCommand(
            "www.cdvallobin.es", "@cdvallobin", "https://twitter.com/CDVallobin", null, "  ", "https://www.youtube.com/@CDVallobin"), default);

        Assert.Equal(new ClubSocialLinksDto(
            "https://www.cdvallobin.es", "https://www.instagram.com/cdvallobin", "https://x.com/CDVallobin", null, null,
            "https://www.youtube.com/@CDVallobin"), saved);
        Assert.Equal(saved, ClubSocialLinksDto.From(club.SocialLinks));
        Assert.Equal(1, saves.Count);

        var cleared = await handler.Handle(new SetClubSocialLinksCommand(null, null, null, null, null, null), default);
        Assert.Equal(new ClubSocialLinksDto(null, null, null, null, null, null), cleared);
        Assert.True(club.SocialLinks.IsEmpty);
    }

    [Theory]
    [InlineData(AccountType.Coach)]
    [InlineData(AccountType.Player)]
    public async Task Coaches_and_players_cannot_set_club_links(AccountType type)
    {
        var club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
        var handler = new SetClubSocialLinksHandler(new User(Guid.NewGuid(), type), Clubs(club), new CountingSaves());

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            handler.Handle(new SetClubSocialLinksCommand(null, "@cdvallobin", null, null, null, null), default));

        Assert.Equal(ErrorCode.AuthClubAccountRequired, error.Code);
        Assert.True(club.SocialLinks.IsEmpty);
    }

    [Fact]
    public async Task Each_wrong_link_comes_back_under_its_own_field_and_nothing_is_saved()
    {
        var club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
        var saves = new CountingSaves();
        var handler = new ValidatingCommandHandler<SetClubSocialLinksCommand, ClubSocialLinksDto>(
            new SetClubSocialLinksHandler(new User(club.UserId, AccountType.Club), Clubs(club), saves),
            [new SetClubSocialLinksValidator()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() => handler.Handle(new SetClubSocialLinksCommand(
            "http://www.cdvallobin.es", "@cdvallobin", null, "https://www.instagram.com/cdvallobin", null, "https://youtu.be/abc"), default));

        var byField = error.Errors.ToDictionary(e => e.PropertyName, e => e.ErrorCode);
        Assert.Equal(new Dictionary<string, string>
        {
            ["Website"] = ErrorCode.ClubSocialLinkHttps,
            ["Facebook"] = ErrorCode.ClubSocialLinkInvalid,
            ["YouTube"] = ErrorCode.ClubSocialLinkInvalid,
        }, byField);
        Assert.Contains("Facebook", error.Errors.Single(e => e.PropertyName == "Facebook").ErrorMessage);
        Assert.Equal(0, saves.Count);
        Assert.True(club.SocialLinks.IsEmpty);
    }

    [Fact]
    public void The_public_view_only_carries_the_links_when_the_club_has_any()
    {
        Assert.Null(ClubSocialLinksDto.OrNull(null));
        Assert.Null(ClubSocialLinksDto.OrNull(ClubSocialLinks.Empty()));

        var links = ClubSocialLinksDto.OrNull(ClubSocialLinks.Create(null, null, null, null, "@cdvallobin", null));
        Assert.Equal(new ClubSocialLinksDto(null, null, null, null, "https://www.tiktok.com/@cdvallobin", null), links);
    }

    [LocalSqlFact]
    public async Task The_links_are_saved_replaced_and_cleared_in_sql()
    {
        // Base creada solo para esta prueba; nunca usa ni borra la base de desarrollo.
        var database = $"Atilen_ClubSocialLinks_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var setup = new AppDbContext(options);
        try
        {
            await setup.Database.MigrateAsync();
            var club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
            setup.Clubs.Add(club);
            await setup.SaveChangesAsync();

            await using (var read = new AppDbContext(options))
                Assert.True((await read.Clubs.SingleAsync(c => c.Id == club.Id)).SocialLinks.IsEmpty);

            await using (var write = new AppDbContext(options))
            {
                var stored = await write.Clubs.SingleAsync(c => c.Id == club.Id);
                stored.SetSocialLinks(ClubSocialLinks.Create("cdvallobin.es", "@cdvallobin", null, "cdvallobin", null, null));
                await write.SaveChangesAsync();
            }

            await using (var write = new AppDbContext(options))
            {
                var stored = await write.Clubs.SingleAsync(c => c.Id == club.Id);
                Assert.Equal("https://www.instagram.com/cdvallobin", stored.SocialLinks.Instagram);
                stored.SetSocialLinks(ClubSocialLinks.Create(null, null, "@CDVallobin", "cdvallobin", null, null));
                await write.SaveChangesAsync();
            }

            await using (var read = new AppDbContext(options))
            {
                var links = (await read.Clubs.SingleAsync(c => c.Id == club.Id)).SocialLinks;
                Assert.Equal(new ClubSocialLinksDto(null, null, "https://x.com/CDVallobin", "https://www.facebook.com/cdvallobin", null, null), ClubSocialLinksDto.From(links));
                read.Clubs.Single(c => c.Id == club.Id).SetSocialLinks(ClubSocialLinks.Empty());
                await read.SaveChangesAsync();
            }

            await using (var check = new AppDbContext(options))
                Assert.True((await check.Clubs.SingleAsync(c => c.Id == club.Id)).SocialLinks.IsEmpty);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }

    private static IClubStore Clubs(params Club[] clubs) => Stub<IClubStore>((method, args) => method switch
    {
        nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(clubs.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });

    private sealed record User(Guid? UserId, AccountType Type) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public AccountType? AccountType => Type;
        public Guid? PlayerId => null;
        public Guid? CoachId => null;
        public Guid? ClubId => null;
    }

    private sealed class CountingSaves : IUnitOfWork
    {
        public int Count { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Count++;
            return Task.FromResult(1);
        }
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, PlayerInvitationTests.StoreProxy>();
        ((PlayerInvitationTests.StoreProxy)(object)result).Call = call;
        return result;
    }
}
