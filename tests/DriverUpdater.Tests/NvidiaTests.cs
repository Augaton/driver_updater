using Xunit;

// NVIDIA's answers are undocumented: anything that does not look right must be ignored.
public sealed class NvidiaTests
{
    static string Fixture() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nvidia-driver.json"));

    [Fact]
    public void Reads_the_game_ready_release_from_nvidia_s_answer()
    {
        var release = NvidiaModel.Parse(Fixture())!;

        Assert.Equal("617.42", release.Version);
        Assert.Equal(new DateTime(2026, 10, 6), release.Date);
        Assert.False(release.Studio);
        Assert.StartsWith("https://us.download.nvidia.com/", release.DownloadUrl); // the standard package, not the -g one
        Assert.StartsWith("https://www.nvidia.com/", release.DetailsUrl);
    }

    [Fact]
    public void Ignores_an_answer_for_an_unsupported_card_or_a_foreign_download()
    {
        Assert.Null(NvidiaModel.Parse(Fixture().Replace("\"state\": \"true\"", "\"state\": \"false\"")));
        Assert.Null(NvidiaModel.Parse(Fixture().Replace("https://us.download.nvidia.com/", "https://evil.example/")));
        Assert.Null(NvidiaModel.Parse(Fixture().Replace("\"IsBeta\": 0", "\"IsBeta\": 1")));
        Assert.Null(NvidiaModel.Parse("<html>maintenance</html>"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("""{"criteria": null}""")]
    [InlineData("""{"criteria": {"IsSupported": null}}""")]
    [InlineData("""{"criteria": {"IsSupported": [1]}}""")]
    [InlineData("""{"criteria": {"IsSupported": {"state": "true"}}, "DriverAttributes": null}""")]
    [InlineData("""{"criteria": {"IsSupported": {"state": "true"}}, "DriverAttributes": "617.42"}""")]
    public void An_answer_of_another_shape_is_ignored_not_thrown(string json) =>
        Assert.Null(NvidiaModel.Parse(json));

    [Theory]
    [InlineData("https://us.download.nvidia.com/Windows/617.42/617.42-desktop.exe", true)]
    [InlineData("https://international.download.nvidia.com/Windows/617.42/x.exe", true)]
    [InlineData("http://us.download.nvidia.com/Windows/617.42/x.exe", false)]      // not HTTPS
    [InlineData("https://us.download.nvidia.com.evil.example/x.exe", false)]
    [InlineData("https://us.download.nvidia.com/Windows/617.42/x.zip", false)]
    public void Downloads_only_nvidia_s_installers(string url, bool trusted) =>
        Assert.Equal(trusted, NvidiaModel.IsTrustedDownload(url));

    [Theory]
    [InlineData("32.0.16.1742", "617.42")]
    [InlineData("32.0.15.6094", "560.94")]
    [InlineData("31.0.15.3623", "536.23")]
    [InlineData("10.0.26100.1150", null)] // Microsoft's basic display driver
    [InlineData("garbage", null)]
    public void Translates_windows_numbering_to_nvidia_s(string windows, string? nvidia) =>
        Assert.Equal(nvidia, NvidiaModel.NvidiaVersion(windows));

    [Fact]
    public void Compares_nvidia_s_numbering_with_the_installed_driver()
    {
        Assert.Equal(new Version(32, 0, 16, 1742), NvidiaModel.WindowsVersion("617.42", new Version(32, 0, 15, 6094)));
        Assert.Null(NvidiaModel.WindowsVersion("not-a-version", new Version(32, 0, 0, 0)));
        // Microsoft's basic display driver, an NVIDIA one from before the 560s: never below them.
        Assert.Equal(new Version(32, 0, 16, 1742), NvidiaModel.WindowsVersion("617.42", new Version(10, 0, 26100, 1150)));
        Assert.Equal(new Version(32, 0, 16, 1742), NvidiaModel.WindowsVersion("617.42", new Version(31, 0, 15, 5244)));
    }

    [Theory]
    [InlineData(@"PCI\VEN_10DE&DEV_2684&SUBSYS_16F110DE&REV_A1", "2684")]
    [InlineData(@"PCI\VEN_1002&DEV_744C&SUBSYS_0E3B1458", null)] // AMD
    [InlineData(@"PCI\VEN_10DE", null)]
    public void Reads_the_card_s_device_id(string hardwareId, string? id) =>
        Assert.Equal(id, NvidiaModel.DeviceId(hardwareId));

    [Fact]
    public void A_newer_driver_on_nvidia_s_site_shows_in_the_report_but_installs_from_its_page()
    {
        var gpu = new DeviceDriver
        {
            DeviceId = @"PCI\VEN_10DE&DEV_2684\1", Name = "RTX 4090", Class = "Display", Provider = "NVIDIA", Version = "32.0.15.6094",
            Date = null, Signed = true, Problem = 0, InfName = "oem1.inf", HardwareIds = [@"PCI\VEN_10DE&DEV_2684"],
        };
        var catalog = new DriverOffer(Guid.NewGuid().ToString(), DriverOffer.Catalog, new Version(32, 0, 16, 1093), null, "1093");
        var nvidia = NvidiaModel.Offer(NvidiaModel.Parse(Fixture())!, gpu.ParsedVersion!);

        var row = Assert.Single(DriverReport.Build([gpu], [],
            new Dictionary<string, DriverOffer> { [gpu.HardwareIds[0]] = catalog },
            new Dictionary<string, DriverOffer> { [gpu.DeviceId] = nvidia }));

        Assert.Equal((Verdict.Update, DriverOffer.Nvidia, false, false), (row.Verdict, row.Offer!.Source, row.CanInstall, row.Selected));
    }

    // NVIDIA marks its Studio drivers "IsWHQL 0": each kind is held to its own rule.
    [Fact]
    public void Takes_a_studio_driver_only_when_asked_for_one()
    {
        var studio = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nvidia-studio.json"));

        var release = NvidiaModel.Parse(studio, studio: true)!;
        Assert.True(release.Studio);
        Assert.Contains("-nsd-", release.DownloadUrl);
        Assert.Null(NvidiaModel.Parse(studio));                    // asked for Game Ready
        Assert.Null(NvidiaModel.Parse(Fixture(), studio: true));   // asked for Studio, got Game Ready
    }

    [Theory]
    [InlineData("621.14", true)]  // the SSD write loop, fixed since
    [InlineData("621.24", true)]
    [InlineData("595.59", true)]  // withdrawn by NVIDIA
    [InlineData("621.40", false)] // black-screen reports NVIDIA has not confirmed: not flagged
    [InlineData("621.47", false)]
    [InlineData("617.42", false)]
    [InlineData(null, false)]
    public void Flags_only_the_releases_nvidia_fixed_or_withdrew(string? version, bool flagged) =>
        Assert.Equal(flagged, NvidiaModel.KnownIssue(version) is not null);

    [Fact]
    public void Reads_the_flagged_versions_from_windows_numbering()
    {
        Assert.NotNull(NvidiaModel.KnownIssue(NvidiaModel.NvidiaVersion("32.0.16.2124")));
        Assert.Null(NvidiaModel.KnownIssue(NvidiaModel.NvidiaVersion("32.0.16.2140")));
        Assert.Null(NvidiaModel.KnownIssue(NvidiaModel.NvidiaVersion("10.0.26100.1150"))); // Microsoft's own display driver
    }

    static string Shown(string version) => NvidiaModel.NvidiaVersion(version) ?? version;

    [Fact]
    public void Says_when_a_graphics_driver_went_down_and_stays_quiet_otherwise()
    {
        var now = new DateTime(2026, 12, 8);
        var first = GpuDriverMemory.Remember(null, "RTX 4070", "32.0.16.2124", now.AddDays(-40));
        Assert.Null(first.Downgrade(now, Shown)); // first look: nothing to compare with

        var same = GpuDriverMemory.Remember(first, "RTX 4070", "32.0.16.2124", now.AddDays(-10));
        Assert.Equal(first.Changed, same.Changed); // unchanged driver keeps its date

        var up = GpuDriverMemory.Remember(same, "RTX 4070", "32.0.16.2147", now.AddDays(-5));
        Assert.Null(up.Downgrade(now, Shown)); // newer: fine

        var down = GpuDriverMemory.Remember(up, "RTX 4070", "32.0.15.9501", now.AddDays(-2));
        var check = down.Downgrade(now, Shown)!;
        Assert.True(check.NeedsAttention);
        Assert.Contains("621.47", check.Finding);
        Assert.Contains("595.01", check.Finding);
        Assert.Equal("tab:GpuTab", check.Action);
    }

    [Fact]
    public void Says_when_a_network_or_sound_driver_went_down()
    {
        var now = new DateTime(2026, 12, 8);
        var first = GpuDriverMemory.Remember(null, "Realtek PCIe GbE", "10.65.1.2", now.AddDays(-10));
        Assert.Null(first.DeviceDowngrade(now));
        var down = GpuDriverMemory.Remember(first, "Realtek PCIe GbE", "10.50.3.1", now.AddDays(-1));
        var check = down.DeviceDowngrade(now)!;
        Assert.Contains("10.65.1.2", check.Finding);
        Assert.Equal("tab:InventoryTab", check.Action);
        Assert.Null(down.DeviceDowngrade(now.AddDays(40)));
    }

    [Fact]
    public void Says_nothing_of_a_driver_this_app_took_off()
    {
        var now = new DateTime(2026, 12, 8);
        var bad = GpuDriverMemory.Remember(null, "Realtek PCIe GbE", "10.65.1.2", now.AddDays(-10));

        var back = GpuDriverMemory.Remember(bad, "Realtek PCIe GbE", "10.50.3.1", now, rolledBackFrom: new Version(10, 65, 1, 2));
        Assert.Null(back.DeviceDowngrade(now));
        // Still quiet on the next look, even once "Réafficher les pilotes masqués" forgot the version taken off.
        Assert.Null(GpuDriverMemory.Remember(back, "Realtek PCIe GbE", "10.50.3.1", now).DeviceDowngrade(now));

        // A newer driver than the one taken off, then gone by itself: that is news.
        var newer = GpuDriverMemory.Remember(back, "Realtek PCIe GbE", "10.70.0.0", now);
        Assert.NotNull(GpuDriverMemory.Remember(newer, "Realtek PCIe GbE", "10.50.3.1", now, new Version(10, 65, 1, 2)).DeviceDowngrade(now));
    }

    [Fact]
    public void A_maker_s_driver_over_windows_own_is_no_downgrade()
    {
        var now = new DateTime(2026, 12, 8);
        Assert.Null(new GpuDriverMemory("Audio", "6.0.9733.1", "10.0.26100.1", now).DeviceDowngrade(now));
        Assert.NotNull(new GpuDriverMemory("Realtek PCIe GbE", "10.0.26100.1", "10.65.1.2", now).DeviceDowngrade(now)); // the maker's replaced by Windows' own
    }

    [Fact]
    public void A_fall_back_to_microsofts_basic_display_driver_is_a_broken_card_not_a_downgrade()
    {
        var now = new DateTime(2026, 12, 8);
        var memory = new GpuDriverMemory("RTX 4070", "10.0.26100.1150", "32.0.16.2124", now.AddDays(-1));
        Assert.Null(memory.Downgrade(now, Shown));
        // ...and the other way round: the card coming back from it is no downgrade either.
        Assert.Null(new GpuDriverMemory("RTX 4070", "32.0.16.2124", "10.0.26100.1150", now.AddDays(-1)).Downgrade(now, Shown));
    }

    [Fact]
    public void A_downgrade_stops_being_reported_after_thirty_days()
    {
        var changed = new DateTime(2026, 10, 1);
        var memory = new GpuDriverMemory("RTX 4070", "32.0.16.2124", "32.0.16.2147", changed);
        Assert.NotNull(memory.Downgrade(changed.AddDays(29), Shown));
        Assert.Null(memory.Downgrade(changed.AddDays(31), Shown));
    }

    static string RepositoryList()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, "data", "known-issues.json") is var file && File.Exists(file)) return File.ReadAllText(file);
        throw new FileNotFoundException("data/known-issues.json not found above the test folder.");
    }

    [Fact]
    public void The_list_committed_to_the_repository_parses_with_the_apps_own_parser()
    {
        // A bad edit of the file breaks the build here, not the users' analyses.
        var list = KnownIssues.Parse(RepositoryList())!;
        Assert.NotNull(list);
        Assert.Contains("621.24", list.Keys);
        foreach (var version in new[] { "621.14", "621.24", "595.59" })
            Assert.NotNull(NvidiaModel.KnownIssue(version)); // the built-in list is never narrower than the file
    }

    [Theory]
    [InlineData("""{"nvidia": []}""", true)]
    [InlineData("""{"nvidia": [{"version": "621.24", "fr": "a", "en": "b"}]}""", true)]
    [InlineData("""{"nvidia": [{"version": "621.2", "fr": "a", "en": "b"}]}""", false)]           // not NVIDIA's numbering
    [InlineData("""{"nvidia": [{"version": "../../etc", "fr": "a", "en": "b"}]}""", false)]
    [InlineData("""{"nvidia": [{"version": "621.24", "fr": "", "en": "b"}]}""", false)]           // empty text
    [InlineData("""{"nvidia": [{"version": "621.24", "fr": "a\nb", "en": "b"}]}""", false)]       // control character
    [InlineData("""{"nvidia": [{"version": "621.24", "fr": "a", "en": "b"}, {"version": "621.24", "fr": "a", "en": "b"}]}""", false)]
    [InlineData("""{"nvidia": [{"version": "621.24", "fr": "a", "en": "b", "url": "https://evil.example/x.exe"}]}""", true)] // extra fields are ignored, never used
    [InlineData("""{"nvidia": [{"version": 62124, "fr": "a", "en": "b"}]}""", false)]
    [InlineData("""{"nvidia": null}""", false)]
    [InlineData("[]", false)]
    [InlineData("null", false)]
    [InlineData("<html>", false)]
    public void Reads_the_remote_list_strictly_or_not_at_all(string json, bool accepted) =>
        Assert.Equal(accepted, KnownIssues.Parse(json) is not null);

    [Fact]
    public void A_list_with_too_many_entries_or_a_long_text_is_refused()
    {
        string Entry(int i) => $$"""{"version": "{{600 + i % 400}}.{{i % 100:00}}", "fr": "a", "en": "b"}""";
        Assert.Null(KnownIssues.Parse("""{"nvidia": [""" + string.Join(",", Enumerable.Range(0, 101).Select(Entry)) + "]}"));
        Assert.Null(KnownIssues.Parse($$"""{"nvidia": [{"version": "621.24", "fr": "{{new string('a', 161)}}", "en": "b"}]}"""));
    }
}
