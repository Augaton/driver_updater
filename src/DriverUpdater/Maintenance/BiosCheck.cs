using System.IO;
using System.Net;
using System.Net.Http;

namespace DriverUpdater.Maintenance;

/// <summary>
/// Asks the PC's maker for its latest BIOS, or Microsoft when the maker has no list to read. They
/// are told the model, or the firmware's ID, and nothing else; only a version and a date come back
/// (<see cref="BiosRules"/>): the BIOS itself is never downloaded.
/// </summary>
public static class BiosCheck
{
    const int MaxBytes = 16 << 20; // Dell's lists weigh a few hundred KB

    /// <summary>
    /// The latest BIOS, or null when neither the maker nor Microsoft lists one for this model.
    /// Throws when they cannot be reached: that says nothing about the BIOS.
    /// </summary>
    public static async Task<BiosRelease?> LatestAsync(BiosIdentity pc)
    {
        // The addresses are fixed: no redirect elsewhere.
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true })
        {
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxBytes,
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DriverUpdater");
        var latest = BiosRules.MakerOf(pc) switch
        {
            BiosMaker.Lenovo => await LenovoAsync(http, pc).ConfigureAwait(false),
            BiosMaker.Dell => await DellAsync(http, pc).ConfigureAwait(false),
            BiosMaker.Hp when BiosRules.HpUrl(pc.Board) is { } url => await HpAsync(http, url, pc).ConfigureAwait(false),
            BiosMaker.Asus when pc.Board.Length > 0 =>
                BiosRules.AsusBios(await http.GetStringAsync(BiosRules.AsusUrl(pc.Board)).ConfigureAwait(false), pc.Version),
            _ => null,
        };
        if (latest is null && pc.FirmwareId is { } firmware)
            latest = BiosRules.MicrosoftBios(await http.GetStringAsync(BiosRules.MicrosoftUrl(firmware)).ConfigureAwait(false), pc);
        return latest;
    }

    static async Task<BiosRelease?> LenovoAsync(HttpClient http, BiosIdentity pc)
    {
        bool windows11 = Environment.OSVersion.Version.Build >= 22000;
        // A model sold with one Windows may have no list for the other, or one without the BIOS: it is the same BIOS.
        foreach (var windows in new[] { windows11, !windows11 })
        {
            if (BiosRules.LenovoCatalogUrl(pc.Model, windows) is not { } url) return null;
            using var response = await http.GetAsync(url).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) continue;
            response.EnsureSuccessStatusCode();
            if (BiosRules.LenovoBiosUrl(await response.Content.ReadAsStreamAsync().ConfigureAwait(false)) is not { } bios) continue;
            using var package = new MemoryStream(await http.GetByteArrayAsync(bios).ConfigureAwait(false));
            return BiosRules.LenovoBios(package, pc.Version);
        }
        return null;
    }

    static async Task<BiosRelease?> HpAsync(HttpClient http, string url, BiosIdentity pc)
    {
        using var response = await http.GetAsync(url).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // a consumer PC
        response.EnsureSuccessStatusCode();
        return BiosRules.HpBios(await response.Content.ReadAsStreamAsync().ConfigureAwait(false), pc.Version);
    }

    static async Task<BiosRelease?> DellAsync(HttpClient http, BiosIdentity pc)
    {
        if (pc.Sku.Length == 0) return null;
        var folder = Directory.CreateTempSubdirectory("DriverUpdater-");
        try
        {
            string? url;
            using (var index = await CabinetAsync(http, BiosRules.DellIndexUrl, folder).ConfigureAwait(false))
                url = BiosRules.DellCatalogUrl(index, pc.Sku);
            if (url is null) return null;
            using var catalog = await CabinetAsync(http, url, folder).ConfigureAwait(false);
            return BiosRules.DellBios(catalog, pc.Sku, pc.Version);
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // In use (an antivirus reading it): the temporary folder is cleaned anyway.
            }
        }
    }

    /// <summary>
    /// The one file in a cabinet of Dell's, unpacked by Windows' own tool. Taken whatever its name:
    /// expand.exe reports success on these without an .xml file coming out.
    /// </summary>
    static async Task<FileStream> CabinetAsync(HttpClient http, string url, DirectoryInfo folder)
    {
        var target = folder.CreateSubdirectory(Guid.NewGuid().ToString("N"));
        var cab = target.FullName + ".cab";
        await File.WriteAllBytesAsync(cab, await http.GetByteArrayAsync(url).ConfigureAwait(false)).ConfigureAwait(false);
        int code = await DriverCatalog.RunAsync(Path.Combine(Environment.SystemDirectory, "expand.exe"), cab, "-F:*", target.FullName).ConfigureAwait(false);
        return target.GetFiles().FirstOrDefault()?.OpenRead()
            ?? throw new InvalidDataException(L.F("extraction impossible (code {0})", code));
    }
}
