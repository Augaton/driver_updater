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
    [InlineData("HP", "HP", BiosMaker.Hp)]
    [InlineData("Hewlett-Packard", "Hewlett-Packard", BiosMaker.Hp)]
    [InlineData("HPE", "HPE", null)] // servers, another company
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

    [Theory]
    [InlineData("8b41", "https://ftp.hp.com/pub/pcbios/8B41/8B41.xml")]
    [InlineData("TUF GAMING", null)]
    [InlineData("../8", null)]
    public void Finds_an_hp_list_by_system_id(string board, string? expected) => Assert.Equal(expected, BiosRules.HpUrl(board));

    [Theory]
    [InlineData("T82 Ver. 01.26.01", BiosVerdict.UpToDate)]
    [InlineData("T82 Ver. 01.22.00", BiosVerdict.Update)] // HP wrote this one "1.22.00"
    [InlineData("F.26", BiosVerdict.Unclear)]
    public void Compares_hp_s_newest_bios(string installed, BiosVerdict expected)
    {
        using var list = Fixture("hp-bios.xml");
        Assert.Equal(new BiosRelease("01.26.01", new DateTime(2026, 11, 16), expected), BiosRules.HpBios(list, installed));
        Assert.Null(BiosRules.HpBios(Text("<BIOS><SysId>8895</SysId></BIOS>"), installed));
    }

    static BiosRelease? Microsoft(string page, string maker, string installed) =>
        BiosRules.MicrosoftBios(page, Pc(maker) with { Version = installed });

    static string Page(string name) => new StreamReader(Fixture(name)).ReadToEnd();

    // A catalog page as Microsoft lays it out, down to what is read in it: newest first.
    static string Page(string maker, params string[] versions) => string.Concat(versions.Select((version, i) => $"""
        <tr id="00000000-0000-0000-0000-00000000000{i}_R{i}"><td id="x_C1_R{i}">{maker} Firmware Driver Update ({version})</td>
        <td id="x_C3_R{i}">Drivers (Firmware)</td><td id="x_C4_R{i}">{12 - i}/1/2026</td><td id="x_C5_R{i}">{version}</td></tr>
        """));

    [Theory]
    [InlineData("V1.03", BiosVerdict.UpToDate)]
    [InlineData("V1.01", BiosVerdict.Update)]
    [InlineData("V1.05", BiosVerdict.Unclear)] // not in the list, Acer may be ahead: not guessed
    [InlineData("", BiosVerdict.Unclear)]
    public void Compares_with_microsoft_s_catalog(string installed, BiosVerdict expected) =>
        Assert.Equal(new BiosRelease("1.0.3.0", new DateTime(2026, 10, 25), expected, FromMicrosoft: true),
            Microsoft(Page("bios-acer.html"), "Acer", installed));

    [Theory]
    [InlineData("Acer", "V1.15", "0.0.1.17", "0.0.1.15", BiosVerdict.Update)] // Acer's other way
    [InlineData("Micro-Star International Co., Ltd.", "E2651IMS.30F", "3.0.1.0", "3.0.0.15", BiosVerdict.Update)]
    [InlineData("Micro-Star International Co., Ltd.", "E2651IMS.310", "3.0.1.0", "3.0.0.15", BiosVerdict.UpToDate)]
    [InlineData("Micro-Star International Co., Ltd.", "E2651IMS.108", "3.0.1.0", "3.0.0.15", BiosVerdict.Unclear)] // the board's other version
    [InlineData("HP", "F.25", "15.26.0.0", "15.25.0.0", BiosVerdict.Update)]
    [InlineData("SAMSUNG ELECTRONICS CO., LTD.", "P08AHG.030.250101", "10.0.8.35", "10.0.7.33", BiosVerdict.Unclear)]
    public void Reads_each_maker_s_versions_in_the_catalog(string maker, string installed, string latest, string older, BiosVerdict expected)
    {
        var release = Microsoft(Page(maker, latest, older), maker, installed);
        Assert.Equal((latest, expected), (release!.Version, release.Verdict));
    }

    [Fact]
    public void Shows_nothing_from_a_list_shared_by_several_models()
    {
        Assert.Null(Microsoft(Page("bios-shared.html"), "Acer", "V1.16")); // Acer, HONOR, MSI and WIKO under Insyde's ID
        Assert.Null(Microsoft(Page("HP Inc.", "15.26.0.0", "15.12.0.0", "15.22.0.0"), "HP", "F.22")); // one maker, two series
        Assert.Null(Microsoft("<html>We did not find any results</html>", "Acer", "V1.03"));
    }

    [Fact]
    public void Asks_microsoft_for_the_firmware_id_alone() =>
        Assert.EndsWith("?q=e1ffe4c6-33e2-4190-ee0b-b3f619903416", BiosRules.MicrosoftUrl(new("{E1FFE4C6-33E2-4190-EE0B-B3F619903416}")));

    [Fact]
    public void Shows_only_what_looks_like_a_version()
    {
        Assert.Null(BiosRules.LenovoBios(Text("""<Package version="Click here: http://example.com" />"""), "KWCN54WW"));
        Assert.Null(BiosRules.LenovoBios(Text("""<!DOCTYPE x [<!ENTITY a "1.0">]><Package version="&a;" />"""), "KWCN54WW"));
    }
}
