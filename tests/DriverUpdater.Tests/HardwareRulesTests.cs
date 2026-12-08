using DriverUpdater.Tuning;
using Xunit;

// What the gaming checks flag: wrong advice here would send people into their BIOS for nothing.
public sealed class HardwareRulesTests
{
    [Theory]
    [InlineData("F5-6000J3038F16G", 6000)]       // G.Skill
    [InlineData("F4-3600C16D-16GTZNC", 3600)]
    [InlineData("CMK32GX5M2B6000C36", 6000)]     // Corsair
    [InlineData("CMW32GX4M2E3200C16", 3200)]
    [InlineData("KF560C36BBEK2-32", 6000)]       // Kingston Fury
    [InlineData("KF432C16BB/8", 3200)]
    [InlineData("BL2K16G36C16U4B", 3600)]        // Crucial Ballistix
    [InlineData("TF10D48G3200HC16CBK", 3200)]    // the speed next to its latency
    [InlineData("M378A1K43EB2-CWE", null)]       // Samsung, OEM: no speed in the name
    [InlineData("KVR32N22S8/8", null)]           // Kingston ValueRAM: standard speed only
    [InlineData("", null)]
    public void Reads_the_speed_a_kit_is_sold_for(string partNumber, int? speed) =>
        Assert.Equal(speed, HardwareRules.PartNumberSpeed(partNumber));

    static MemoryModule Ddr5(int speed, int configured, string part = "", int formFactor = 8) => new(speed, configured, 34, formFactor, part);

    [Fact]
    public void Spots_xmp_off_from_the_part_number_when_the_firmware_hides_it()
    {
        // XMP off: the firmware reports the standard speed both ways.
        var checks = HardwareRules.Memory([Ddr5(4800, 4800, "CMK32GX5M2B6000C36"), Ddr5(4800, 4800, "CMK32GX5M2B6000C36")]).ToList();

        Assert.Contains(checks, c => c.NeedsAttention && c.Finding.Contains("6000"));
    }

    [Fact]
    public void Leaves_a_kit_at_its_own_speed_alone()
    {
        var checks = HardwareRules.Memory([Ddr5(4800, 6000, "F5-6000J3038F16G"), Ddr5(4800, 6000, "F5-6000J3038F16G")]).ToList();

        Assert.DoesNotContain(checks, c => c.NeedsAttention);
    }

    [Fact]
    public void Does_not_blame_a_standard_kit_it_cannot_identify()
    {
        // A PC maker's plain 4800 modules: only a hint, not a problem.
        var checks = HardwareRules.Memory([Ddr5(4800, 4800, "M425R1GB4BB0-CQK"), Ddr5(4800, 4800, "M425R1GB4BB0-CQK")]).ToList();

        Assert.DoesNotContain(checks, c => c.NeedsAttention);
    }

    [Fact]
    public void Flags_a_single_stick_but_not_soldered_memory()
    {
        Assert.Contains(HardwareRules.Memory([Ddr5(6000, 6000)]), c => c.NeedsAttention && c.Title == "Barrettes de mémoire");
        Assert.DoesNotContain(HardwareRules.Memory([Ddr5(6000, 6000, formFactor: 0)]), c => c.Title == "Barrettes de mémoire");
    }

    [Theory]
    [InlineData(59.94, 60, false)]
    [InlineData(143.98, 144, false)]
    [InlineData(60, 144, true)]
    [InlineData(120, 165, true)]
    public void Flags_a_screen_only_clearly_below_its_best_rate(double current, int max, bool flagged) =>
        Assert.Equal(flagged, HardwareRules.Refresh("Test", current, max).NeedsAttention);

    [Fact]
    public void A_screen_on_the_motherboard_matters_on_a_desktop_only()
    {
        Assert.True(HardwareRules.OnIntegratedGraphics("Test", hasDiscreteGpu: true, drivenByIntegrated: true, laptop: false)!.NeedsAttention);
        Assert.False(HardwareRules.OnIntegratedGraphics("Test", hasDiscreteGpu: true, drivenByIntegrated: true, laptop: true)!.NeedsAttention);
        Assert.Null(HardwareRules.OnIntegratedGraphics("Test", hasDiscreteGpu: false, drivenByIntegrated: true, laptop: false));
        Assert.Null(HardwareRules.OnIntegratedGraphics("Test", hasDiscreteGpu: true, drivenByIntegrated: false, laptop: false));
    }

    // A laptop's memory speed is the maker's choice: no BIOS to send people to.
    [Fact]
    public void Never_sends_a_laptop_to_its_bios_for_xmp()
    {
        var checks = HardwareRules.Memory([new MemoryModule(3200, 2933, 26, 12, "KF432S20IB/8")], laptop: true).ToList();

        Assert.DoesNotContain(checks, c => c.NeedsAttention && c.Title == "Mémoire");
    }

    [Fact]
    public void Offers_the_one_click_fix_when_it_knows_the_screen()
    {
        var check = HardwareRules.Refresh("Test", 60, 144, @"\\.\DISPLAY1");

        Assert.Equal(("Passer à 144 Hz", @"refresh:144:\\.\DISPLAY1"), (check.ActionText, check.Action));
        Assert.False(HardwareRules.Refresh("Test", 0, 144).NeedsAttention); // rate not known: no claim
    }

    [Fact]
    public void Anti_cheats_want_secure_boot_and_a_tpm_2()
    {
        Assert.False(HardwareRules.AntiCheat(uefi: true, secureBoot: true, tpmVersion: 2).NeedsAttention);
        Assert.Equal("Secure Boot est désactivé, aucune puce TPM active", HardwareRules.AntiCheat(true, false, 0).Finding);
        var legacy = HardwareRules.AntiCheat(uefi: false, secureBoot: false, tpmVersion: 2);
        Assert.True(legacy.NeedsAttention);
        Assert.Contains("mbr2gpt", legacy.Advice); // the way out of a legacy BIOS is said, with its risk
    }

    [Theory]
    [InlineData(new byte[] { 0, 0, 0, 0, 0x2F, 0x01, 0, 0 }, 0x12Fu)] // Intel: upper four bytes
    [InlineData(new byte[] { 0x0D, 0x22, 0x20, 0x0A }, 0x0A20220Du)] // AMD: four bytes
    public void Reads_the_microcode_revision_as_windows_stores_it(byte[] value, uint revision) =>
        Assert.Equal(revision, HardwareRules.MicrocodeRevision(value));

    [Fact]
    public void Flags_raptor_lake_desktops_without_intel_s_microcode_fix()
    {
        const string Raptor = "Intel64 Family 6 Model 183 Stepping 1";
        Assert.True(HardwareRules.IntelVmin("13th Gen Intel(R) Core(TM) i9-13900K", Raptor, 0x11F)!.NeedsAttention);
        Assert.False(HardwareRules.IntelVmin("14th Gen Intel(R) Core(TM) i7-14700K", Raptor, 0x12F)!.NeedsAttention);
        Assert.False(HardwareRules.IntelVmin("14th Gen Intel(R) Core(TM) i7-14700K", Raptor, 0x132)!.NeedsAttention); // later ones keep it
        Assert.Null(HardwareRules.IntelVmin("13th Gen Intel(R) Core(TM) i9-13980HX", Raptor, 0x11F)); // laptop: not concerned
        Assert.Null(HardwareRules.IntelVmin("13th Gen Intel(R) Core(TM) i5-13400", "Intel64 Family 6 Model 191 Stepping 2", 0x2F));
        Assert.Null(HardwareRules.IntelVmin("AMD Ryzen 7 5800X 8-Core Processor", "AMD64 Family 25 Model 33 Stepping 2", 0x0A20120E));
    }

    [Fact]
    public void Flags_a_driver_service_that_writes_all_day_and_leaves_a_quiet_one_alone()
    {
        Assert.Null(HardwareRules.DriverWrites("NVIDIA", null)); // service not running: nothing to say

        var quiet = HardwareRules.DriverWrites("NVIDIA", 2 * 1024)!;
        Assert.False(quiet.NeedsAttention);

        var nvidia = HardwareRules.DriverWrites("NVIDIA", 8.5 * 1024 * 1024)!; // about 30 GB an hour, as reported
        Assert.True(nvidia.NeedsAttention);
        Assert.Contains(Bytes.Format((long)(8.5 * 1024 * 1024)), nvidia.Finding); // the text follows the machine's culture
        Assert.Equal("tab:GpuTab", nvidia.Action);

        var amd = HardwareRules.DriverWrites("AMD", 400 * 1024)!;
        Assert.True(amd.NeedsAttention);
        Assert.StartsWith("https://www.amd.com/", amd.Action);
        Assert.Contains("26.12.1", amd.Advice); // the older families too: RX 400, RX 500, Vega
    }

    [Fact]
    public void The_write_limit_sits_between_a_quiet_service_and_the_reported_bug()
    {
        Assert.False(HardwareRules.DriverWrites("AMD", HardwareRules.IdleWriteLimit - 1)!.NeedsAttention);
        Assert.True(HardwareRules.DriverWrites("AMD", HardwareRules.IdleWriteLimit)!.NeedsAttention);
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070", 19045, true)]  // Windows 10
    [InlineData("NVIDIA GeForce RTX 2060", 19045, true)]
    [InlineData("NVIDIA GeForce RTX 4070", 22000, false)] // Windows 11
    [InlineData("NVIDIA GeForce RTX 4070", 26100, false)]
    [InlineData("NVIDIA GeForce GTX 1660", 19045, false)] // not an RTX: another notice, or none
    [InlineData("AMD Radeon RX 7800 XT", 19045, false)]   // AMD keeps Windows 10
    [InlineData("NVIDIA RTX A2000", 19045, false)]        // workstation cards are on another driver branch
    [InlineData("NVIDIA Quadro RTX 4000", 19045, false)]
    [InlineData("NVIDIA GeForce RTX 4060 Laptop GPU", 19045, true)]
    public void Says_why_an_rtx_on_windows_10_gets_no_new_game_driver(string card, int build, bool said)
    {
        var check = HardwareRules.Windows10Geforce(card, build);
        Assert.Equal(said, check is not null);
        if (check is not null) Assert.False(check.NeedsAttention);
    }

    [Theory]
    [InlineData("NVIDIA GeForce GTX 1060 6GB", true)]
    [InlineData("NVIDIA GeForce GTX 1080 Ti", true)]
    [InlineData("NVIDIA GeForce GTX 970", true)]
    [InlineData("NVIDIA GeForce GTX 980M", true)]
    [InlineData("NVIDIA GeForce GTX 750 Ti", true)]
    [InlineData("NVIDIA GeForce GT 1030", true)]
    [InlineData("NVIDIA TITAN Xp", true)]
    [InlineData("NVIDIA GeForce GTX 1660 Super", false)] // Turing: still supported
    [InlineData("NVIDIA GeForce GTX 1650", false)]
    [InlineData("NVIDIA GeForce RTX 3060", false)]
    [InlineData("AMD Radeon RX 580", false)]
    [InlineData("", false)]
    public void Spots_the_geforce_cards_nvidia_no_longer_makes_game_drivers_for(string card, bool legacy)
    {
        var check = HardwareRules.LegacyGeforce(card);
        Assert.Equal(legacy, check is not null);
        if (check is not null) Assert.False(check.NeedsAttention); // nothing the user can fix: said, not flagged
    }
}
