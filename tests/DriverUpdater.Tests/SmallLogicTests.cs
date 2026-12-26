using Xunit;

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", "C:\\Program Files\\App\\app.exe", "--minimized")]
    [InlineData("C:\\Program Files\\App\\uninstall.exe /S", "C:\\Program Files\\App\\uninstall.exe", "/S")]
    [InlineData("MsiExec.exe /X{1234}", "MsiExec.exe", "/X{1234}")]
    [InlineData("\"C:\\App\\app.exe\"", "C:\\App\\app.exe", "")]
    [InlineData("RunDll32 C:\\PROGRA~2\\COMMON~1\\INSTAL~1\\PROFES~1\\RunTime\\11\\50\\Intel32\\Ctor.dll,LaunchSetup \"C:\\Program Files (x86)\\InstallShield Installation Information\\{1}\\setup.exe\" -l0x9 -removeonly",
        "RunDll32", "C:\\PROGRA~2\\COMMON~1\\INSTAL~1\\PROFES~1\\RunTime\\11\\50\\Intel32\\Ctor.dll,LaunchSetup \"C:\\Program Files (x86)\\InstallShield Installation Information\\{1}\\setup.exe\" -l0x9 -removeonly")]
    public void Splits_program_and_arguments(string command, string program, string arguments) =>
        Assert.Equal((program, arguments), CommandLine.Split(command));
}

public sealed class StartupApprovalTests
{
    [Fact]
    public void A_missing_value_means_enabled() => Assert.True(StartupApproval.IsEnabled(null));

    [Theory]
    [InlineData(0x02, true)]
    [InlineData(0x06, true)]
    [InlineData(0x03, false)]
    [InlineData(0x07, false)]
    public void Reads_task_manager_values(byte first, bool enabled) =>
        Assert.Equal(enabled, StartupApproval.IsEnabled([first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));

    [Fact]
    public void Writes_values_task_manager_reads_back()
    {
        var when = new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
        var off = StartupApproval.Value(false, when);

        Assert.False(StartupApproval.IsEnabled(off));
        Assert.Equal(when.ToFileTimeUtc(), BitConverter.ToInt64(off, 4));
        Assert.True(StartupApproval.IsEnabled(StartupApproval.Value(true, when)));
    }
}

public sealed class PerfVerdictTests
{
    static SystemUsage Calm => new(Cpu: 10, MemoryUsed: 4L << 30, MemoryTotal: 16L << 30, DiskActive: 5, Gpu: 3,
        CpuPerformance: 100, PowerPlan: "Utilisation normale", PowerSaver: false);

    static readonly AppUsage[] Apps =
    [
        new("Chrome", Cpu: 12, Memory: 3L << 30, DiskBytesPerSecond: 0, Gpu: 4, Processes: 30),
        new("Teams", Cpu: 70, Memory: 1L << 30, DiskBytesPerSecond: 5e6, Gpu: null, Processes: 6),
    ];

    [Fact]
    public void Says_so_when_nothing_is_wrong() => Assert.Single(PerfVerdict.Findings(Calm, Apps), f => f.StartsWith("Rien d'anormal"));

    [Fact]
    public void Names_the_top_consumer_of_a_saturated_resource()
    {
        var findings = PerfVerdict.Findings(Calm with { Cpu = 95, MemoryUsed = 15L << 30 }, Apps);

        Assert.Contains(findings, f => f.StartsWith("Processeur saturé") && f.Contains("Teams"));
        Assert.Contains(findings, f => f.StartsWith("Mémoire presque pleine") && f.Contains("Chrome"));
    }

    [Fact]
    public void Watches_the_busiest_disk_not_their_average()
    {
        // An SSD idle, a hard disk saturated: their average (50 %) would hide it.
        var busiest = PerfVerdict.BusiestDisk(new Dictionary<string, double> { ["0 C:"] = 0, ["1 D: E:"] = 100.4, ["2"] = 3 });

        Assert.Equal(("D: E:", 100.0), busiest);
        Assert.Equal("n° 2", PerfVerdict.BusiestDisk(new Dictionary<string, double> { ["2"] = 3 })?.Name);
        Assert.Contains(PerfVerdict.Findings(Calm with { DiskActive = 100, Disk = "D:" }, Apps), f => f.StartsWith("Disque D: occupé en permanence"));
    }

    [Fact]
    public void Points_at_power_saving_and_throttling()
    {
        Assert.Contains(PerfVerdict.Findings(Calm with { PowerSaver = true, PowerPlan = "Économie d'énergie" }, Apps),
            f => f.Contains("Économie d'énergie"));
        Assert.Contains(PerfVerdict.Findings(Calm with { Cpu = 60, CpuPerformance = 40 }, Apps),
            f => f.Contains("40\u00A0% de sa vitesse"));
    }

    [Fact]
    public void Names_a_program_that_writes_heavily_but_leaves_ordinary_writers_alone()
    {
        var heavy = PerfVerdict.Findings(Calm, Apps, ("NVDisplay.Container", PerfVerdict.HeavyWrite));
        Assert.Contains(heavy, f => f.Contains("NVDisplay.Container") && f.Contains("au repos"));
        Assert.DoesNotContain(heavy, f => f.StartsWith("Rien d'anormal")); // a finding is a finding

        var ordinary = PerfVerdict.Findings(Calm, Apps, ("chrome", PerfVerdict.HeavyWrite - 1));
        Assert.Single(ordinary, f => f.StartsWith("Rien d'anormal"));
        Assert.Single(PerfVerdict.Findings(Calm, Apps, null), f => f.StartsWith("Rien d'anormal"));
    }
}

public sealed class BootEventsTests
{
    const string Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    static string Event(int id, string time, params (string Name, string Value)[] data) =>
        $"<Event xmlns='{Ns}'><System><EventID>{id}</EventID><TimeCreated SystemTime='{time}'/></System><EventData>" +
        string.Concat(data.Select(d => $"<Data Name='{d.Name}'>{d.Value}</Data>")) + "</EventData></Event>";

    [Fact]
    public void Reads_boot_times_newest_first_and_ranks_slowdowns()
    {
        var report = BootEvents.Parse(
        [
            Event(100, "2026-10-01T08:00:00.000Z", ("BootTime", "42000"), ("MainPathBootTime", "15000"), ("BootPostBootTime", "27000")),
            Event(100, "2026-10-14T08:00:00.000Z", ("BootTime", "38000"), ("MainPathBootTime", "14000"), ("BootPostBootTime", "24000")),
            Event(101, "2026-10-14T08:00:00.000Z", ("Name", "OneDrive.exe"), ("FriendlyName", "Microsoft OneDrive"), ("DegradationTime", "3000")),
            Event(101, "2026-10-01T08:00:00.000Z", ("Name", "onedrive.exe"), ("FriendlyName", "Microsoft OneDrive"), ("DegradationTime", "5000")),
            Event(103, "2026-10-01T08:00:00.000Z", ("Name", "Spooler"), ("FriendlyName", ""), ("DegradationTime", "1000")),
            "<not xml",
        ]);

        Assert.Equal([38.0, 42.0], report.Boots.Select(b => b.Seconds));
        var onedrive = report.Slowdowns[0];
        Assert.Equal(("Microsoft OneDrive", "Application", 2, 4.0), (onedrive.FriendlyName, onedrive.Kind, onedrive.Times, onedrive.AverageSeconds));
        Assert.Equal(("Spooler", "Service"), (report.Slowdowns[1].FriendlyName, report.Slowdowns[1].Kind));
    }
}

public sealed class SecurityCenterTests
{
    [Theory]
    [InlineData(0x061100u, true, true)]   // Defender running, definitions current
    [InlineData(0x060100u, false, true)]  // switched off
    [InlineData(0x061110u, true, false)]  // running, definitions out of date
    public void Decodes_antivirus_state(uint state, bool enabled, bool upToDate) =>
        Assert.Equal((enabled, upToDate), (SecurityCenter.IsEnabled(state), SecurityCenter.IsUpToDate(state)));

    [Fact]
    public void Lists_only_real_problems()
    {
        var fine = new SecurityState([new("Microsoft Defender", true, true)], FirewallOn: true, PendingUpdates: 0);
        var bad = new SecurityState([new("Microsoft Defender", true, false)], FirewallOn: false, PendingUpdates: 3);

        Assert.Empty(fine.Problems);
        Assert.Equal(3, bad.Problems.Count);
        // A suite's firewall in place of Windows' own is no problem.
        Assert.Empty((fine with { FirewallOn = false, OtherFirewalls = ["Norton Firewall"] }).Problems);
        // A restart Windows waits for is one more thing to do.
        Assert.Single((fine with { RestartPending = true }).Problems);
    }

    [Fact]
    public void Only_an_active_antivirus_of_another_maker_keeps_defender_off()
    {
        Antivirus defender = new("Windows Defender", true, true), mcafee = new("McAfee LiveSafe", true, true);

        Assert.True(SecurityCenter.OtherActiveAntivirus([defender, mcafee]));
        Assert.False(SecurityCenter.OtherActiveAntivirus([defender, mcafee with { Enabled = false }])); // the expired trial of a new PC
        Assert.False(SecurityCenter.OtherActiveAntivirus([defender]));
    }
}

public sealed class BootGainTests
{
    static BootEntry Boot(int day, double seconds) => new(new DateTime(2026, 10, day, 8, 0, 0), seconds, seconds * 0.7, seconds * 0.3);

    [Fact]
    public void Compares_the_boots_on_each_side_of_the_change()
    {
        var gain = BootGain.Since([Boot(1, 50), Boot(2, 40), Boot(5, 30), Boot(6, 34)], new DateTime(2026, 10, 3));

        Assert.Equal((45.0, 32.0, 2), (gain!.BeforeSeconds, gain.AfterSeconds, gain.BootsAfter));
        Assert.Equal(13.0, gain.Saved);
    }

    [Fact]
    public void Says_nothing_without_a_boot_on_each_side() =>
        Assert.Null(BootGain.Since([Boot(1, 50), Boot(2, 40)], new DateTime(2026, 10, 3)));

    [Theory]
    [InlineData(true, "Updated", false, SecureBootCertificates.Updated)]
    [InlineData(true, "updated", false, SecureBootCertificates.Updated)]
    [InlineData(true, "NotStarted", false, SecureBootCertificates.NotUpdated)]
    [InlineData(true, "InProgress", false, SecureBootCertificates.InProgress)]  // Windows is at it: neither done nor a problem
    [InlineData(true, "Updated", true, SecureBootCertificates.Error)]  // an error value wins
    [InlineData(true, null, false, SecureBootCertificates.Unknown)]    // absent: says nothing
    [InlineData(true, 1, false, SecureBootCertificates.Unknown)]       // not a text: not read
    [InlineData(false, "NotStarted", true, null)]                      // Secure Boot off: not in play
    public void Reads_the_secure_boot_certificate_state_as_microsoft_checks_it(bool secureBootOn, object? status, bool error, SecureBootCertificates? expected) =>
        Assert.Equal(expected, SecureBootRules.Certificates(secureBootOn, status, error));

    [Fact]
    public void Only_a_missing_secure_boot_certificate_update_is_a_problem()
    {
        var fine = new SecurityState([new("Microsoft Defender", true, true)], FirewallOn: true, PendingUpdates: 0);
        Assert.Empty((fine with { SecureBoot = SecureBootCertificates.Updated }).Problems);
        Assert.Empty((fine with { SecureBoot = SecureBootCertificates.Unknown }).Problems); // unknown is not an accusation
        Assert.Empty((fine with { SecureBoot = SecureBootCertificates.InProgress }).Problems); // Windows is doing the work
        Assert.Empty((fine with { SecureBoot = null }).Problems);
        Assert.Single((fine with { SecureBoot = SecureBootCertificates.NotUpdated }).Problems);
        Assert.Single((fine with { SecureBoot = SecureBootCertificates.Error }).Problems);
    }

    [Fact]
    public void The_repair_verdict_names_both_tools_when_both_fail()
    {
        static RepairReport Report(int code) => new(code, "");
        var both = new RepairPass(Report(unchecked((int)0x800F081F)), Report(1)).Verdict;
        Assert.Contains("DISM", both);
        Assert.Contains("SFC", both);
        Assert.DoesNotContain("SFC a vérifié", both); // SFC did not succeed: nothing may say it did

        Assert.Contains("SFC a vérifié", new RepairPass(Report(5), Report(0)).Verdict); // only DISM failed
        Assert.Contains("DISM a réparé", new RepairPass(Report(0), Report(1)).Verdict); // only SFC failed
        Assert.Equal("Terminé.", new RepairPass(Report(0), Report(0)).Verdict);
    }
}

public sealed class DiskRulesTests
{
    [Theory]
    [InlineData(DiskHealth.Good, 79, DiskHealth.Good)]
    [InlineData(DiskHealth.Good, 80, DiskHealth.Warning)]
    [InlineData(DiskHealth.Good, null, DiskHealth.Good)]
    [InlineData(DiskHealth.Failing, 10, DiskHealth.Failing)]
    [InlineData(DiskHealth.Unknown, 95, DiskHealth.Unknown)]
    public void A_worn_ssd_is_flagged_even_when_it_calls_itself_healthy(DiskHealth reported, int? wear, DiskHealth expected) =>
        Assert.Equal(expected, DiskRules.Judge(reported, wear));
}

public sealed class SettingsBackupTests
{
    static readonly string Id = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";

    [Fact]
    public void Round_trips()
    {
        var backup = new DriverUpdater.Common.SettingsBackup("fr", true, false, true, [Id]);
        Assert.Equal(backup.CatalogHidden, DriverUpdater.Common.SettingsBackup.Parse(backup.ToJson())!.CatalogHidden);
        var back = DriverUpdater.Common.SettingsBackup.Parse(backup.ToJson())!;
        Assert.Equal(("fr", true, false, true), (back.Language, back.NvidiaStudio, back.WeeklyNvidia, back.WeeklySoftware));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"format\":2,\"language\":\"fr\",\"nvidiaStudio\":true,\"weeklyNvidia\":true,\"weeklySoftware\":true,\"catalogHidden\":[]}")]
    [InlineData("{\"format\":1,\"language\":\"de\",\"nvidiaStudio\":true,\"weeklyNvidia\":true,\"weeklySoftware\":true,\"catalogHidden\":[]}")]
    [InlineData("{\"format\":1,\"language\":\"fr\",\"nvidiaStudio\":\"yes\",\"weeklyNvidia\":true,\"weeklySoftware\":true,\"catalogHidden\":[]}")]
    [InlineData("{\"format\":1,\"language\":\"fr\",\"nvidiaStudio\":true,\"weeklyNvidia\":true,\"weeklySoftware\":true,\"catalogHidden\":[\"not a guid\"]}")]
    [InlineData("{\"format\":1,\"language\":\"fr\",\"nvidiaStudio\":true,\"weeklyNvidia\":true,\"weeklySoftware\":true}")]
    public void Refuses_anything_unexpected_whole(string json) =>
        Assert.Null(DriverUpdater.Common.SettingsBackup.Parse(json));
}
