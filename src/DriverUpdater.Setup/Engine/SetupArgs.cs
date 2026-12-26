namespace DriverUpdater.Setup;

/// <summary>
/// What the command line asks for. The switches are Inno Setup's (the previous installer), so the
/// scripts and the CI test written for it keep working: /VERYSILENT, /SUPPRESSMSGBOXES, /NORESTART,
/// /LOG=file. /uninstall is what Windows' app list runs; /modify is its "Modifier" button.
/// </summary>
public sealed record SetupArgs(bool Uninstall, bool Silent, string? LogPath)
{
    public static SetupArgs Parse(IEnumerable<string> args)
    {
        bool uninstall = false, silent = false;
        string? log = null;
        foreach (var raw in args)
        {
            var arg = raw.TrimStart('/', '-');
            if (arg.Equals("uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
            else if (arg.Equals("verysilent", StringComparison.OrdinalIgnoreCase) || arg.Equals("silent", StringComparison.OrdinalIgnoreCase)) silent = true;
            else if (arg.StartsWith("log=", StringComparison.OrdinalIgnoreCase) && arg.Length > 4) log = arg.Substring(4).Trim('"');
        }
        return new SetupArgs(uninstall, silent, log);
    }
}
