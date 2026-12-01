using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class MathChallengeTests
{
    [Fact]
    public void Generate_ProducesValidChallengesAndEvaluatesAnswers()
    {
        var rng = new Random(42);
        for (var i = 0; i < 50; i++)
        {
            var challenge = MathChallenge.Generate(rng);
            Assert.False(string.IsNullOrWhiteSpace(challenge.Prompt));
            Assert.True(challenge.IsCorrect(challenge.Answer.ToString()));
            Assert.True(challenge.IsCorrect($"  {challenge.Answer} \r\n"));
            Assert.False(challenge.IsCorrect((challenge.Answer + 1).ToString()));
            Assert.False(challenge.IsCorrect("abc"));
            Assert.False(challenge.IsCorrect(string.Empty));
        }
    }
}
