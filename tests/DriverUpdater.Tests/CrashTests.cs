using Xunit;

public sealed class CrashTests
{
    static readonly DateTime Now = new(2026, 12, 26, 20, 0, 0);
    static readonly DateTime LogStart = Now.AddDays(-60);

    static DeviceDriver Driver(string name, double installedDaysAgo, string cls = "Net", string provider = "Realtek", string id = @"PCI\VEN_10EC&DEV_8168\1", int problem = 0) => new()
    {
        DeviceId = id, Name = name, Class = cls, Provider = provider, Version = "1.2.3.4", Date = null, Signed = true,
        Problem = problem, InfName = "oem1.inf", HardwareIds = [], InstalledOn = Now.AddDays(-installedDaysAgo),
    };

    static DeviceDriver Nvidia(double installedDaysAgo) => Driver("RTX 4070", installedDaysAgo, "Display", "NVIDIA", @"PCI\VEN_10DE&DEV_2786\1");
    static DeviceDriver Intel(double installedDaysAgo) => Driver("UHD 770", installedDaysAgo, "Display", "Intel Corporation", @"PCI\VEN_8086&DEV_4680\1");

    static Crash Reset(double daysAgo, string driver = "nvlddmkm") => new(Now.AddDays(-daysAgo), null, driver);
    static Crash Blue(double daysAgo, uint code) => new(Now.AddDays(-daysAgo), code);

    static List<CrashSuspect> Suspects(Crash[] crashes, params DeviceDriver[] devices) =>
        CrashSuspects.Find(new CrashHistory(LogStart, Crash.Episodes(crashes)), devices, Now);

    [Fact]
    public void Reads_the_events_windows_and_nvidia_write()
    {
        Assert.Equal(0x116u, Crash.From(Crash.BlueScreens, 1001, Now, ["0x00000116 (0xffffc081, 0xfffff804, 0xc000009a, 0x4)", @"C:\Windows\MEMORY.DMP"])!.StopCode);
        Assert.Equal((null, "amdwddmg"), Crash.From(Crash.Display, 4101, Now, ["amdwddmg", ""]) is { } c ? (c.StopCode, c.Driver) : default);
        Assert.NotNull(Crash.From(Crash.Nvidia, 153, Now, [@"\Device\Video3", "Restarting TDR occurred on GPUID:100"]));
        // Not a restart; not a code; another program's event with the same number.
        Assert.Null(Crash.From(Crash.Nvidia, 153, Now, [@"\Device\Video3", "Error occurred on GPUID: 100"]));
        Assert.Null(Crash.From(Crash.BlueScreens, 1001, Now, ["?"]));
        Assert.Null(Crash.From(Crash.BlueScreens, 1001, Now, []));
        Assert.Null(Crash.From("disk", 153, Now, ["TDR"]));
    }

    [Theory]
    [InlineData(0x116u, CrashCause.Graphics)]
    [InlineData(0x124u, CrashCause.Hardware)]
    [InlineData(0xD1u, CrashCause.Unknown)]
    [InlineData(null, CrashCause.Graphics)]
    public void Blames_only_what_the_code_names(uint? code, CrashCause cause) => Assert.Equal(cause, new Crash(Now, code).Cause);

    [Fact]
    public void Counts_restarts_in_a_row_and_the_blue_screen_they_end_in_once()
    {
        var episodes = Crash.Episodes([Blue(1, 0x116), Reset(1.001), Reset(1.002), Blue(1, 0xD1), Reset(3)]);

        Assert.Equal(3, episodes.Count);
        Assert.Equal(Now.AddDays(-3), episodes[^1].When); // newest first
        Assert.Contains(episodes, e => e is { StopCode: 0x116, Driver: "nvlddmkm" });
    }

    [Fact]
    public void Points_to_the_graphics_driver_the_crashes_started_with()
    {
        var suspect = Assert.Single(Suspects([Reset(1), Reset(3), Blue(4, 0x116)], Nvidia(5)));

        Assert.True(suspect.Graphics);
        Assert.Equal("3 plantages du pilote graphique depuis son installation le 21/12, aucun avant.", suspect.Fact);
    }

    [Fact]
    public void Says_nothing_without_a_clear_start()
    {
        Assert.Empty(Suspects([Reset(1)], Nvidia(5)));                       // once is chance
        Assert.Empty(Suspects([Reset(1), Reset(2), Reset(20)], Nvidia(5)));  // it already crashed before
        Assert.Empty(Suspects([Reset(1), Reset(2)], Nvidia(30)));            // it worked for weeks
        Assert.Empty(Suspects([Reset(10), Reset(12)], Nvidia(14)));          // over for more than a week
        Assert.Empty(Suspects([Reset(2), Reset(3)], Nvidia(1)));             // the previous driver was put back since
        Assert.Empty(Suspects([Reset(1), Reset(2)], Driver("Basic Display", 5, "Display", "Microsoft"))); // nothing to go back to
        // The log starts too late to know whether it crashed before.
        Assert.Empty(CrashSuspects.Find(new CrashHistory(Now.AddDays(-8), [Reset(1), Reset(2)]), [Nvidia(5)], Now));
    }

    [Fact]
    public void With_two_cards_only_a_named_driver_tells_which()
    {
        Assert.Equal("RTX 4070", Assert.Single(Suspects([Reset(1), Reset(2)], Intel(5), Nvidia(5))).Name);
        Assert.Equal("UHD 770", Assert.Single(Suspects([Reset(1, "igfxn"), Reset(2, "igfxn")], Intel(5), Nvidia(5))).Name);
        Assert.Empty(Suspects([Blue(1, 0x116), Blue(2, 0x116)], Intel(5), Nvidia(5)));
    }

    [Fact]
    public void Other_blue_screens_give_a_lead_by_date_and_hardware_ones_none()
    {
        Crash[] crashes = [Blue(1, 0xD1), Blue(3, 0x3B)];
        var suspect = Assert.Single(Suspects(crashes, Driver("Realtek PCIe GbE", 5), Driver("Audio", 40, "Media", "Creative")));

        Assert.Equal(("Realtek PCIe GbE", false), (suspect.Name, suspect.Graphics));
        Assert.Empty(Suspects([Blue(1, 0x124), Blue(3, 0x124)], Driver("Realtek PCIe GbE", 5)));
    }

    [Fact]
    public void One_installer_is_one_lead_and_a_windows_upgrade_is_none()
    {
        Crash[] crashes = [Blue(1, 0xD1), Blue(3, 0x3B)];
        // The card speaks for the sound driver its installer brought.
        Assert.Equal("RTX 4070", Assert.Single(Suspects(crashes, Driver("NVIDIA HD Audio", 5, "Media", "NVIDIA"), Nvidia(5))).Name);
        Assert.Empty(Suspects(crashes, Driver("A", 5, provider: "A"), Driver("B", 5, provider: "B"), Driver("C", 5, provider: "C"), Driver("D", 5, provider: "D")));
    }

    [Fact]
    public void After_an_install_only_a_device_that_worked_and_no_longer_does_is_broken()
    {
        DeviceDriver[] before = [Driver("Réseau", 90, id: "net"), Driver("Son", 90, id: "son"), Driver("Déjà en erreur", 90, id: "old", problem: 10)];
        DeviceDriver[] after =
        [
            Driver("Réseau", 0, id: "NET", problem: 10), // the same device: IDs differ only by case
            Driver("Son", 0, id: "son", problem: 14),    // waits for a restart
            Driver("Déjà en erreur", 0, id: "old", problem: 10), Driver("Nouveau", 0, id: "new", problem: 28),
        ];

        Assert.Equal("Réseau", Assert.Single(DeviceProblems.Broken(before, after)).Name);
    }
}
