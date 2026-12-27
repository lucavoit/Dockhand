using Dockhand.Core;

namespace Dockhand.Tests;

public class AppVersionTests
{
    [Fact]
    public void The_version_looks_like_a_version() => Assert.Matches(@"^\d+\.\d+\.\d+$", AppVersion.Text);
}
