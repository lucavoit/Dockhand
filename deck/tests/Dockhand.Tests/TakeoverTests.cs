using Dockhand.Host;

namespace Dockhand.Tests;

public class TakeoverTests
{
    [Theory]
    [InlineData("0.5.0\n", true)]
    [InlineData("0.9.0\n", true)]
    [InlineData("0.10.0\n", false)]
    [InlineData("0.11.0\n", false)]
    [InlineData("Commands: status | page <name> | quit\n", true)] // from before the command existed
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_an_older_version_gives_way(string? answer, bool older) =>
        Assert.Equal(older, Takeover.IsOlder(answer, new Version(0, 10, 0)));

    [Fact]
    public void Waits_until_the_old_one_has_let_go()
    {
        var asked = new List<string>();
        var tries = 0;
        using var single = Takeover.Try(c => { asked.Add(c); return c == "version" ? "0.5.0\n" : "Stopping\n"; },
            () => ++tries < 3 ? null : new MemoryStream(), new Version(0, 6, 0), TimeSpan.FromSeconds(10));
        Assert.NotNull(single);
        Assert.Equal(["version", "quit"], asked);
        Assert.Equal(3, tries);
    }

    [Fact]
    public void Leaves_the_same_version_alone()
    {
        var asked = new List<string>();
        Assert.Null(Takeover.Try(c => { asked.Add(c); return "0.6.0\n"; }, () => throw new InvalidOperationException(), new Version(0, 6, 0), TimeSpan.FromSeconds(1)));
        Assert.Equal(["version"], asked);
    }
}
