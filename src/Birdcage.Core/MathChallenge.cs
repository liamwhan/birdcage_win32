namespace Birdcage.Core;

public sealed record MathChallenge(string Prompt, int Answer)
{
    public bool IsCorrect(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return false;
        }

        return int.TryParse(rawInput.Trim(), out var value) && value == Answer;
    }

    public static MathChallenge Generate(Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        var kind = rng.Next(0, 3);
        switch (kind)
        {
            case 0:
            {
                // Two-digit times single-digit minus/plus two-digit
                var a = rng.Next(23, 69);
                var b = rng.Next(4, 10);
                var c = rng.Next(14, 50);
                var subtract = rng.Next(0, 2) == 0;
                return subtract
                    ? new MathChallenge($"{a} \u00D7 {b} \u2212 {c}", a * b - c)
                    : new MathChallenge($"{a} \u00D7 {b} + {c}", a * b + c);
            }
            case 1:
            {
                // Teens multiplication
                var a = rng.Next(13, 25);
                var b = rng.Next(12, 20);
                return new MathChallenge($"{a} \u00D7 {b}", a * b);
            }
            default:
            {
                // Three-term mental arithmetic
                var a = rng.Next(145, 390);
                var b = rng.Next(47, 139);
                var c = rng.Next(29, 95);
                return new MathChallenge($"{a} \u2212 {b} + {c}", a - b + c);
            }
        }
    }

    public static MathChallenge Generate() => Generate(Random.Shared);
}
