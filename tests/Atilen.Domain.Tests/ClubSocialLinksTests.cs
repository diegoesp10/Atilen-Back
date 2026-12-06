using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Tests;

// La web y las redes del club: valen el enlace del perfil (con o sin https://) o solo el usuario, y se guardan en la
// dirección https de cada red. Nada de http, de otros dominios ni de enlaces que no son un perfil.
public class ClubSocialLinksTests
{
    [Theory]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com/CD.Vallobin/?igsh=abc123", "https://www.instagram.com/cd.vallobin")]
    [InlineData(SocialNetwork.Instagram, "instagram.com/cdvallobin", "https://www.instagram.com/cdvallobin")]
    [InlineData(SocialNetwork.Instagram, "@cdvallobin", "https://www.instagram.com/cdvallobin")]
    [InlineData(SocialNetwork.Instagram, "  cd_vallobin  ", "https://www.instagram.com/cd_vallobin")]
    [InlineData(SocialNetwork.X, "https://twitter.com/CDVallobin", "https://x.com/CDVallobin")]
    [InlineData(SocialNetwork.X, "https://x.com/CDVallobin?s=21", "https://x.com/CDVallobin")]
    [InlineData(SocialNetwork.X, "@CDVallobin", "https://x.com/CDVallobin")]
    [InlineData(SocialNetwork.Facebook, "https://m.facebook.com/cdvallobin", "https://www.facebook.com/cdvallobin")]
    [InlineData(SocialNetwork.Facebook, "https://www.facebook.com/profile.php?id=100064123456789&ref=share", "https://www.facebook.com/profile.php?id=100064123456789")]
    [InlineData(SocialNetwork.Facebook, "facebook.com/groups/penavallobin", "https://www.facebook.com/groups/penavallobin")]
    [InlineData(SocialNetwork.Facebook, "CD.Vallobin", "https://www.facebook.com/CD.Vallobin")]
    [InlineData(SocialNetwork.TikTok, "https://www.tiktok.com/@CDVallobin?lang=es", "https://www.tiktok.com/@cdvallobin")]
    [InlineData(SocialNetwork.TikTok, "@cdvallobin", "https://www.tiktok.com/@cdvallobin")]
    [InlineData(SocialNetwork.YouTube, "https://www.youtube.com/@CDVallobin/videos", "https://www.youtube.com/@CDVallobin")]
    [InlineData(SocialNetwork.YouTube, "youtube.com/channel/UC1234567890abcdefghij_-", "https://www.youtube.com/channel/UC1234567890abcdefghij_-")]
    [InlineData(SocialNetwork.YouTube, "https://m.youtube.com/c/CDVallobin", "https://www.youtube.com/c/CDVallobin")]
    [InlineData(SocialNetwork.YouTube, "@CDVallobin", "https://www.youtube.com/@CDVallobin")]
    [InlineData(SocialNetwork.Website, "https://WWW.CDVallobin.es/", "https://www.cdvallobin.es")]
    [InlineData(SocialNetwork.Website, "www.cdvallobin.es/escuela?temporada=2026#inicio", "https://www.cdvallobin.es/escuela?temporada=2026")]
    public void A_profile_link_or_a_user_name_is_saved_as_the_https_address_of_the_network(SocialNetwork network, string input, string expected) =>
        Assert.Equal(expected, SocialLinks.Normalize(network, input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_written_is_nothing_saved(string? input)
    {
        foreach (var network in SocialLinks.All)
            Assert.Equal(new SocialLinkCheck(null, null), SocialLinks.Check(network, input));
    }

    [Theory]
    [InlineData(SocialNetwork.Instagram, "http://www.instagram.com/cdvallobin")]
    [InlineData(SocialNetwork.Website, "http://www.cdvallobin.es")]
    [InlineData(SocialNetwork.Website, "ftp://www.cdvallobin.es")]
    [InlineData(SocialNetwork.YouTube, "javascript://www.youtube.com/@club")]
    public void Only_https_is_accepted(SocialNetwork network, string input) =>
        Assert.Equal(ErrorCode.ClubSocialLinkHttps, SocialLinks.Check(network, input).Error);

    [Theory]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com.evil.test/cdvallobin")]
    [InlineData(SocialNetwork.Instagram, "https://www.facebook.com/cdvallobin")]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com/p/C0d1g0")]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com/explore")]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com/")]
    [InlineData(SocialNetwork.Instagram, "cd vallobin")]
    [InlineData(SocialNetwork.Instagram, "https://usuario:clave@www.instagram.com/cdvallobin")]
    [InlineData(SocialNetwork.Instagram, "https://www.instagram.com:8443/cdvallobin")]
    [InlineData(SocialNetwork.X, "https://x.com/un_usuario_demasiado_largo")]
    [InlineData(SocialNetwork.X, "https://x.com/CDVallobin/status/123")]
    [InlineData(SocialNetwork.X, "https://x.com/home")]
    [InlineData(SocialNetwork.Facebook, "https://www.facebook.com/sharer/sharer.php?u=https://atilen.com")]
    [InlineData(SocialNetwork.Facebook, "https://www.facebook.com/profile.php")]
    [InlineData(SocialNetwork.TikTok, "https://www.tiktok.com/cdvallobin")]
    [InlineData(SocialNetwork.TikTok, "https://www.tiktok.com/@cdvallobin/video/123")]
    [InlineData(SocialNetwork.YouTube, "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData(SocialNetwork.YouTube, "https://youtu.be/dQw4w9WgXcQ")]
    [InlineData(SocialNetwork.YouTube, "https://www.youtube.com/channel/no-es-un-canal")]
    [InlineData(SocialNetwork.YouTube, "<script>alert(1)</script>")]
    public void Anything_that_is_not_a_profile_of_that_network_is_refused(SocialNetwork network, string input) =>
        Assert.Equal(ErrorCode.ClubSocialLinkInvalid, SocialLinks.Check(network, input).Error);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://localhost/club")]
    [InlineData("https://192.168.1.10/club")]
    [InlineData("mi club")]
    [InlineData("club")]
    public void The_club_website_needs_a_real_address(string input) =>
        Assert.Equal(ErrorCode.ClubWebsiteInvalid, SocialLinks.Check(SocialNetwork.Website, input).Error);

    [Fact]
    public void A_link_longer_than_the_column_is_refused()
    {
        var longPath = "https://www.cdvallobin.es/" + new string('a', SocialLinks.MaxUrlLength);

        Assert.Equal(ErrorCode.ClubWebsiteInvalid, SocialLinks.Check(SocialNetwork.Website, longPath).Error);
    }

    [Fact]
    public void The_error_says_which_network_failed()
    {
        var error = Assert.Throws<DomainException>(() => ClubSocialLinks.Create(null, null, null, null, "https://www.tiktok.com/sin-arroba", null));

        Assert.Equal(ErrorCode.ClubSocialLinkInvalid, error.Code);
        Assert.Contains("TikTok", error.Message);
    }

    [Fact]
    public void The_club_starts_without_links_and_replaces_all_of_them_at_once()
    {
        var club = Club.Register(Guid.NewGuid(), "CD Vallobín", TestData.Now);
        Assert.True(club.SocialLinks.IsEmpty);

        club.SetSocialLinks(ClubSocialLinks.Create("www.cdvallobin.es", "@cdvallobin", null, null, null, "@CDVallobin"));
        Assert.False(club.SocialLinks.IsEmpty);
        Assert.Equal("https://www.cdvallobin.es", club.SocialLinks.Of(SocialNetwork.Website));
        Assert.Equal("https://www.instagram.com/cdvallobin", club.SocialLinks.Instagram);
        Assert.Equal("https://www.youtube.com/@CDVallobin", club.SocialLinks.YouTube);
        Assert.Null(club.SocialLinks.X);

        club.SetSocialLinks(ClubSocialLinks.Create(null, null, "@CDVallobin", null, null, null));
        Assert.Null(club.SocialLinks.Instagram);
        Assert.Equal("https://x.com/CDVallobin", club.SocialLinks.X);

        club.SetSocialLinks(ClubSocialLinks.Empty());
        Assert.True(club.SocialLinks.IsEmpty);
    }
}
