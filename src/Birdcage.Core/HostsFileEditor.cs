using System.Text;

namespace Birdcage.Core;

public static class HostsFileEditor
{
    public const string StartMarker = "# >>> BIRDCAGE-START >>>";
    public const string EndMarker = "# <<< BIRDCAGE-END <<<";

    public static readonly IReadOnlyList<string> BlockedHosts =
    [
        "x.com",
        "www.x.com",
        "mobile.x.com",
        "api.x.com",
        "pro.x.com",
        "tweetdeck.x.com",
        "twitter.com",
        "www.twitter.com",
        "mobile.twitter.com",
        "api.twitter.com",
        "tweetdeck.twitter.com",
        "syndication.twitter.com",
        "abs.twimg.com",
        "pbs.twimg.com",
    ];

    public static bool IsBlocked(string content) =>
        !string.IsNullOrEmpty(content)
        && content.Contains(StartMarker, StringComparison.Ordinal)
        && content.Contains(EndMarker, StringComparison.Ordinal);

    public static string RemovingBlock(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return string.Empty;
        }

        var lineEnding = content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        var lines = normalized.Split('\n');
        var result = new List<string>(lines.Length);
        var skipping = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed == StartMarker)
            {
                skipping = true;
                continue;
            }

            if (skipping)
            {
                if (trimmed == EndMarker)
                {
                    skipping = false;
                }

                continue;
            }

            result.Add(line);
        }

        // Trim extra trailing blank lines left behind by our block while keeping final newline.
        while (result.Count > 1 && result[^1].Length == 0 && result[^2].Length == 0)
        {
            result.RemoveAt(result.Count - 1);
        }

        var joined = string.Join(lineEnding, result);
        if (joined.Length == 0)
        {
            return string.Empty;
        }

        return joined.EndsWith(lineEnding, StringComparison.Ordinal) ? joined : joined + lineEnding;
    }

    public static string ApplyingBlock(string content)
    {
        var lineEnding = string.IsNullOrEmpty(content) || content.Contains("\r\n", StringComparison.Ordinal)
            ? "\r\n"
            : "\n";
        var cleaned = RemovingBlock(content);

        // Windows DNS Client only parses up to 9 hostnames per hosts line,
        // so emit one domain per line for both IPv4 and IPv6.
        var sb = new StringBuilder();
        sb.Append(StartMarker).Append(lineEnding);
        foreach (var host in BlockedHosts)
        {
            sb.Append("127.0.0.1 ").Append(host).Append(lineEnding);
            sb.Append("::1 ").Append(host).Append(lineEnding);
        }

        sb.Append(EndMarker).Append(lineEnding);
        var block = sb.ToString();

        if (cleaned.Length == 0)
        {
            return block;
        }

        var prefix = cleaned.EndsWith(lineEnding, StringComparison.Ordinal)
            ? cleaned
            : cleaned + lineEnding;

        return prefix + lineEnding + block;
    }
}
