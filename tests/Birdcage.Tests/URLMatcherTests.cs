using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class URLMatcherTests
{
    [Theory]
    [InlineData("https://x.com")]
    [InlineData("https://x.com/home")]
    [InlineData("https://www.x.com/mrnugget/status/12345")]
    [InlineData("http://mobile.x.com/notifications")]
    [InlineData("https://TWITTER.COM/home")]
    [InlineData("https://api.twitter.com/2/tweets")]
    [InlineData("https://pro.x.com:443/i/decks")]
    public void IsBlockedUrl_MatchesTwitterAndX(string url)
    {
        Assert.True(URLMatcher.IsBlockedUrl(url));
    }

    [Theory]
    [InlineData("https://myx.com")]
    [InlineData("https://nottwitter.com")]
    [InlineData("https://example.com/?ref=https://x.com")]
    [InlineData("https://ampcode.com/threads/123")]
    [InlineData("http://127.0.0.1:48912/blocked")]
    [InlineData("file:///C:/Users/dev/x.com")]
    [InlineData("")]
    [InlineData("not a url")]
    public void IsBlockedUrl_AllowsNonTwitterUrls(string url)
    {
        Assert.False(URLMatcher.IsBlockedUrl(url));
    }

    [Theory]
    [InlineData("x.com")]
    [InlineData("x.com/home")]
    [InlineData("www.x.com/mrnugget")]
    [InlineData("mobile.twitter.com/explore")]
    [InlineData("https://x.com/notifications")]
    public void IsBlockedOmniboxText_MatchesSchemeLessAndFullUrls(string omniboxText)
    {
        Assert.True(URLMatcher.IsBlockedOmniboxText(omniboxText));
    }

    [Theory]
    [InlineData("x.com alternatives")]
    [InlineData("how to block x.com")]
    [InlineData("myx.com/home")]
    [InlineData("127.0.0.1:48912/blocked")]
    [InlineData("")]
    public void IsBlockedOmniboxText_RejectsSearchQueriesAndOtherDomains(string omniboxText)
    {
        Assert.False(URLMatcher.IsBlockedOmniboxText(omniboxText));
    }
}
