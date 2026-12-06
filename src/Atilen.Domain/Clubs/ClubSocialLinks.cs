using System.Text.RegularExpressions;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Clubs;

public enum SocialNetwork
{
    Website = 1,
    Instagram = 2,
    X = 3,
    Facebook = 4,
    TikTok = 5,
    YouTube = 6,
}

// La web del club y sus redes sociales, que salen en la ficha pública de sus equipos. Se guardan ya en la dirección https
// de cada red (https://www.instagram.com/usuario), la escriba el club como la escriba: el enlace copiado del navegador o de la
// app, con o sin «https://», o solo el usuario («@usuario»).
public sealed class ClubSocialLinks
{
    public string? Website { get; private set; }
    public string? Instagram { get; private set; }
    public string? X { get; private set; }
    public string? Facebook { get; private set; }
    public string? TikTok { get; private set; }
    public string? YouTube { get; private set; }

    private ClubSocialLinks() { }

    public static ClubSocialLinks Empty() => new();

    public static ClubSocialLinks Create(string? website, string? instagram, string? x, string? facebook, string? tikTok, string? youTube) =>
        new()
        {
            Website = SocialLinks.Normalize(SocialNetwork.Website, website),
            Instagram = SocialLinks.Normalize(SocialNetwork.Instagram, instagram),
            X = SocialLinks.Normalize(SocialNetwork.X, x),
            Facebook = SocialLinks.Normalize(SocialNetwork.Facebook, facebook),
            TikTok = SocialLinks.Normalize(SocialNetwork.TikTok, tikTok),
            YouTube = SocialLinks.Normalize(SocialNetwork.YouTube, youTube),
        };

    public bool IsEmpty => Website is null && Instagram is null && X is null && Facebook is null && TikTok is null && YouTube is null;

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

// Resultado de comprobar un enlace: la dirección con la que se guarda (null si estaba vacío) o el código del error.
public readonly record struct SocialLinkCheck(string? Url, string? Error)
{
    public bool IsValid => Error is null;
}

public static partial class SocialLinks
{
    public const int MaxUrlLength = 300;
    private const int MaxInputLength = 500;

    public static IReadOnlyList<SocialNetwork> All { get; } = Enum.GetValues<SocialNetwork>();

    public static string Label(SocialNetwork network) => network switch
    {
        SocialNetwork.Website => "la web del club",
        SocialNetwork.Instagram => "Instagram",
        SocialNetwork.X => "X",
        SocialNetwork.Facebook => "Facebook",
        SocialNetwork.TikTok => "TikTok",
        SocialNetwork.YouTube => "YouTube",
        _ => network.ToString(),
    };

    public static string? Normalize(SocialNetwork network, string? input)
    {
        var check = Check(network, input);
        return check.Error is { } error ? throw new DomainException(error, Label(network)) : check.Url;
    }

    public static SocialLinkCheck Check(SocialNetwork network, string? input)
    {
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text)) return new(null, null);
        if (text.Length > MaxInputLength || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return Invalid(network);

        string? url;
        if (text.Contains("://", StringComparison.Ordinal))
        {
            // Solo https: ni http ni ningún otro esquema.
            if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return new(null, ErrorCode.ClubSocialLinkHttps);
            url = FromUrl(network, text);
        }
        else if (network == SocialNetwork.Website || text.Contains('/') || Hosts(network).Any(h => text.StartsWith(h, StringComparison.OrdinalIgnoreCase)))
            url = FromUrl(network, "https://" + text);
        else
            url = FromHandle(network, text.StartsWith('@') ? text[1..] : text);

        return url is null || url.Length > MaxUrlLength ? Invalid(network) : new(url, null);
    }

    private static SocialLinkCheck Invalid(SocialNetwork network) =>
        new(null, network == SocialNetwork.Website ? ErrorCode.ClubWebsiteInvalid : ErrorCode.ClubSocialLinkInvalid);

    private static string[] Hosts(SocialNetwork network) => network switch
    {
        SocialNetwork.Instagram => ["instagram.com", "www.instagram.com", "m.instagram.com"],
        SocialNetwork.X => ["x.com", "www.x.com", "mobile.x.com", "twitter.com", "www.twitter.com", "mobile.twitter.com"],
        SocialNetwork.Facebook => ["facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com", "es-es.facebook.com", "fb.com", "www.fb.com"],
        SocialNetwork.TikTok => ["tiktok.com", "www.tiktok.com", "m.tiktok.com"],
        SocialNetwork.YouTube => ["youtube.com", "www.youtube.com", "m.youtube.com"],
        _ => [],
    };

    private static string? FromUrl(SocialNetwork network, string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns
            || !uri.Host.Contains('.')
            || uri.Host.EndsWith('.'))
            return null;

        if (network == SocialNetwork.Website)
        {
            // La dirección tal cual, sin el ancla (#…) y sin la barra final de la portada.
            var website = uri.GetLeftPart(UriPartial.Query);
            return uri.AbsolutePath == "/" && uri.Query.Length == 0 ? website.TrimEnd('/') : website;
        }

        if (!Hosts(network).Contains(uri.Host)) return null;
        var path = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        return network switch
        {
            SocialNetwork.Instagram when path.Length == 1 => FromHandle(network, path[0]),
            SocialNetwork.X when path.Length == 1 => FromHandle(network, path[0]),
            SocialNetwork.TikTok when path.Length == 1 && path[0].StartsWith('@') => FromHandle(network, path[0][1..]),
            SocialNetwork.Facebook => FacebookFromPath(path, uri.Query),
            SocialNetwork.YouTube => YouTubeFromPath(path),
            _ => null,
        };
    }

    private static string? FromHandle(SocialNetwork network, string handle) => network switch
    {
        SocialNetwork.Instagram when InstagramUser().IsMatch(handle) && !InstagramReserved.Contains(handle) =>
            $"https://www.instagram.com/{handle.ToLowerInvariant()}",
        SocialNetwork.X when XUser().IsMatch(handle) && !XReserved.Contains(handle) => $"https://x.com/{handle}",
        SocialNetwork.TikTok when TikTokUser().IsMatch(handle) => $"https://www.tiktok.com/@{handle.ToLowerInvariant()}",
        SocialNetwork.Facebook when FacebookUser().IsMatch(handle) && !FacebookReserved.Contains(handle) => $"https://www.facebook.com/{handle}",
        SocialNetwork.YouTube when YouTubeHandle().IsMatch(handle) => $"https://www.youtube.com/@{handle}",
        _ => null,
    };

    // facebook.com/usuario, facebook.com/profile.php?id=123 y facebook.com/groups/grupo.
    private static string? FacebookFromPath(string[] path, string query)
    {
        if (path is ["profile.php"])
        {
            var id = ProfileId().Match(query);
            return id.Success ? $"https://www.facebook.com/profile.php?id={id.Groups[1].Value}" : null;
        }

        if (path is ["groups", var group]) return Slug().IsMatch(group) ? $"https://www.facebook.com/groups/{group}" : null;
        return path is [var user] ? FromHandle(SocialNetwork.Facebook, user) : null;
    }

    // youtube.com/@canal, /channel/UC…, /c/nombre y /user/nombre; con o sin la pestaña del canal (/videos, /shorts…).
    private static string? YouTubeFromPath(string[] path)
    {
        if (path.Length == 0) return null;
        var rest = path[0].StartsWith('@') ? path[1..] : path.Length >= 2 ? path[2..] : [];
        if (rest.Length > 1 || (rest.Length == 1 && !YouTubeTabs.Contains(rest[0]))) return null;

        return path switch
        {
            [var handle, ..] when handle.StartsWith('@') => FromHandle(SocialNetwork.YouTube, handle[1..]),
            ["channel", var id, ..] when YouTubeChannel().IsMatch(id) => $"https://www.youtube.com/channel/{id}",
            ["c" or "user", var name, ..] when Slug().IsMatch(name) => $"https://www.youtube.com/{path[0]}/{name}",
            _ => null,
        };
    }

    private static readonly HashSet<string> InstagramReserved = new(StringComparer.OrdinalIgnoreCase)
        { "explore", "accounts", "p", "reel", "reels", "stories", "direct", "tv", "about", "developer", "legal", "web" };

    private static readonly HashSet<string> XReserved = new(StringComparer.OrdinalIgnoreCase)
        { "home", "explore", "search", "i", "intent", "share", "settings", "notifications", "messages", "hashtag", "login", "signup", "tos", "privacy" };

    private static readonly HashSet<string> FacebookReserved = new(StringComparer.OrdinalIgnoreCase)
        { "profile.php", "groups", "pages", "events", "watch", "share", "sharer", "sharer.php", "login", "login.php", "home.php", "marketplace", "gaming", "help", "policies", "privacy" };

    private static readonly HashSet<string> YouTubeTabs = new(StringComparer.OrdinalIgnoreCase)
        { "featured", "videos", "shorts", "streams", "playlists", "community", "about", "posts" };

    [GeneratedRegex("^[A-Za-z0-9._]{1,30}$")]
    private static partial Regex InstagramUser();

    [GeneratedRegex("^[A-Za-z0-9_]{1,15}$")]
    private static partial Regex XUser();

    [GeneratedRegex("^[A-Za-z0-9._]{2,24}$")]
    private static partial Regex TikTokUser();

    [GeneratedRegex("^[A-Za-z0-9.-]{1,80}$")]
    private static partial Regex FacebookUser();

    [GeneratedRegex(@"(?:^\?|&)id=(\d{1,20})(?:&|$)")]
    private static partial Regex ProfileId();

    [GeneratedRegex("^[A-Za-z0-9._-]{3,30}$")]
    private static partial Regex YouTubeHandle();

    [GeneratedRegex("^UC[A-Za-z0-9_-]{22}$")]
    private static partial Regex YouTubeChannel();

    [GeneratedRegex("^[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex Slug();
}
