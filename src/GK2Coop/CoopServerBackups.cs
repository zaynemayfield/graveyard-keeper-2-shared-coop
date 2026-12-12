using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Logging;

namespace GK2Coop
{
    internal static class CoopServerBackups
    {
        private static string folder, slot;
        private static int seconds, retention;
        private static DateTime nextBackup;
        private static bool foundPrevious;
        private static ManualLogSource log;
        internal static string LastError { get; private set; }

        internal static void Init(string backupFolder, string saveSlot, int interval, int keep, ManualLogSource source)
        {
            folder = backupFolder;
            slot = saveSlot;
            seconds = interval;
            retention = keep;
            log = source;
        }

        private static string[] Archives() => Directory.EnumerateFiles(folder, slot + "-*.zip")
            .Where(file => Regex.IsMatch(Path.GetFileName(file),
                "\\A" + Regex.Escape(slot) + "-[0-9]{8}-[0-9]{9}-[0-9a-f]{8}\\.zip\\z"))
            .OrderByDescending(file => file, StringComparer.Ordinal).ToArray();

        internal static void AfterSave(string saveFolder, string rulesRoot, string profileRoot, bool requested)
        {
            LastError = null;
            if (!requested && seconds == 0) return;
            string temporary = null;
            DateTime now = DateTime.UtcNow;
            try
            {
                if (!foundPrevious)
                {
                    Directory.CreateDirectory(folder);
                    string latest = Archives().FirstOrDefault();
                    if (latest != null) nextBackup = File.GetLastWriteTimeUtc(latest).AddSeconds(seconds);
                    foundPrevious = true;
                }
                if (!requested && now < nextBackup) return;

                string name = slot + "-" + now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip";
                string archivePath = Path.Combine(folder, name);
                temporary = archivePath + ".tmp";
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        Add(zip, saveFolder, slot + ".dat", required: true);
                        Add(zip, saveFolder, slot + ".info", required: true);
                        foreach (string suffix in new[] { ".txt", ".stack-limits.txt", ".regrowth.tsv" })
                            Add(zip, rulesRoot, "GK2Coop/world-rules/" + slot + suffix);
                        string relativeProfiles = "GK2Coop/players/" + slot + "/";
                        string profileFolder = Path.Combine(profileRoot, relativeProfiles);
                        if (Directory.Exists(profileFolder))
                            foreach (string profile in Directory.EnumerateFiles(profileFolder))
                            {
                                var leaf = Path.GetFileName(profile);
                                if (Regex.IsMatch(leaf, @"\A[0-9a-f]{32}\.(dat|txt)\z"))
                                    Add(zip, profileRoot, relativeProfiles + leaf);
                            }
                    }
                    file.Flush(flushToDisk: true);
                }
                File.Move(temporary, archivePath);
                nextBackup = now.AddSeconds(seconds);
                log.LogInfo("Created server backup " + name + ".");
                foreach (string old in Archives().Skip(retention)) File.Delete(old);
            }
            catch (Exception ex)
            {
                LastError = "Server backup failed: " + Plugin.Unwrap(ex).Message;
                log.LogWarning(LastError);
                if (nextBackup <= now) nextBackup = now.AddSeconds(60);
            }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (IOException ex) { log.LogWarning("Could not clean up backup staging: " + ex.Message); }
                    catch (UnauthorizedAccessException ex) { log.LogWarning("Could not clean up backup staging: " + ex.Message); }
                }
            }
        }

        private static void Add(ZipArchive zip, string root, string relative, bool required = false)
        {
            string local = Path.Combine(root, relative);
            if (!required && !File.Exists(local)) return;
            var entry = zip.CreateEntry(relative, CompressionLevel.Fastest);
            var modified = File.GetLastWriteTime(local);
            if (modified.Year >= 1980 && modified.Year <= 2107) entry.LastWriteTime = modified;
            using (var input = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = entry.Open())
                input.CopyTo(output);
        }
    }
}
