using Xunit;

// "Revenir au pilote précédent" must hold: the driver taken off is not offered, let alone ticked, by the next analysis.
public sealed class RolledBackTests
{
    const string Nic = @"PCI\VEN_10EC&DEV_8168&SUBSYS_E0001458&REV_15";
    static readonly Dictionary<string, string> Nothing = [];
    static readonly HashSet<string> None = [];

    static DeviceDriver Device(string version, string? takenOff = null, string unit = "1", int problem = 0) => new()
    {
        DeviceId = $@"{Nic}\{unit}", Name = "Realtek", Class = "Net", Provider = "Realtek", Version = version, Date = null, Signed = true,
        Problem = problem, InfName = "oem1.inf", HardwareIds = [Nic], RolledBackFrom = takenOff is null ? null : Version.Parse(takenOff),
    };

    static DriverOffer Offer(string source, string? version) =>
        new(Guid.NewGuid().ToString(), source, version is null ? null : Version.Parse(version), null, version ?? "?");

    static ReportRow Report(DeviceDriver device, string source, string? version) =>
        Assert.Single(source == DriverOffer.WindowsUpdate
            ? DriverReport.Build([device], [(Nic, Offer(source, version))], new Dictionary<string, DriverOffer>())
            : DriverReport.Build([device], [], new Dictionary<string, DriverOffer> { [Nic] = Offer(source, version) }));

    [Theory]
    [InlineData(DriverOffer.WindowsUpdate)]
    [InlineData(DriverOffer.Catalog)]
    public void The_report_offers_only_newer_than_the_driver_taken_off(string source)
    {
        var device = Device("10.50.0.0", takenOff: "10.65.0.0");

        Assert.Equal((Verdict.UpToDate, false), (Report(device, source, "10.65.0.0").Verdict, Report(device, source, "10.65.0.0").Selected));
        Assert.Null(Report(device, source, "10.60.0.0").Offer); // older than the one taken off
        Assert.Null(Report(device, source, null).Offer);        // nothing says it is newer
        Assert.True(Report(device, source, "10.70.0.0").Selected);
        Assert.True(Report(Device("10.50.0.0"), source, "10.65.0.0").Selected); // never taken off: offered as before
    }

    [Fact]
    public void A_device_left_without_any_driver_is_offered_the_one_taken_off() =>
        Assert.NotNull(Report(Device("", takenOff: "10.65.0.0", problem: 28), DriverOffer.Catalog, "10.65.0.0").Offer);

    [Fact]
    public void The_catalog_leaves_it_out_whichever_search_found_it()
    {
        CatalogEntry Entry(string id, string version) => new(id, id, "Windows 11", "Drivers", new DateTime(2025, 1, 1), Version.Parse(version), 1);
        var (old, bad, fine) = (Entry("old", "10.60.0.0"), Entry("bad", "10.65.0.0"), Entry("fine", "10.70.0.0"));
        var device = Device("10.50.0.0", takenOff: "10.65.0.0");

        Assert.Equal(["fine"], Catalog.Newer(device, [old, bad, fine], [], None, None).Versions.Select(v => v.UpdateId));
        Assert.Equal(["fine"], Catalog.Newer(device, [], [old, bad, fine], None, None).Versions.Select(v => v.UpdateId));
    }

    [Fact]
    public void Windows_update_s_listing_knows_it_by_the_device_it_is_for()
    {
        DeviceDriver[] devices = [Device("10.50.0.0", takenOff: "10.65.0.0")];

        Assert.True(InstalledDrivers.Refused(devices, Nic, new Version(10, 65, 0, 0)));
        Assert.False(InstalledDrivers.Refused(devices, Nic, new Version(10, 70, 0, 0)));
        Assert.False(InstalledDrivers.Refused(devices, @"PCI\VEN_8086&DEV_15F3", new Version(10, 65, 0, 0)));
        Assert.False(InstalledDrivers.Refused(devices, null, new Version(10, 65, 0, 0)));
    }

    [Fact]
    public void Remembers_the_newest_version_taken_off_for_the_device_and_its_twins()
    {
        var known = RolledBackDrivers.With(Nothing, Device("10.70.0.0"));
        known = RolledBackDrivers.With(known, Device("10.65.0.0")); // then the one before it

        Assert.Equal(new Version(10, 70, 0, 0), RolledBackDrivers.From(known, $@"{Nic}\1"));
        Assert.Equal(new Version(10, 70, 0, 0), RolledBackDrivers.From(known, $@"{Nic.ToLowerInvariant()}\2"));
        Assert.Null(RolledBackDrivers.From(known, @"PCI\VEN_8086&DEV_15F3\1"));
        Assert.Equal(new Version(10, 75, 0, 0), RolledBackDrivers.From(RolledBackDrivers.With(known, Device("10.75.0.0")), $@"{Nic}\1"));
    }

    [Fact]
    public void Windows_own_driver_taken_off_does_not_hide_the_maker_s()
    {
        Assert.Empty(RolledBackDrivers.With(Nothing, Device("10.0.26100.1")));
        Assert.Empty(RolledBackDrivers.With(Nothing, Device("")));
        Assert.Single(RolledBackDrivers.With(Nothing, Device("10.0.0.344"))); // a maker's own 10.0
    }
}
