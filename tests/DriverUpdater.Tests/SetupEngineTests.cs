using Xunit;
using System.IO.Compression;
using DriverUpdater.Setup;

namespace DriverUpdater.Tests;

public class SetupEngineTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "du-setup-" + Guid.NewGuid().ToString("N"));

    public SetupEngineTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    static ZipArchive Zip(params (string Name, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in files)
            {
                using var entry = new StreamWriter(writer.CreateEntry(name).Open());
                entry.Write(content);
            }
        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }

    [Fact]
    public void Arguments_follow_the_old_installers_switches()
    {
        Assert.Equal(new SetupArgs(false, true, "a.log"),
            SetupArgs.Parse(["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/LOG=a.log"]));
        Assert.Equal(new SetupArgs(true, true, @"C:\x y\a.log"), SetupArgs.Parse(["/uninstall", "/silent", "/log=\"C:\\x y\\a.log\""]));
        Assert.Equal(new SetupArgs(false, false, null), SetupArgs.Parse(["/modify"]));
        Assert.Equal(new SetupArgs(false, false, null), SetupArgs.Parse(["/LOG="]));
    }

    [Fact]
    public void Extract_writes_every_file_and_reports_progress()
    {
        var steps = new List<double>();
        using var zip = Zip(("DriverUpdater.exe", "exe"), ("lib/native.dll", "dll"));
        var written = PayloadFiles.Extract(zip, dir, steps.Add);
        Assert.Equal(2, written.Count);
        Assert.Equal("exe", File.ReadAllText(Path.Combine(dir, "DriverUpdater.exe")));
        Assert.Equal("dll", File.ReadAllText(Path.Combine(dir, "lib", "native.dll")));
        Assert.Equal(1.0, steps[^1], 3);
        Assert.Empty(Directory.EnumerateFiles(dir, "*.part", SearchOption.AllDirectories));
    }

    [Fact]
    public void Extract_replaces_a_file_already_there()
    {
        File.WriteAllText(Path.Combine(dir, "DriverUpdater.exe"), "old");
        using var zip = Zip(("DriverUpdater.exe", "new"));
        PayloadFiles.Extract(zip, dir);
        Assert.Equal("new", File.ReadAllText(Path.Combine(dir, "DriverUpdater.exe")));
    }

    [Theory]
    [InlineData("../evil.exe")]
    [InlineData("lib/../../evil.exe")]
    [InlineData("/etc/evil")]
    public void Extract_refuses_a_path_leaving_the_folder(string name)
    {
        using var zip = Zip((name, "x"));
        Assert.Throws<InvalidDataException>(() => PayloadFiles.Extract(zip, dir));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "evil.exe")));
    }

    [Fact]
    public void Extract_keeps_the_setup_folder_for_the_installer()
    {
        using var zip = Zip(("setup/DriverUpdater-Setup.exe", "fake"));
        Assert.Throws<InvalidDataException>(() => PayloadFiles.Extract(zip, dir));
    }

    [Fact]
    public void RemoveOthers_drops_old_files_but_keeps_the_new_ones_and_the_setup_folder()
    {
        Directory.CreateDirectory(Path.Combine(dir, "setup"));
        Directory.CreateDirectory(Path.Combine(dir, "old"));
        File.WriteAllText(Path.Combine(dir, "setup", "DriverUpdater-Setup.exe"), "setup");
        File.WriteAllText(Path.Combine(dir, "old", "gone.dll"), "x");
        File.WriteAllText(Path.Combine(dir, "unins000.exe"), "x");
        File.WriteAllText(Path.Combine(dir, "DriverUpdater.exe"), "exe");
        PayloadFiles.RemoveOthers(dir, new(["DriverUpdater.exe"], StringComparer.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(dir, "DriverUpdater.exe")));
        Assert.True(File.Exists(Path.Combine(dir, "setup", "DriverUpdater-Setup.exe")));
        Assert.False(File.Exists(Path.Combine(dir, "unins000.exe")));
        Assert.False(Directory.Exists(Path.Combine(dir, "old")));
    }

    [Fact]
    public void RemoveOthers_does_not_follow_a_link_out_of_the_folder()
    {
        var outside = Path.Combine(Path.GetTempPath(), "du-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "x");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(dir, "link"), outside);
            PayloadFiles.RemoveOthers(dir, new(StringComparer.OrdinalIgnoreCase));
            Assert.True(File.Exists(Path.Combine(outside, "keep.txt")));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void RemoveAll_leaves_only_the_running_installer()
    {
        var self = Path.Combine(dir, "setup", "DriverUpdater-Setup.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(self)!);
        Directory.CreateDirectory(Path.Combine(dir, "lib"));
        File.WriteAllText(self, "setup");
        File.WriteAllText(Path.Combine(dir, "lib", "a.dll"), "x");
        File.WriteAllText(Path.Combine(dir, "DriverUpdater.exe"), "exe");
        Assert.Empty(PayloadFiles.RemoveAll(dir, self));
        Assert.Equal([self], Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToArray());
        Assert.False(Directory.Exists(Path.Combine(dir, "lib")));
    }

    [Fact]
    public void RemoveAll_without_a_kept_file_removes_the_folder()
    {
        File.WriteAllText(Path.Combine(dir, "DriverUpdater.exe"), "exe");
        Assert.Empty(PayloadFiles.RemoveAll(dir, null));
        Assert.False(Directory.Exists(dir));
        Directory.CreateDirectory(dir); // for Dispose
    }

    [Fact]
    public void RemoveAll_does_not_follow_a_link_out_of_the_folder()
    {
        var outside = Path.Combine(Path.GetTempPath(), "du-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "x");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(dir, "link"), outside);
            Assert.Empty(PayloadFiles.RemoveAll(dir, null));
            Assert.True(File.Exists(Path.Combine(outside, "keep.txt")));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
            Directory.CreateDirectory(dir);
        }
    }
}
