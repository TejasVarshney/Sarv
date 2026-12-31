using Sarv.Core.Settings;

namespace Sarv.Core.Tests.Settings;

public class AgeRulesTests
{
    [Theory]
    [InlineData(AgeBand.NotAsked)]
    [InlineData(AgeBand.Under13, "api")]
    [InlineData(AgeBand.From13To17, "api", "codex")]
    [InlineData(AgeBand.Adult, "claude-code", "codex", "api")]
    public void Each_age_gets_only_what_its_providers_allow(AgeBand age, params string[] allowed) =>
        Assert.Equal(allowed, AgeRules.Allowed(age));
}
