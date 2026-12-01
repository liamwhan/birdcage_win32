namespace Birdcage.Core;

public static class DurationFormatter
{
    public static string Short(double seconds)
    {
        var total = Math.Max(0, (int)seconds);
        var hours = total / 3600;
        var minutes = (total % 3600) / 60;
        var secs = total % 60;

        if (hours > 0)
        {
            return $"{hours}h {minutes}m";
        }

        if (minutes > 0)
        {
            return $"{minutes}m {secs}s";
        }

        return $"{secs}s";
    }

    public static string Short(TimeSpan span) => Short(span.TotalSeconds);

    public static string Countdown(double seconds)
    {
        var total = Math.Max(0, (int)Math.Ceiling(seconds));
        var minutes = total / 60;
        var secs = total % 60;
        return $"{minutes}:{secs:D2}";
    }

    public static string Countdown(TimeSpan span) => Countdown(span.TotalSeconds);
}
