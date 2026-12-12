using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BepInEx;

namespace GK2Coop
{
    /// <summary>Prepares a local second Player with its own boot configuration and loader files.</summary>
    internal static class CoopDedicatedRuntime
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr reserved);

        internal static string Prepare(string source, string dataName, string owner)
        {
            string id;
            using (var hash = SHA256.Create())
                id = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(owner)), 0, 8).Replace("-", "");
            string runtime = Path.Combine(Paths.CachePath, "GK2Coop.Server-" + id);
            string staging = runtime + ".preparing";
            // Refresh from the installed game on each start. Save data and server state live elsewhere.
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            Directory.CreateDirectory(staging);
            try
            {
                foreach (string path in Directory.EnumerateFiles(source, "*.dll"))
                    CopyFile(path, Path.Combine(staging, Path.GetFileName(path)), allowLink: true);
                CopyFile(Path.Combine(source, "GraveyardKeeper2.exe"), Path.Combine(staging, "GraveyardKeeper2.exe"), allowLink: true);
                CopyFile(Path.Combine(source, "doorstop_config.ini"), Path.Combine(staging, "doorstop_config.ini"), allowLink: false);
                CopyFiles(Path.Combine(source, dataName), Path.Combine(staging, dataName), skipBoot: true);
                CopyFiles(Path.Combine(source, "MonoBleedingEdge"), Path.Combine(staging, "MonoBleedingEdge"));
                if (Directory.Exists(Path.Combine(source, "D3D12")))
                    CopyFiles(Path.Combine(source, "D3D12"), Path.Combine(staging, "D3D12"));
                string boot = Path.Combine(source, dataName, "boot.config");
                // This retail build forces a single instance in boot.config. The headless
                // process uses its own copy so the installed Player keeps the game's setting.
                File.WriteAllLines(Path.Combine(staging, dataName, "boot.config"),
                    File.ReadLines(boot).Where(line => !line.TrimStart().StartsWith("single-instance=", StringComparison.OrdinalIgnoreCase)));

                string bep = Path.Combine(staging, "BepInEx");
                CopyFiles(Path.Combine(Paths.BepInExRootPath, "core"), Path.Combine(bep, "core"));
                CopyFile(typeof(Plugin).Assembly.Location, Path.Combine(bep, "plugins", "GK2Coop.dll"), allowLink: false);
                string config = Path.Combine(Paths.ConfigPath, "com.fabio.gk2coop.cfg");
                if (File.Exists(config)) CopyFile(config, Path.Combine(bep, "config", Path.GetFileName(config)), allowLink: false);
                if (Directory.Exists(runtime)) Directory.Delete(runtime, recursive: true);
                Directory.Move(staging, runtime);
                return runtime;
            }
            finally { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
        }

        private static void CopyFiles(string source, string target, bool skipBoot = false)
        {
            Directory.CreateDirectory(target);
            foreach (string path in Directory.EnumerateFiles(source))
                if (!skipBoot || !string.Equals(Path.GetFileName(path), "boot.config", StringComparison.OrdinalIgnoreCase))
                    CopyFile(path, Path.Combine(target, Path.GetFileName(path)), allowLink: true);
            foreach (string folder in Directory.EnumerateDirectories(source))
                CopyFiles(folder, Path.Combine(target, Path.GetFileName(folder)));
        }

        private static void CopyFile(string source, string target, bool allowLink)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (!allowLink || !CreateHardLink(target, source, IntPtr.Zero))
                File.Copy(source, target);
        }
    }
}
