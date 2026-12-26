using System.IO.Compression;

namespace DriverUpdater.Setup;

/// <summary>
/// The files of the app: copied out of the zip, and taken away again. Nothing here knows Windows, so
/// the tests run anywhere. The folder is the app's own: everything in it belongs to Driver Updater,
/// except the "setup" folder, which holds the installer's copy of itself.
/// </summary>
public static class PayloadFiles
{
    public const string SetupFolder = "setup";

    /// <summary>
    /// Writes every file of the zip under <paramref name="dir"/> and returns their relative paths.
    /// A file is written beside its place and moved onto it, so an interrupted copy never leaves half an exe.
    /// <paramref name="progress"/> gets the share of bytes done, 0 to 1.
    /// </summary>
    public static HashSet<string> Extract(ZipArchive zip, string dir, Action<double>? progress = null)
    {
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = zip.Entries.Where(e => e.Name.Length > 0).ToList();
        double total = Math.Max(1, entries.Sum(e => e.Length)), done = 0;
        var buffer = new byte[81920];
        foreach (var entry in entries)
        {
            var target = Inside(dir, entry.FullName);
            var relative = Relative(dir, target);
            if (relative.Split(Path.DirectorySeparatorChar)[0].Equals(SetupFolder, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Le dossier « {SetupFolder} » est réservé : {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var partial = target + ".part";
            using (var from = entry.Open())
            using (var to = File.Create(partial))
            {
                int read;
                while ((read = from.Read(buffer, 0, buffer.Length)) > 0)
                {
                    to.Write(buffer, 0, read);
                    done += read;
                    progress?.Invoke(done / total);
                }
            }
            if (File.Exists(target)) File.Replace(partial, target, null);
            else File.Move(partial, target);
            written.Add(relative);
        }
        return written;
    }

    /// <summary>
    /// The full path of <paramref name="relative"/> under <paramref name="dir"/>. A zip entry that climbs out
    /// of it ("..\evil.exe") or names another drive is refused: the zip is trusted no more than any download.
    /// </summary>
    public static string Inside(string dir, string relative)
    {
        var root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Chemin hors du dossier d'installation : {relative}");
        return full;
    }

    /// <summary>After an update: removes what the new version no longer has (old files, leftovers of the previous installer). Best effort.</summary>
    public static void RemoveOthers(string dir, HashSet<string> keep)
    {
        if (!Directory.Exists(dir)) return;
        Prune(dir);

        void Prune(string folder)
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (IsLink(file) || keep.Contains(Relative(dir, file))) continue;
                try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            foreach (var sub in Directory.EnumerateDirectories(folder))
            {
                // Links are left alone, never followed: what they point to is not ours.
                if (IsLink(sub) || InSetupFolder(Relative(dir, sub))) continue;
                Prune(sub);
                try { Directory.Delete(sub); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // not empty: kept
            }
        }
    }

    /// <summary>
    /// Uninstall: removes everything under <paramref name="dir"/> but <paramref name="keepFile"/> (the running installer,
    /// which cannot delete itself) and the folders leading to it. Returns the files that could not be removed.
    /// </summary>
    public static List<string> RemoveAll(string dir, string? keepFile)
    {
        var failed = new List<string>();
        if (Directory.Exists(dir)) Clean(dir, keepFile is null ? null : Path.GetFullPath(keepFile), failed);
        return failed;
    }

    static void Clean(string dir, string? keepFile, List<string> failed)
    {
        foreach (var file in Directory.EnumerateFiles(dir))
        {
            if (keepFile is not null && string.Equals(Path.GetFullPath(file), keepFile, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed.Add(file); }
        }
        foreach (var sub in Directory.EnumerateDirectories(dir))
        {
            // A link is removed, never followed.
            if (IsLink(sub))
            {
                try { Directory.Delete(sub); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed.Add(sub); }
                continue;
            }
            Clean(sub, keepFile, failed);
        }
        try { Directory.Delete(dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    // Path.GetRelativePath, which the .NET Framework does not have, for a path known to be inside.
    static string Relative(string dir, string inside) =>
        Path.GetFullPath(inside).Substring(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar).Length + 1);

    static bool InSetupFolder(string relative) =>
        relative.Split(Path.DirectorySeparatorChar)[0].Equals(SetupFolder, StringComparison.OrdinalIgnoreCase);
}
