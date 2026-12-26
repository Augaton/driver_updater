using System.Text;
using Xunit;

// The makers' BIOS lists: a wrong verdict here would send people to flash a BIOS for nothing, or
// tell them an old one is the latest. The fixtures are real answers (December 2026), cut down.
public sealed class BiosTests
{
    static Stream Fixture(string name) => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
    static Stream Text(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));
    static BiosIdentity Pc(string maker, string boardMaker = "") => new(maker, "", "", boardMaker, "", "");

    [Theory]
    [InlineData("LENOVO", "LENOVO", BiosMaker.Lenovo)]
    [InlineData("Dell Inc.", "Dell Inc.", BiosMaker.Dell)]
    [InlineData("Alienware", "Alienware", BiosMaker.Dell)]
    [InlineData("ASUSTeK COMPUTER INC.", "ASUSTeK COMPUTER INC.", BiosMaker.Asus)]
    [InlineData("System manufacturer", "ASUSTeK COMPUTER INC.", BiosMaker.Asus)] // home-built: the board names itself
    [InlineData("Micro-Star International Co., Ltd.", "Micro-Star International Co., Ltd.", null)]
    [InlineData("", "", null)]
    public void Knows_whose_list_to_read(string system, string board, BiosMaker? expected) =>
        Assert.Equal(expected, BiosRules.MakerOf(Pc(system, board)));

    [Theory]
    [InlineData("82WK", true, "https://download.lenovo.com/catalog/82WK_Win11.xml")]
    [InlineData("20XWCTO1WW", false, "https://download.lenovo.com/catalog/20XW_Win10.xml")]
    [InlineData("INVALID", true, null)]
    [InlineData("", true, null)]
    public void Finds_a_lenovo_list_by_machine_type(string model, bool windows11, string? expected) =>
        Assert.Equal(expected, BiosRules.LenovoCatalogUrl(model, windows11));

    [Fact]
    public void Finds_the_bios_in_a_lenovo_list_on_lenovo_s_server_only()
    {
        using var catalog = Fixture("lenovo-catalog.xml");
        Assert.Equal("https://download.lenovo.com/consumer/mobiles/kwcn54ww_2_.xml", BiosRules.LenovoBiosUrl(catalog));
        Assert.Null(BiosRules.LenovoBiosUrl(Text("<packages><package><location>https://download.lenovo.com.example/x.xml</location><category>BIOS UEFI</category></package></packages>")));
        Assert.Null(BiosRules.LenovoBiosUrl(Text("<html><p>Not found")));
    }

    [Theory]
    [InlineData("KWCN54WW", BiosVerdict.UpToDate)]
    [InlineData("KWCN51WW", BiosVerdict.Update)]
    [InlineData("KWCN47WW", BiosVerdict.Unclear)] // in neither of Lenovo's lists: not guessed
    [InlineData("", BiosVerdict.Unclear)]
    public void Follows_lenovo_s_own_lists_of_versions(string installed, BiosVerdict expected)
    {
        using var package = Fixture("lenovo-bios.xml");
        Assert.Equal(new BiosRelease("KWCN54WW", new DateTime(2025, 11, 17), expected), BiosRules.LenovoBios(package, installed));
    }

    [Fact]
    public void Finds_a_dell_list_by_system_id_on_dell_s_server_only()
    {
        using (var index = Fixture("dell-index.xml"))
            Assert.Equal("https://downloads.dell.com/FOLDER15376027M/1/Inspiron_0B65.cab", BiosRules.DellCatalogUrl(index, "0b65"));
        using (var index = Fixture("dell-index.xml"))
            Assert.Null(BiosRules.DellCatalogUrl(index, "FFFF"));

        static Stream Index(string path) => Text($"""
            <ManifestIndex xmlns="openmanage/cm/dm"><GroupManifest><Model systemID="0B65" /><ManifestInformation path="{path}" /></GroupManifest></ManifestIndex>
            """);
        Assert.NotNull(BiosRules.DellCatalogUrl(Index("A/1/b.cab"), "0B65"));
        Assert.Null(BiosRules.DellCatalogUrl(Index("../b.cab"), "0B65"));
        Assert.Null(BiosRules.DellCatalogUrl(Index("A/1/b.exe"), "0B65"));
    }

    [Theory]
    [InlineData("1.46.0", BiosVerdict.UpToDate)]
    [InlineData("1.9.0", BiosVerdict.Update)]  // 9 comes before 46, as numbers and not as text
    [InlineData("1.47.0", BiosVerdict.UpToDate)]
    [InlineData("A12", BiosVerdict.Unclear)]
    public void Compares_dell_s_newest_bios(string installed, BiosVerdict expected)
    {
        using var catalog = Fixture("dell-catalog.xml");
        Assert.Equal(new BiosRelease("1.46.0", new DateTime(2026, 12, 16), expected), BiosRules.DellBios(catalog, "0B65", installed));
    }

    [Fact]
    public void Dell_s_newest_goes_by_version_not_by_date()
    {
        static string Bios(string version, string date) =>
            $"""<SoftwareComponent vendorVersion="{version}" releaseDate="{date}"><ComponentType value="BIOS" /><Model systemID="0B65" /></SoftwareComponent>""";
        BiosRelease? Latest(string installed, params string[] list) =>
            BiosRules.DellBios(Text($"""<Manifest xmlns="openmanage/cm/dm">{string.Concat(list)}</Manifest>"""), "0B65", installed);

        // Published again after its successor, as Dell did with the Inspiron 3520's 1.34.0.
        Assert.Equal("1.35.0", Latest("1.35.0", Bios("1.35.0", "September 16, 2025"), Bios("1.34.0", "July 23, 2026"))!.Version);
        Assert.Equal(("A12", BiosVerdict.Update), Latest("A09", Bios("A12", "May 02, 2014"), Bios("A09", "May 02, 2013")) is { } old ? (old.Version, old.Verdict) : default);
        Assert.Null(Latest("1.0.0")); // a model without any BIOS listed
    }

    [Theory]
    [InlineData("1846", BiosVerdict.UpToDate)]
    [InlineData("1836", BiosVerdict.Update)]
    [InlineData("1850", BiosVerdict.UpToDate)] // a beta, ahead of the last release
    [InlineData("G614JV.331", BiosVerdict.Update)] // a laptop puts its model first
    [InlineData("American Megatrends", BiosVerdict.Unclear)]
    public void Compares_asus_s_newest_released_bios(string installed, BiosVerdict expected)
    {
        using var reader = new StreamReader(Fixture("asus-bios.json"));
        Assert.Equal(new BiosRelease("1846", new DateTime(2026, 11, 20), expected), BiosRules.AsusBios(reader.ReadToEnd(), installed));
    }

    [Theory]
    [InlineData("""{"Result":null,"Status":"FAIL","Message":"FAIL"}""")] // a model ASUS does not know
    [InlineData("""{"Result":{"Obj":[{"Name":"BIOS","Files":[{"Version":"4016","IsRelease":"0"}]}]}}""")] // betas only
    [InlineData("<html>Access Denied</html>")]
    [InlineData("[]")]
    public void Says_nothing_without_a_released_asus_bios(string answer) => Assert.Null(BiosRules.AsusBios(answer, "4004"));

    [Fact]
    public void Asks_asus_for_the_board_by_its_exact_name() =>
        Assert.EndsWith("&model=TUF%20GAMING%20B650-PLUS%20WIFI", BiosRules.AsusUrl("TUF GAMING B650-PLUS WIFI"));

    [Fact]
    public void Shows_only_what_looks_like_a_version()
    {
        Assert.Null(BiosRules.LenovoBios(Text("""<Package version="Click here: http://example.com" />"""), "KWCN54WW"));
        Assert.Null(BiosRules.LenovoBios(Text("""<!DOCTYPE x [<!ENTITY a "1.0">]><Package version="&a;" />"""), "KWCN54WW"));
    }
}
