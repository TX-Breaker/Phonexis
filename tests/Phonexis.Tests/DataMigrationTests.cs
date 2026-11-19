using Phonexis.Services;

namespace Phonexis.Tests;

public class DataMigrationTests
{
    [Fact]
    public void V2_data_is_copied_once_and_left_in_place()
    {
        using var temp = new TempFolder();
        var v2 = Path.Combine(temp.Path, "V2");
        var v3 = Path.Combine(temp.Path, "V3");
        Directory.CreateDirectory(v2);
        File.WriteAllText(Path.Combine(v2, "settings.json"), "{\"Language\":\"it\"}");
        File.WriteAllBytes(Path.Combine(v2, "keys.bin"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(v2, "session.json"), "{}");

        var copied = AppPaths.MigrateFromV2(v2, v3);

        Assert.Equal(new[] { "settings.json", "session.json", "keys.bin" }, copied);
        Assert.Equal("{\"Language\":\"it\"}", File.ReadAllText(Path.Combine(v3, "settings.json")));
        Assert.True(File.Exists(Path.Combine(v2, "settings.json")));   // copied, not moved
        Assert.True(File.Exists(Path.Combine(v3, AppPaths.MigrationMarker)));
    }

    [Fact]
    public void Second_run_and_existing_V3_data_are_left_alone()
    {
        using var temp = new TempFolder();
        var v2 = Path.Combine(temp.Path, "V2");
        var v3 = Path.Combine(temp.Path, "V3");
        Directory.CreateDirectory(v2);
        File.WriteAllText(Path.Combine(v2, "settings.json"), "old");
        AppPaths.MigrateFromV2(v2, v3);
        File.WriteAllText(Path.Combine(v3, "settings.json"), "changed in V3");
        File.WriteAllText(Path.Combine(v2, "session.json"), "new in V2 later");

        Assert.Empty(AppPaths.MigrateFromV2(v2, v3));
        Assert.Equal("changed in V3", File.ReadAllText(Path.Combine(v3, "settings.json")));
        Assert.False(File.Exists(Path.Combine(v3, "session.json")));
    }

    [Fact]
    public void Nothing_happens_without_a_V2_folder()
    {
        using var temp = new TempFolder();
        var v3 = Path.Combine(temp.Path, "V3");
        Assert.Empty(AppPaths.MigrateFromV2(Path.Combine(temp.Path, "missing"), v3));
        Assert.False(Directory.Exists(v3));
    }
}
