namespace Birdcage.Core;

public static class URLMatcher
{
    public static readonly IReadOnlyList<string> BlockedRootDomains =
    [
        "x.com",
        "twitter.com",
    ];

    public static bool IsBlockedUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        if (scheme is not ("http" or "https"))
        {
            return false;
        }

        return IsBlockedHost(uri.Host);
    }

    /// <summary>
    /// Matches either a full URL (https://x.com/home) or a Chromium/Firefox omnibox
    /// display string where the scheme is omitted (e.g., x.com/home or www.twitter.com).
    /// Rejects search queries containing whitespace.
    /// </summary>
    public static bool IsBlockedOmniboxText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Any(char.IsWhiteSpace))
        {
            return false;
        }

        if (trimmed.Contains("://", StringComparison.Ordinal))
        {
            return IsBlockedUrl(trimmed);
        }

        return IsBlockedUrl("https://" + trimmed);
    }

    public static bool IsBlockedHost(string? rawHost)
    {
        if (string.IsNullOrWhiteSpace(rawHost))
        {
            return false;
        }

        var host = rawHost.Trim().ToLowerInvariant().Trim('.');
        if (host.Length == 0)
        {
            return false;
        }

        foreach (var root in BlockedRootDomains)
        {
            if (host == root || host.EndsWith("." + root, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
