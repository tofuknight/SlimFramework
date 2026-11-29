using SlimFramework.Config;
using SlimFramework.GodotAdapter;
using Xunit;

namespace SlimFramework.Tests;

public sealed class PathValidationTests
{
    [Fact]
    public void TableFiles_FromDirectory_RejectsTraversalNames()
    {
        var reader = TableFiles.FromDirectory(Path.GetTempPath());

        Assert.Throws<ArgumentException>(() => reader(""));
        Assert.Throws<ArgumentException>(() => reader("../secret"));
        Assert.Throws<ArgumentException>(() => reader("sub/table"));
        Assert.Throws<ArgumentException>(() => reader(@"sub\table"));
    }

    [Fact]
    public void UserDataPaths_ToUserPath_NormalizesAndRejectsTraversal()
    {
        Assert.Equal("user://saves/slot_000.sav", UserDataPaths.ToUserPath(@"saves\slot_000.sav"));
        Assert.Equal("user://prefs.json", UserDataPaths.ToUserPath("user://prefs.json/"));
        Assert.Throws<ArgumentException>(() => UserDataPaths.ToUserPath(""));
        Assert.Throws<ArgumentException>(() => UserDataPaths.ToUserPath("user://"));
        Assert.Throws<ArgumentException>(() => UserDataPaths.ToUserPath("../escape.sav"));
        Assert.Throws<ArgumentException>(() => UserDataPaths.ToUserPath("user://saves/../../escape.sav"));
    }
}
