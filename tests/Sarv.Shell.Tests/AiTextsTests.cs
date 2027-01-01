using Sarv.Core.Ai;
using Sarv.Core.Settings;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class AiTextsTests
{
    public AiTextsTests() => ResourceFile.Use();

    [Fact]
    public void Every_state_of_every_AI_says_what_to_do()
    {
        foreach (var connection in new[] { ConnectionIds.ClaudeCode, ConnectionIds.Codex, ConnectionIds.Api })
        {
            Assert.Equal("Ready", AiTexts.State(connection, new(true, null, "2.1")));
            foreach (var failure in Enum.GetValues<AiFailure>())
            {
                Assert.NotEqual("Ready", AiTexts.State(connection, new(false, failure, "x")));
            }
        }

        Assert.Contains("Claude Code", AiTexts.State(ConnectionIds.ClaudeCode, new(false, AiFailure.SignedOut, "")), StringComparison.Ordinal);
        Assert.Contains("Codex", AiTexts.State(ConnectionIds.Codex, new(false, AiFailure.NotInstalled, "")), StringComparison.Ordinal);
        Assert.Contains("key", AiTexts.State(ConnectionIds.Api, new(false, AiFailure.SignedOut, "")), StringComparison.Ordinal);
    }

    /// <summary>The key has one place on the page, and one of the two lists is below it.</summary>
    [Fact]
    public void A_missing_key_is_asked_for_where_its_box_is()
    {
        var missing = new AiStatus(false, AiFailure.SignedOut, "");
        Assert.EndsWith("below.", AiTexts.State(ConnectionIds.Api, missing), StringComparison.Ordinal);
        var above = AiTexts.State(ConnectionIds.Api, missing, keyIsAbove: true);
        Assert.EndsWith("above.", above, StringComparison.Ordinal);
        Assert.DoesNotContain("below", above, StringComparison.Ordinal);
        Assert.Equal("Ready", AiTexts.State(ConnectionIds.Api, new(true, null, ""), keyIsAbove: true));
    }

    [Fact]
    public void A_test_says_whether_it_works_and_draws_well_and_how_long_it_took()
    {
        var good = AiTexts.Test(new(true, true, TimeSpan.FromSeconds(1.24), null));
        var bad = AiTexts.Test(new(true, false, TimeSpan.FromSeconds(1.24), null));
        Assert.Contains("1.2 s", good, StringComparison.Ordinal);
        Assert.Contains("1.2 s", bad, StringComparison.Ordinal);
        Assert.NotEqual(good, bad);
        Assert.Contains("no credit", AiTexts.Test(new(false, false, default, "There is no credit.")), StringComparison.Ordinal);
    }
}
