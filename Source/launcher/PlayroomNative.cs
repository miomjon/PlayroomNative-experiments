// PlayroomNative launcher: settings window, game start and conversion for Astro's Playroom (PPSA01325) on AnyKyty.
// Written for the C# compiler that ships with Windows (.NET Framework 4.x, C# 5), so it builds and runs without
// installing anything. Build: Tools\build_launcher.ps1. License: GPL-2.0-only (see LICENSE).
//
//   PlayroomNative.exe                     settings window with Play, Convert, Saves and Logs
//   PlayroomNative.exe --play              start the game with the saved settings and wait for it (exit code = game's)
//   PlayroomNative.exe --prepare [--game <dump folder>]
//                                          convert your dump without a window (install.ps1 -Yes), printing
//                                          "progress <0..1> <text>" lines; exit code 0 when it worked
//   --game <dump folder>                   also accepted with --play and by the window: saved as the dump location
//   --settings <file>                      use another settings file (default: PlayroomNative.settings.json here)
//   --print-env                            print the environment --play would give the game, and exit
//   --unwrap <in> <out>, --prepare-eboot <elf>   the two conversion steps alone (checks of the C# port)
//
// A release package carries a prebuilt runtime in runtime\ (relinker, system libraries, patches, fonts); --prepare
// then converts with it directly (Prepare.cs). In the source repository it runs install.ps1, which builds everything.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PlayroomNative
{
    // Settings: a flat JSON object of strings, readable and editable by hand and by RecompLauncher.
    sealed class Settings
    {
        public static readonly string[][] Defaults = new string[][] {
            new[] { "dumpDir", "" },
            new[] { "resolution", "auto" },          // auto | <width>x<height>     -> APS5_OUTPUT_RESOLUTION
            new[] { "window", "windowed" },          // windowed | fullscreen | borderless -> ANYPS5_FULLSCREEN
            new[] { "fpsLimit", "0" },               // 0 (none) | 30 | 60 | ...     -> ANYPS5_FPS_LIMIT
            new[] { "presentMode", "Mailbox" },      // Mailbox | Fifo (VSync) | Immediate -> KYTY_PRESENT_MODE
            new[] { "upscaleType", "original" },
            new[] { "dlssMode", "quality" },
            new[] { "frameGeneration", "off" },
            new[] { "upscale", "off" },              // off | fsr | cmaa2 | rcas     -> ANYPS5_UPSCALE
            new[] { "hdr", "0" },                    // 0 | 1                        -> KYTY_HDR
            new[] { "stretch", "0" },                // 0 | 1                        -> KYTY_STRETCH
            new[] { "pipelines", "default" },        // default | 0 | 1 | 2          -> KYTY_ASYNC_PIPELINES
            new[] { "gpu", "" },                     // part of a GPU name, empty = automatic -> ANYPS5_GPU
            new[] { "mouseSensitivity", "4" },       // 0.1 .. 10, written into the keyboard/mouse profile
            new[] { "mouseTouchpad", "1" },          // 1: left-drag with a free cursor swipes the touchpad
            new[] { "mouseGyro", "0" },              // 1: the captured mouse also turns the motion sensor -> ANYPS5_MOUSE_GYRO
            new[] { "mouseGyroScale", "0.5" },       // 0.1 .. 3, strength of that tilt   -> ANYPS5_MOUSE_GYRO_SCALE
            new[] { "touchKey", "Left Alt" },        // held with the mouse captured: the mouse swipes the touchpad -> ANYPS5_MOUSE_TOUCH_KEY
            new[] { "stickGyro", "1" },              // 1: pads without motion sensors: Back + right stick turns it -> ANYPS5_STICK_GYRO
            new[] { "microphone", "" },              // empty: Windows default; else a capture device name -> ANYPS5_AUDIO_IN_DEVICE
            new[] { "rumble", "100" },               // 0 .. 100 %                   -> ANYPS5_RUMBLE
            new[] { "language", "auto" },            // auto | console language number -> ANYPS5_LANGUAGE
            new[] { "overlay", "0" },                // 0 | 1 | 2                    -> ANYPS5_OVERLAY
            new[] { "compileNotice", "1" },          // 0 hides the in-game "Compiling shaders" box -> ANYPS5_COMPILE_NOTICE
            new[] { "record", "0" },                 // 1: frame telemetry and session log in Logs\measure_<time>
        };

        public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        public readonly string Path;

        public Settings(string path)
        {
            Path = path;
            foreach (var pair in Defaults) Values[pair[0]] = pair[1];
            if (!File.Exists(path)) return;
            try
            {
                var parsed = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                if (parsed == null) return;
                foreach (var entry in parsed)
                    if (entry.Value != null) Values[entry.Key] = Convert.ToString(entry.Value, CultureInfo.InvariantCulture);
            }
            catch (Exception error)
            {
                throw new InvalidDataException("Cannot read " + path + ": " + error.Message);
            }
        }

        public Settings(Settings source)
        {
            Path = source.Path;
            foreach (var pair in source.Values) Values.Add(pair.Key, pair.Value);
        }

        public string this[string key]
        {
            get { string value; return Values.TryGetValue(key, out value) ? value : ""; }
            set { Values[key] = value ?? ""; }
        }

        public string UpscaleType
        {
            get { return string.Equals(this["upscaleType"].Trim(), "dlss", StringComparison.OrdinalIgnoreCase) ? "dlss" : "original"; }
        }

        public string DlssMode
        {
            get
            {
                var mode = this["dlssMode"].Trim().ToLowerInvariant();
                switch (mode)
                {
                    case "balanced":
                    case "performance":
                    case "ultra-performance":
                        return mode;
                    default:
                        return "quality";
                }
            }
        }

        public string FrameGeneration
        {
            get
            {
                var mode = this["frameGeneration"].Trim().ToLowerInvariant();
                switch (mode)
                {
                    case "2x":
                    case "3x":
                    case "4x":
                    case "5x":
                    case "6x":
                        return mode;
                    default:
                        return "off";
                }
            }
        }

        public void Save()
        {
            var text = new StringBuilder("{\r\n");
            var keys = Values.Keys.ToList();
            for (int index = 0; index < keys.Count; ++index)
                text.Append("  ").Append(Quote(keys[index])).Append(": ").Append(Quote(Values[keys[index]]))
                    .Append(index + 1 < keys.Count ? ",\r\n" : "\r\n");
            text.Append("}\r\n");
            File.WriteAllText(Path, text.ToString(), new UTF8Encoding(false));
        }

        static string Quote(string value)
        {
            return new JavaScriptSerializer().Serialize(value ?? "");
        }
    }

    static class Game
    {
        public static string Root;      // folder of PlayroomNative.exe (the repository or the release folder)
        public static string GameDir { get { return System.IO.Path.Combine(Root, "Output", "anykyty"); } }
        public static string Exe { get { return System.IO.Path.Combine(GameDir, "AstroPlayroom.exe"); } }
        public static string LogDir { get { return System.IO.Path.Combine(Root, "Logs"); } }
        public static string SaveDir { get { return System.IO.Path.Combine(GameDir, "_sd_mem"); } }
        public const string TitleId = "PPSA01325";
        public const string InputProfile = "anyps5-input." + TitleId + ".ini";

        public static bool Converted { get { return File.Exists(Exe); } }

        // Checks a dump folder or .zar archive (see DumpSource). Returns null when it is a supported dump.
        static string checkedPath, checkedResult;
        static DateTime checkedTime;
        public static string CheckDump(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "No dump chosen.";
            try
            {
                var source = DumpSource.Find(input);
                if (source.Files != null) return CheckParamJson(System.IO.Path.Combine(source.Files, "sce_sys", "param.json"));
                // Archive: read its param.json once per file version (the window checks while the path is typed).
                var stamp = File.GetLastWriteTimeUtc(source.Zar);
                if (checkedPath == source.Zar && checkedTime == stamp) return checkedResult;
                checkedResult = CheckParamJson(source.ParamJsonFromArchive());
                checkedPath = source.Zar;
                checkedTime = stamp;
                return checkedResult;
            }
            catch (RefusedException error) { return error.Message; }
            catch (Exception error) { return "Cannot read the dump: " + error.Message; }
        }

        public static string CheckParamJson(string param)
        {
            if (!File.Exists(param)) return "No sce_sys\\param.json in this dump.";
            try
            {
                var parsed = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(param, Encoding.UTF8));
                object title;
                if (parsed == null || !parsed.TryGetValue("titleId", out title) || Convert.ToString(title) != TitleId)
                    return "This is not Astro's Playroom (" + TitleId + ").";
                object version;
                if (parsed.TryGetValue("contentVersion", out version) && Convert.ToString(version) != "01.905.000")
                    return "Version " + version + " found; only 01.905.000 is supported.";
            }
            catch (Exception error) { return "param.json is unreadable: " + error.Message; }
            return null;
        }

        // Environment for AstroPlayroom.exe from the settings. Values are checked so a typo cannot stop the game.
        public static Dictionary<string, string> Environment(Settings settings, out string telemetryDir)
        {
            var env = new Dictionary<string, string>();
            telemetryDir = null;
            var resolution = settings["resolution"].Trim().ToLowerInvariant();
            if (Regex.IsMatch(resolution, "^[0-9]{3,5}x[0-9]{3,5}$")) env["APS5_OUTPUT_RESOLUTION"] = resolution;
            switch (settings["window"].Trim().ToLowerInvariant())
            {
                case "fullscreen": env["ANYPS5_FULLSCREEN"] = "1"; break;
                case "borderless": env["ANYPS5_FULLSCREEN"] = "borderless"; break;
            }
            // RecompLauncher's Big Picture mode (controller, couch, Steam Deck): a window there would need the keyboard (F11).
            if (!env.ContainsKey("ANYPS5_FULLSCREEN") && System.Environment.GetEnvironmentVariable("RECOMPLAUNCHER_MODE") == "bigpicture")
                env["ANYPS5_FULLSCREEN"] = "1";
            double fps;
            if (double.TryParse(settings["fpsLimit"], NumberStyles.Float, CultureInfo.InvariantCulture, out fps) && fps >= 0.5)
                env["ANYPS5_FPS_LIMIT"] = fps.ToString(CultureInfo.InvariantCulture);
            var present = settings["presentMode"].Trim();
            foreach (var mode in new[] { "Mailbox", "Fifo", "Immediate" })
                if (string.Equals(present, mode, StringComparison.OrdinalIgnoreCase)) env["KYTY_PRESENT_MODE"] = mode;
            env["PLAYROOM_UPSCALE"] = settings.UpscaleType;
            if (settings.UpscaleType == "dlss") env["PLAYROOM_DLSS_MODE"] = settings.DlssMode;
            env["PLAYROOM_FRAME_GENERATION"] = settings.FrameGeneration;
            var upscale = settings["upscale"].Trim().ToLowerInvariant();
            if (upscale == "fsr" || upscale == "cmaa2" || upscale == "rcas") env["ANYPS5_UPSCALE"] = upscale;
            if (settings["hdr"] == "1") env["KYTY_HDR"] = "1";
            if (settings["stretch"] == "1") env["KYTY_STRETCH"] = "1";
            var pipelines = settings["pipelines"].Trim();
            if (pipelines == "0" || pipelines == "1" || pipelines == "2") env["KYTY_ASYNC_PIPELINES"] = pipelines;
            if (!string.IsNullOrWhiteSpace(settings["gpu"])) env["ANYPS5_GPU"] = settings["gpu"].Trim();
            env["ANYPS5_MOUSE_TOUCHPAD"] = settings["mouseTouchpad"] == "0" ? "0" : "1";
            if (settings["mouseGyro"] == "1") env["ANYPS5_MOUSE_GYRO"] = "1";
            double gyroScale;
            if (double.TryParse(settings["mouseGyroScale"], NumberStyles.Float, CultureInfo.InvariantCulture, out gyroScale) && gyroScale > 0)
                env["ANYPS5_MOUSE_GYRO_SCALE"] = Math.Max(0.1, Math.Min(3.0, gyroScale)).ToString("0.0#", CultureInfo.InvariantCulture);
            var touchKey = settings["touchKey"].Trim();
            if (touchKey.Length > 0 && touchKey != "off") env["ANYPS5_MOUSE_TOUCH_KEY"] = touchKey;
            if (settings["stickGyro"] != "0") env["ANYPS5_STICK_GYRO"] = "1";
            // A microphone that is not plugged in now would leave the game without one: use the Windows default then.
            var microphone = settings["microphone"].Trim();
            if (microphone.Length > 0 && Microphones.Names().Contains(microphone)) env["ANYPS5_AUDIO_IN_DEVICE"] = microphone;
            int rumble;
            if (int.TryParse(settings["rumble"], out rumble) && rumble >= 0 && rumble < 100) env["ANYPS5_RUMBLE"] = rumble.ToString();
            var language = settings["language"].Trim().ToLowerInvariant();
            int languageNumber;
            if (language == "auto") env["ANYPS5_LANGUAGE"] = "auto";
            else if (int.TryParse(language, out languageNumber) && languageNumber >= 0 && languageNumber <= 30) env["ANYPS5_LANGUAGE"] = language;
            var overlay = settings["overlay"].Trim();
            if (overlay == "1" || overlay == "2") env["ANYPS5_OVERLAY"] = overlay;
            if (settings["compileNotice"] == "0") env["ANYPS5_COMPILE_NOTICE"] = "0";
            if (settings["record"] == "1")
            {
                telemetryDir = System.IO.Path.Combine(LogDir, "measure_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));
                env["APS5_VIDEOOUT_TELEMETRY_DIR"] = telemetryDir;
                env["KYTY_SESSION_LOG"] = System.IO.Path.Combine(telemetryDir, "session.log");
                env["KYTY_PIPELINE_STALL_LOG_MS"] = "16";
            }
            return env;
        }

        // The mouse sensitivity lives in the keyboard/mouse profile beside the game; rewrite that one line.
        public static void ApplyInputProfile(Settings settings)
        {
            var profile = System.IO.Path.Combine(GameDir, InputProfile);
            if (!File.Exists(profile)) return;
            double sensitivity;
            if (!double.TryParse(settings["mouseSensitivity"], NumberStyles.Float, CultureInfo.InvariantCulture, out sensitivity)) return;
            sensitivity = Math.Max(0.1, Math.Min(10, sensitivity));
            var line = "MouseSensitivity = " + sensitivity.ToString("0.##", CultureInfo.InvariantCulture);
            var text = File.ReadAllText(profile);
            var updated = Regex.IsMatch(text, @"(?m)^\s*MouseSensitivity\s*=.*$")
                ? Regex.Replace(text, @"(?m)^\s*MouseSensitivity\s*=.*$", line)
                : text.TrimEnd() + "\r\n" + line + "\r\n";
            if (updated != text) File.WriteAllText(profile, updated);
        }

        // Starts the game through cmd.exe so its console output goes to Logs\anykyty_run.log and the game keeps
        // running if the launcher window is closed.
        public static Process Start(Settings settings)
        {
            if (!Converted) throw new InvalidOperationException("The game is not converted yet: press Convert first.");
            Directory.CreateDirectory(LogDir);
            ApplyInputProfile(settings);
            string telemetryDir;
            var env = Environment(settings, out telemetryDir);
            if (settings.UpscaleType == "dlss") env["KYTY_DLSS_FOLDER"] = DlssProfiles.ModelDirectory();
            if (settings.FrameGeneration != "off") env["PLAYROOM_STREAMLINE_DIR"] = DlssProfiles.FrameGenerationDirectory();
            var executable = DlssProfiles.Executable(settings);
            if (telemetryDir != null) Directory.CreateDirectory(telemetryDir);
            var log = System.IO.Path.Combine(telemetryDir ?? LogDir, telemetryDir != null ? "run.log" : "anykyty_run.log");
            var info = new ProcessStartInfo("cmd.exe", "/d /s /c \"\"" + executable + "\" > \"" + log + "\" 2>&1\"");
            info.WorkingDirectory = GameDir;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            foreach (var pair in env) info.EnvironmentVariables[pair.Key] = pair.Value;
            return Process.Start(info);
        }

        public static string ExitMessage(int code)
        {
            switch (unchecked((uint)code))
            {
                case 0: return null;
                case 0xC0000005: return "The game stopped: memory access violation (0xC0000005).";
                case 0xC0000374: return "The game stopped: heap corruption (0xC0000374).";
                case 0xC0000409: return "The game stopped after a fatal error (0xC0000409).";
                case 0xC0000135: return "A required DLL is missing (0xC0000135): convert the game again.";
                default: return "The game stopped with code " + code + " (0x" + unchecked((uint)code).ToString("X8") + ").";
            }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Game.Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string settingsPath = Path.Combine(Game.Root, "PlayroomNative.settings.json");
            string game = null;
            bool play = false, prepare = false, printEnv = false;
            for (int index = 0; index < args.Length; ++index)
            {
                var arg = args[index].ToLowerInvariant();
                if (arg == "--play") play = true;
                else if (arg == "--prepare") prepare = true;
                else if (arg == "--print-env") printEnv = true;
                else if (arg == "--unwrap" && index + 2 < args.Length)
                {
                    try { Console.WriteLine("wrote " + args[index + 2] + ", " + SelfUnwrap.Unwrap(args[index + 1], args[index + 2]) + " bytes"); return 0; }
                    catch (Exception error) { Console.Error.WriteLine("FAIL: " + args[index + 1] + ": " + error.Message); return 2; }
                }
                else if (arg == "--prepare-eboot" && index + 1 < args.Length)
                {
                    try { Console.WriteLine(SelfUnwrap.PrepareEboot(args[index + 1])); return 0; }
                    catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
                }
                else if (arg == "--game" && index + 1 < args.Length) game = args[++index];
                else if (arg == "--settings" && index + 1 < args.Length) settingsPath = Path.GetFullPath(args[++index]);
                else if (arg == "--help" || arg == "/?") { Console.WriteLine("PlayroomNative.exe [--play | --prepare] [--game <dump folder>] [--settings <file>]"); return 0; }
                else { Console.Error.WriteLine("Unknown argument: " + args[index]); return 2; }
            }
            Settings settings;
            try { settings = new Settings(settingsPath); }
            catch (Exception error)
            {
                if (!play && !prepare && !printEnv) MessageBox.Show(error.Message, "PlayroomNative", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else Console.Error.WriteLine(error.Message);
                return 3;
            }
            if (game != null) settings["dumpDir"] = Path.GetFullPath(game);
            if (!File.Exists(settingsPath) || game != null) settings.Save();

            if (printEnv)
            {
                string telemetryDir;
                foreach (var pair in Game.Environment(settings, out telemetryDir)) Console.WriteLine(pair.Key + "=" + pair.Value);
                return 0;
            }
            if (prepare) return Prepare(settings);
            if (play)
            {
                try
                {
                    using (var process = Game.Start(settings))
                    {
                        process.WaitForExit();
                        var message = Game.ExitMessage(process.ExitCode);
                        if (message != null) Console.Error.WriteLine(message + " Log: Logs\\anykyty_run.log");
                        return process.ExitCode;
                    }
                }
                catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm(settings));
            return 0;
        }

        // Headless conversion for RecompLauncher and scripts: with the prebuilt runtime of a release package it converts
        // directly; in the source repository it runs install.ps1 unattended. Either way it prints "progress" lines.
        static int Prepare(Settings settings)
        {
            if (NativePrepare.Available)
            {
                if (string.IsNullOrEmpty(settings["dumpDir"])) { Console.WriteLine("No dump folder: pass --game <folder of your PPSA01325 dump>."); return 1; }
                return NativePrepare.Run(settings["dumpDir"],
                    (fraction, text) => Console.WriteLine("progress " + fraction.ToString("0.00", CultureInfo.InvariantCulture) + " " + text),
                    Console.WriteLine);
            }
            var installer = Path.Combine(Game.Root, "install.ps1");
            if (!File.Exists(installer)) { Console.WriteLine("install.ps1 is missing beside PlayroomNative.exe."); return 1; }
            if (settings["dumpDir"].EndsWith(".zar", StringComparison.OrdinalIgnoreCase))
            { Console.WriteLine("A .zar dump is converted by the release package's PlayroomNative.exe; from source, use the dump folder."); return 1; }
            var problem = string.IsNullOrEmpty(settings["dumpDir"]) ? null : Game.CheckDump(settings["dumpDir"]);
            if (problem != null) { Console.WriteLine(problem + " Choose the folder of your decrypted PPSA01325 dump."); return 1; }
            var arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + installer + "\" -Yes -NoShortcut";
            if (!string.IsNullOrEmpty(settings["dumpDir"])) arguments += " -DumpDir \"" + settings["dumpDir"] + "\"";
            var info = new ProcessStartInfo("powershell.exe", arguments);
            info.UseShellExecute = false;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Game.Root;
            using (var process = Process.Start(info))
            {
                process.ErrorDataReceived += (sender, e) => { if (e.Data != null) Console.WriteLine(e.Data); };
                process.BeginErrorReadLine();
                string line;
                var step = new Regex(@"^==> (\d+)/(\d+)\s+(.*)$");
                while ((line = process.StandardOutput.ReadLine()) != null)
                {
                    var match = step.Match(line);
                    if (match.Success)
                    {
                        double done = (double.Parse(match.Groups[1].Value) - 1) / double.Parse(match.Groups[2].Value);
                        Console.WriteLine("progress " + done.ToString("0.00", CultureInfo.InvariantCulture) + " " + match.Groups[3].Value);
                    }
                    else Console.WriteLine(line);
                }
                process.WaitForExit();
                if (process.ExitCode == 0) Console.WriteLine("progress 1 Ready");
                return process.ExitCode;
            }
        }
    }

    sealed class LauncherForm : Form
    {
        readonly Settings settings;
        readonly TextBox dumpBox = new TextBox();
        readonly Label status = new Label();
        readonly ComboBox resolution = new ComboBox(), window = new ComboBox(), fps = new ComboBox(), present = new ComboBox(),
            upscaleType = new ComboBox(), dlssMode = new ComboBox(), frameGeneration = new ComboBox(),
            outputFilter = new ComboBox(), pipelines = new ComboBox(), language = new ComboBox(),
            overlay = new ComboBox(), microphone = new ComboBox(), touchKey = new ComboBox();
        readonly CheckBox hdr = new CheckBox(), stretch = new CheckBox(), touchpad = new CheckBox(), record = new CheckBox(),
            compileNotice = new CheckBox(), mouseGyro = new CheckBox(), stickGyro = new CheckBox();
        readonly NumericUpDown sensitivity = new NumericUpDown(), rumble = new NumericUpDown(), gyroScale = new NumericUpDown();
        readonly TextBox gpu = new TextBox();
        readonly Button play = new Button(), convert = new Button();
        readonly ToolTip tips = new ToolTip();

        static readonly string[][] Resolutions = {
            new[] { "auto", "Follow the display" }, new[] { "1920x1080", "1920 x 1080" }, new[] { "2560x1440", "2560 x 1440" },
            new[] { "3840x2160", "3840 x 2160 (4K)" } };
        static readonly string[][] Windows = { new[] { "windowed", "Windowed" }, new[] { "fullscreen", "Fullscreen" }, new[] { "borderless", "Borderless window" } };
        static readonly string[][] FpsLimits = { new[] { "0", "No limit (about 60)" }, new[] { "60", "60 FPS" }, new[] { "30", "30 FPS (steadiest)" } };
        static readonly string[][] PresentModes = { new[] { "Mailbox", "Off (low latency, default)" }, new[] { "Fifo", "On (waits for the display)" }, new[] { "Immediate", "Off (may tear)" } };
        static readonly string[][] UpscaleTypes = { new[] { "original", "Game Original (TAA)" }, new[] { "dlss", "DLSS" } };
        static readonly string[][] DlssModes = {
            new[] { "quality", "Quality" }, new[] { "balanced", "Balanced" }, new[] { "performance", "Performance" },
            new[] { "ultra-performance", "Ultra Performance" } };
        static readonly string[][] FrameGenerationModes = {
            new[] { "off", "Off" }, new[] { "2x", "2×" }, new[] { "3x", "3×" }, new[] { "4x", "4×" },
            new[] { "5x", "5×" }, new[] { "6x", "6×" } };
        static readonly string[][] OutputFilters = { new[] { "off", "Off" }, new[] { "fsr", "AMD FSR 1 + sharpening" }, new[] { "cmaa2", "CMAA2 anti-aliasing" }, new[] { "rcas", "Sharpening only" } };
        static readonly string[][] PipelineModes = { new[] { "default", "Default" }, new[] { "2", "Fewer stutters on a first run" }, new[] { "0", "Always wait (no missing objects)" } };
        static readonly string[][] Languages = {
            new[] { "auto", "Follow Windows" }, new[] { "1", "English (US)" }, new[] { "18", "English (UK)" }, new[] { "5", "Italian" },
            new[] { "2", "French" }, new[] { "4", "German" }, new[] { "3", "Spanish" }, new[] { "20", "Spanish (Latin America)" },
            new[] { "7", "Portuguese (Portugal)" }, new[] { "17", "Portuguese (Brazil)" }, new[] { "6", "Dutch" }, new[] { "8", "Russian" },
            new[] { "16", "Polish" }, new[] { "0", "Japanese" }, new[] { "9", "Korean" }, new[] { "11", "Chinese (Simplified)" },
            new[] { "10", "Chinese (Traditional)" } };
        static readonly string[][] TouchKeys = { new[] { "Left Alt", "Left Alt" }, new[] { "Left Ctrl", "Left Ctrl" }, new[] { "CapsLock", "Caps Lock" },
            new[] { "Mouse X1", "Mouse side button (back)" }, new[] { "Mouse X2", "Mouse side button (forward)" }, new[] { "off", "Off" } };
        static readonly string[][] Overlays = { new[] { "0", "Off (F10 shows it)" }, new[] { "1", "FPS page" }, new[] { "2", "Detailed page" } };

        public LauncherForm(Settings settings)
        {
            this.settings = settings;
            Text = "PlayroomNative - Astro's Playroom";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 610);

            var y = 12;
            var gameBox = Group("Game", ref y, 92);
            AddLabel(gameBox, "Dump", 24);
            dumpBox.SetBounds(60, 21, 330, 23);
            dumpBox.Text = settings["dumpDir"];
            dumpBox.TextChanged += delegate { RefreshStatus(); };
            gameBox.Controls.Add(dumpBox);
            tips.SetToolTip(dumpBox, "Your dump folder (with eboot.bin and sce_sys), or its .zar archive.");
            var browse = new Button { Text = "Folder..." };
            browse.SetBounds(396, 20, 70, 25);
            browse.Click += delegate { Browse(); };
            gameBox.Controls.Add(browse);
            var browseZar = new Button { Text = ".zar..." };
            browseZar.SetBounds(470, 20, 66, 25);
            browseZar.Click += delegate { BrowseArchive(); };
            gameBox.Controls.Add(browseZar);
            tips.SetToolTip(browseZar, "A dump packed as one ZArchive (.zar) file; the game reads its data from the archive.");
            status.SetBounds(12, 56, 420, 30);
            gameBox.Controls.Add(status);
            convert.SetBounds(446, 55, 90, 27);
            convert.Click += delegate { Convert(); };
            gameBox.Controls.Add(convert);

            var graphics = Group("Graphics", ref y, 290);
            int row = 24;
            AddChoice(graphics, "Resolution", resolution, Resolutions, "resolution", ref row, true,
                "Output resolution reported to the game. 2560x1440 or more makes the game render at 4K. Type WIDTHxHEIGHT for another size.");
            AddChoice(graphics, "Window", window, Windows, "window", ref row, false, "F11 switches fullscreen while the game runs.");
            AddChoice(graphics, "Frame rate limit", fps, FpsLimits, "fpsLimit", ref row, false, "The game speed follows real time at any frame rate.");
            AddChoice(graphics, "VSync", present, PresentModes, "presentMode", ref row, false, "On removes tearing and adds a little input delay.");
            AddChoice(graphics, "Upscale type", upscaleType, UpscaleTypes, "upscaleType", ref row, false,
                "Use the original temporal antialiasing or NVIDIA DLSS Super Resolution.");
            AddChoice(graphics, "DLSS mode", dlssMode, DlssModes, "dlssMode", ref row, false,
                "Changes the scene render resolution with DLSS selected.");
            dlssMode.Enabled = ChoiceValue(upscaleType) == "dlss";
            upscaleType.SelectedIndexChanged += delegate { dlssMode.Enabled = ChoiceValue(upscaleType) == "dlss"; };
            AddChoice(graphics, "Frame Generation", frameGeneration, FrameGenerationModes, "frameGeneration", ref row, false,
                "Higher multipliers depend on the GPU and installed driver. The log shows the multiplier in use.");
            AddChoice(graphics, "Output filter", outputFilter, OutputFilters, "upscale", ref row, false,
                "Presentation filter for when the window is larger than the game's image.");
            hdr.Text = "HDR output (when the display supports it)";
            hdr.SetBounds(12, row, 270, 22);
            hdr.Checked = settings["hdr"] == "1";
            graphics.Controls.Add(hdr);
            stretch.Text = "Stretch to the window";
            stretch.SetBounds(300, row, 200, 22);
            stretch.Checked = settings["stretch"] == "1";
            graphics.Controls.Add(stretch);

            var controls = Group("Controls", ref y, 200);
            AddLabel(controls, "Mouse speed", 24);
            sensitivity.SetBounds(160, 21, 70, 23);
            sensitivity.DecimalPlaces = 1;
            sensitivity.Increment = 0.5m;
            sensitivity.Minimum = 0.1m;
            sensitivity.Maximum = 10m;
            sensitivity.Value = Clamp(settings["mouseSensitivity"], 0.1m, 10m, 4m);
            controls.Controls.Add(sensitivity);
            tips.SetToolTip(sensitivity, "Camera speed with the mouse (middle button or F7 captures the mouse).");
            AddLabel(controls, "Vibration %", 24, 300);
            rumble.SetBounds(400, 21, 70, 23);
            rumble.Minimum = 0;
            rumble.Maximum = 100;
            rumble.Increment = 10;
            rumble.Value = Clamp(settings["rumble"], 0, 100, 100);
            controls.Controls.Add(rumble);
            touchpad.Text = "Touchpad swipe with the mouse (free cursor + left-button drag)";
            touchpad.SetBounds(12, 54, 420, 22);
            touchpad.Checked = settings["mouseTouchpad"] != "0";
            controls.Controls.Add(touchpad);
            mouseGyro.Text = "Mouse also tilts the controller (motion sections, mouse captured)";
            mouseGyro.SetBounds(12, 80, 380, 22);
            AddLabel(controls, "Strength", 83, 400);
            gyroScale.SetBounds(460, 80, 60, 23);
            gyroScale.DecimalPlaces = 1;
            gyroScale.Increment = 0.1m;
            gyroScale.Minimum = 0.1m;
            gyroScale.Maximum = 3m;
            gyroScale.Value = Clamp(settings["mouseGyroScale"], 0.1m, 3m, 0.5m);
            controls.Controls.Add(gyroScale);
            tips.SetToolTip(gyroScale, "How far the mouse tilts the controller: 1 is AnyKyty's own scale, lower is gentler.");
            mouseGyro.Checked = settings["mouseGyro"] == "1";
            controls.Controls.Add(mouseGyro);
            tips.SetToolTip(mouseGyro, "While the mouse is the camera (middle button or F7), moving it also turns the controller's motion sensor.");
            stickGyro.Text = "Pads without motion sensors: hold Back + right stick to tilt";
            stickGyro.SetBounds(12, 106, 500, 22);
            stickGyro.Checked = settings["stickGyro"] != "0";
            controls.Controls.Add(stickGyro);
            tips.SetToolTip(stickGyro, "Xbox and other pads: Back (View) held with the right stick turns the motion sensor instead of the camera. DualSense, DualShock 4 and Switch Pro use their own sensor.");
            int touchRow = 165;
            AddLabel(controls, "Microphone", 138);
            microphone.SetBounds(160, 135, 370, 23);
            microphone.DropDownStyle = ComboBoxStyle.DropDownList;
            microphone.Items.Add("Windows default");
            foreach (var name in Microphones.Names()) microphone.Items.Add(name);
            if (settings["microphone"].Length > 0 && !microphone.Items.Contains(settings["microphone"])) microphone.Items.Add(settings["microphone"]);
            microphone.SelectedIndex = settings["microphone"].Length > 0 ? microphone.Items.IndexOf(settings["microphone"]) : 0;
            controls.Controls.Add(microphone);
            AddChoice(controls, "Touchpad key", touchKey, TouchKeys, "touchKey", ref touchRow, false,
                "With the mouse captured (middle button or F7), hold this key and move the mouse to swipe the touchpad.");
            tips.SetToolTip(microphone, "The game asks you to blow into the microphone in a few places. A DualSense on USB is a microphone too. One that is not plugged in when the game starts falls back to the Windows default.");

            var advanced = Group("Advanced", ref y, 186);
            row = 24;
            AddChoice(advanced, "Game language", language, Languages, "language", ref row, false, "Console language the game uses.");
            AddChoice(advanced, "Performance overlay", overlay, Overlays, "overlay", ref row, false, "F10 cycles the overlay in game.");
            AddChoice(advanced, "Shader compiling", pipelines, PipelineModes, "pipelines", ref row, false,
                "What the game does while a new graphics pipeline compiles.");
            AddLabel(advanced, "GPU (part of its name)", row + 3);
            gpu.SetBounds(160, row, 160, 23);
            gpu.Text = settings["gpu"];
            advanced.Controls.Add(gpu);
            tips.SetToolTip(gpu, "Empty: automatic. For example geforce or radeon.");
            record.Text = "Record frame times (Logs\\measure_...)";
            record.SetBounds(330, row + 1, 220, 22);
            record.Checked = settings["record"] == "1";
            advanced.Controls.Add(record);
            compileNotice.Text = "Show the \"Compiling shaders\" notice in game";
            compileNotice.SetBounds(12, row + 30, 400, 22);
            compileNotice.Checked = settings["compileNotice"] != "0";
            advanced.Controls.Add(compileNotice);
            tips.SetToolTip(compileNotice, "The small box in a corner while new shaders compile. Hiding it does not remove the short stutter it explains. The progress screen at startup always shows.");

            play.Text = "Play";
            play.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            play.SetBounds(12, y + 4, 140, 38);
            play.Click += delegate { Play(); };
            Controls.Add(play);
            AddButton("Saves", 170, y + 10, delegate { OpenFolder(Game.SaveDir); });
            AddButton("Logs", 260, y + 10, delegate { OpenFolder(Game.LogDir); });
            AddButton("Save", 350, y + 10, delegate { Collect(); SaveSettings(); });
            AddButton("Close", 448, y + 10, delegate { Close(); });
            var desiredSize = new Size(560, y + 56);
            var availableHeight = Screen.FromPoint(Cursor.Position).WorkingArea.Height;
            var nonClientHeight = SizeFromClientSize(desiredSize).Height - desiredSize.Height;
            AutoScroll = true;
            var clientHeight = Math.Min(desiredSize.Height, availableHeight - nonClientHeight);
            var scrollWidth = clientHeight < desiredSize.Height ? SystemInformation.VerticalScrollBarWidth : 0;
            ClientSize = new Size(desiredSize.Width + scrollWidth, clientHeight);
            AcceptButton = play;
            FormClosing += delegate { Collect(); SaveSettings(); };
            RefreshStatus();
        }

        GroupBox Group(string title, ref int y, int height)
        {
            var box = new GroupBox { Text = title };
            box.SetBounds(12, y, 536, height);
            Controls.Add(box);
            y += height + 8;
            return box;
        }

        void AddLabel(Control parent, string text, int top, int left = 12)
        {
            var label = new Label { Text = text, AutoSize = true };
            label.Location = new Point(left, top);
            parent.Controls.Add(label);
        }

        void AddButton(string text, int left, int top, EventHandler click)
        {
            var button = new Button { Text = text };
            button.SetBounds(left, top, 86, 27);
            button.Click += click;
            Controls.Add(button);
        }

        void AddChoice(Control parent, string label, ComboBox box, string[][] choices, string key, ref int row, bool editable, string tip)
        {
            AddLabel(parent, label, row + 3);
            box.SetBounds(160, row, 250, 23);
            box.DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
            foreach (var choice in choices) box.Items.Add(choice[1]);
            var current = settings[key].Trim();
            int selected = -1;
            for (int index = 0; index < choices.Length; ++index)
                if (string.Equals(choices[index][0], current, StringComparison.OrdinalIgnoreCase)) selected = index;
            if (selected >= 0) box.SelectedIndex = selected;
            else if (editable) box.Text = current;
            else box.SelectedIndex = 0;
            box.Tag = choices;
            tips.SetToolTip(box, tip);
            parent.Controls.Add(box);
            row += 30;
        }

        static string ChoiceValue(ComboBox box)
        {
            var choices = (string[][])box.Tag;
            if (box.SelectedIndex >= 0 && box.SelectedIndex < choices.Length && box.Text == choices[box.SelectedIndex][1]) return choices[box.SelectedIndex][0];
            foreach (var choice in choices) if (choice[1] == box.Text) return choice[0];
            return box.Text.Trim().Replace(" ", "").ToLowerInvariant();   // typed value, e.g. 3440x1440
        }

        static decimal Clamp(string text, decimal min, decimal max, decimal fallback)
        {
            decimal value;
            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return fallback;
            return Math.Max(min, Math.Min(max, value));
        }

        void Collect()
        {
            settings["dumpDir"] = dumpBox.Text.Trim();
            settings["resolution"] = ChoiceValue(resolution);
            settings["window"] = ChoiceValue(window);
            settings["fpsLimit"] = ChoiceValue(fps);
            settings["presentMode"] = ChoiceValue(present);
            settings["upscaleType"] = ChoiceValue(upscaleType);
            settings["dlssMode"] = ChoiceValue(dlssMode);
            settings["frameGeneration"] = ChoiceValue(frameGeneration);
            settings["upscale"] = ChoiceValue(outputFilter);
            settings["hdr"] = hdr.Checked ? "1" : "0";
            settings["stretch"] = stretch.Checked ? "1" : "0";
            settings["mouseSensitivity"] = sensitivity.Value.ToString("0.0", CultureInfo.InvariantCulture);
            settings["mouseTouchpad"] = touchpad.Checked ? "1" : "0";
            settings["mouseGyro"] = mouseGyro.Checked ? "1" : "0";
            settings["mouseGyroScale"] = gyroScale.Value.ToString("0.0", CultureInfo.InvariantCulture);
            settings["touchKey"] = ChoiceValue(touchKey);
            settings["stickGyro"] = stickGyro.Checked ? "1" : "0";
            settings["microphone"] = microphone.SelectedIndex > 0 ? (string)microphone.SelectedItem : "";
            settings["rumble"] = ((int)rumble.Value).ToString(CultureInfo.InvariantCulture);
            settings["language"] = ChoiceValue(language);
            settings["overlay"] = ChoiceValue(overlay);
            settings["pipelines"] = ChoiceValue(pipelines);
            settings["gpu"] = gpu.Text.Trim();
            settings["record"] = record.Checked ? "1" : "0";
            settings["compileNotice"] = compileNotice.Checked ? "1" : "0";
        }

        void SaveSettings()
        {
            try { settings.Save(); }
            catch (Exception error) { MessageBox.Show(this, "Cannot save the settings: " + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void RefreshStatus()
        {
            var problem = Game.CheckDump(dumpBox.Text.Trim());
            if (Game.Converted)
            {
                status.Text = "Converted game ready (" + File.GetLastWriteTime(Game.Exe).ToString("g") + ")." +
                    (problem != null ? "\r\nDump: " + problem : "");
                status.ForeColor = Color.DarkGreen;
                convert.Text = "Update";
            }
            else
            {
                status.Text = problem ?? "Dump found. Press Convert to build the game (10-30 minutes the first time).";
                status.ForeColor = problem != null ? Color.DarkRed : SystemColors.ControlText;
                convert.Text = "Convert";
            }
            play.Enabled = Game.Converted;
        }

        void Browse()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Folder of your decrypted Astro's Playroom dump (PPSA01325, with eboot.bin and sce_sys)";
                if (Directory.Exists(dumpBox.Text)) dialog.SelectedPath = dumpBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) dumpBox.Text = dialog.SelectedPath;
            }
        }

        void BrowseArchive()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Your Astro's Playroom dump packed as a .zar archive (PPSA01325)";
                dialog.Filter = "ZArchive (*.zar)|*.zar";
                if (File.Exists(dumpBox.Text)) dialog.FileName = dumpBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) dumpBox.Text = dialog.FileName;
            }
        }

        void Convert()
        {
            Collect();
            var problem = Game.CheckDump(settings["dumpDir"]);
            if (problem != null) { MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            SaveSettings();
            if (NativePrepare.Available) { ConvertHere(); return; }
            var installer = Path.Combine(Game.Root, "install.ps1");
            if (!File.Exists(installer)) { MessageBox.Show(this, "install.ps1 is missing beside PlayroomNative.exe.", Text); return; }
            // A console window shows the installer's own output; this window waits and refreshes when it ends.
            var info = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"& '" + installer.Replace("'", "''") + "' -NoShortcut -DumpDir '" +
                settings["dumpDir"].Replace("'", "''") + "'; Write-Host ''; Read-Host 'Press Enter to close'\"");
            info.UseShellExecute = true;
            info.WorkingDirectory = Game.Root;
            convert.Enabled = play.Enabled = false;
            var process = Process.Start(info);
            new Thread(() =>
            {
                process.WaitForExit();
                BeginInvoke((MethodInvoker)delegate { convert.Enabled = true; RefreshStatus(); });
            }) { IsBackground = true }.Start();
        }

        // Release package: converts in this process and shows the steps in a small window.
        void ConvertHere()
        {
            var dialog = new Form { Text = "Converting Astro's Playroom", FormBorderStyle = FormBorderStyle.FixedDialog, ControlBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(520, 300), Font = Font };
            var bar = new ProgressBar { Maximum = 1000 };
            bar.SetBounds(12, 12, 496, 22);
            var lines = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
            lines.SetBounds(12, 44, 496, 210);
            var done = new Button { Text = "Close", Enabled = false };
            done.SetBounds(418, 262, 90, 28);
            done.Click += delegate { dialog.Close(); };
            dialog.Controls.AddRange(new Control[] { bar, lines, done });
            Action<string> add = text => dialog.BeginInvoke((MethodInvoker)delegate { lines.AppendText(text + System.Environment.NewLine); });
            var dump = settings["dumpDir"];
            // The worker starts once the window is shown: BeginInvoke needs the window's handle to exist
            // (starting it before ShowDialog failed on some PCs: "window handle has not been created").
            dialog.Shown += delegate
            {
                new Thread(() =>
                {
                    int code = NativePrepare.Run(dump, (fraction, text) => dialog.BeginInvoke((MethodInvoker)delegate
                    {
                        bar.Value = (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * 1000);
                        lines.AppendText("> " + text + System.Environment.NewLine);
                    }), add);
                    add(code == 0 ? "Done: press Play." : "The conversion did not finish (see the lines above).");
                    dialog.BeginInvoke((MethodInvoker)delegate { done.Enabled = true; });
                }) { IsBackground = true }.Start();
            };
            dialog.ShowDialog(this);
            RefreshStatus();
        }

        void Play()
        {
            Collect();
            SaveSettings();
            var launchSettings = new Settings(settings);
            play.Enabled = convert.Enabled = false;
            play.Text = "Starting...";
            new Thread(() =>
            {
                string message;
                try
                {
                    using (var process = Game.Start(launchSettings))
                    {
                        if (IsDisposed) return;
                        BeginInvoke((MethodInvoker)delegate
                        {
                            play.Text = "Running...";
                            WindowState = FormWindowState.Minimized;
                        });
                        process.WaitForExit();
                        message = Game.ExitMessage(process.ExitCode);
                        if (message != null) message += "\r\nThe log is in the Logs folder.";
                    }
                }
                catch (Exception error) { message = error.Message; }
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    play.Text = "Play";
                    convert.Enabled = true;
                    RefreshStatus();
                    WindowState = FormWindowState.Normal;
                    if (message != null)
                        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            }) { IsBackground = true }.Start();
        }

        static void OpenFolder(string path)
        {
            Directory.CreateDirectory(path);
            Process.Start("explorer.exe", "\"" + path + "\"");
        }
    }
}
