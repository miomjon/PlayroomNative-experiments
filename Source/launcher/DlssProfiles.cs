using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PlayroomNative
{
    static class DlssProfiles
    {
        public static string FrameGenerationDirectory()
        {
            var configured = Environment.GetEnvironmentVariable("PLAYROOM_STREAMLINE_DIR");
            var folder = string.IsNullOrWhiteSpace(configured) ? Path.Combine(NativePrepare.RuntimeDir, "streamline") : Path.GetFullPath(configured);
            foreach (var name in new[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll",
                "sl.pcl.dll", "sl.reflex.dll", "nvngx_dlssg.dll", "NvLowLatencyVk.dll" })
            {
                if (!File.Exists(Path.Combine(folder, name)))
                    throw new InvalidOperationException("Frame Generation needs " + name + " in runtime\\streamline. You can also set PLAYROOM_STREAMLINE_DIR to your NVIDIA Streamline runtime folder.");
            }
            return folder;
        }

        public static string ModelDirectory()
        {
            var configured = Environment.GetEnvironmentVariable("KYTY_DLSS_FOLDER");
            var folder = string.IsNullOrWhiteSpace(configured) ? Path.Combine(NativePrepare.RuntimeDir, "dlss") : Path.GetFullPath(configured);
            if (!File.Exists(Path.Combine(folder, "nvngx_dlss.dll")))
                throw new InvalidOperationException("DLSS needs nvngx_dlss.dll in runtime\\dlss. You can also set KYTY_DLSS_FOLDER to the folder containing that file.");
            return folder;
        }

        public static string Executable(Settings settings)
        {
            if (settings.UpscaleType != "dlss") return Game.Exe;
            var mode = settings.DlssMode;
            var packaged = NativePrepare.Available;
            var relinker = packaged ? Path.Combine(NativePrepare.RuntimeDir, "relinker.exe") :
                Path.Combine(Game.Root, "Build", "anykyty", "core", "relinker", "relinker.exe");
            var patchDir = packaged ? Path.Combine(NativePrepare.RuntimeDir, "patches") : Path.Combine(Game.Root, "Source", "patches");
            var basePatch = Path.Combine(patchDir, "PPSA01325.toml");
            var modePatch = Path.Combine(patchDir, "PPSA01325-dlss-" + mode + ".toml");
            var eboot = Path.Combine(Game.Root, "Build", "elf-input", "eboot.elf");
            if (!File.Exists(relinker) || !File.Exists(eboot))
                throw new InvalidOperationException("Choose your dump and press Convert / Update to prepare the files needed for DLSS.");
            if (!File.Exists(basePatch) || !File.Exists(modePatch))
                throw new InvalidOperationException("The DLSS conversion patches are missing. Use a complete PlayroomNative package.");

            var work = Path.Combine(Game.Root, "Build", "dlss");
            Directory.CreateDirectory(work);
            var exe = Path.Combine(Game.GameDir, "AstroPlayroom-dlss-" + mode + ".exe");
            var stamp = Path.Combine(work, mode + ".stamp");
            using (NativePrepare.OpenConversionLock())
            {
                var patches = File.ReadAllText(basePatch) + "\n" + File.ReadAllText(modePatch);
                string fingerprint;
                using (var sha = SHA256.Create())
                using (var input = File.OpenRead(eboot))
                {
                    var executableInfo = new FileInfo(relinker);
                    fingerprint = string.Join("\n",
                        BitConverter.ToString(sha.ComputeHash(input)),
                        BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(patches))),
                        File.GetLastWriteTimeUtc(Game.Exe).Ticks.ToString(CultureInfo.InvariantCulture),
                        executableInfo.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                        executableInfo.Length.ToString(CultureInfo.InvariantCulture));
                }
                if (File.Exists(exe) && File.Exists(Path.ChangeExtension(exe, ".registry.json")) &&
                    File.Exists(Path.ChangeExtension(exe, ".needed.json")) &&
                    File.Exists(stamp) && File.ReadAllText(stamp) == fingerprint) return exe;

                File.Delete(stamp);
                var mergedPatch = Path.Combine(work, mode + ".toml");
                File.WriteAllText(mergedPatch, patches, new UTF8Encoding(false));
                Directory.CreateDirectory(Game.LogDir);
                NativePrepare.RelinkGame(relinker, eboot, mergedPatch, exe,
                    Path.Combine(Game.LogDir, "relink_dlss_" + mode + ".log"), null, null);
                if (!File.Exists(exe)) throw new InvalidOperationException("The relinker did not write the DLSS game executable.");
                File.WriteAllText(stamp, fingerprint);
                return exe;
            }
        }
    }
}
