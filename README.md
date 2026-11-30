# PlayroomNative — Astro's Playroom (PPSA01325) on Windows with AnyKyty - with DLSS support added (DLSS and DLSS Frame Generation)

<a href="https://recomplauncher.com/game/playroomnative"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>
<a href="https://recompstore.com/dev/kakaoxi"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recompstore.com/assets/press/verified-light.svg"><img alt="Verified developer on RecompStore" src="https://recompstore.com/assets/press/verified-dark.svg" height="48"></picture></a>

An unofficial Windows port of **Astro's Playroom** (PS5, 2020, title ID `PPSA01325`, version `01.905.000`), built on
your PC from your **own decrypted dump** with [AnyKyty](https://github.com/simnJS/AnyPS5/tree/AnyKyty). It comes with
a settings launcher, PC keyboard and mouse controls and DualSense support.

> **No game files are in this repository or in its releases**: no executable of the game, assets, shaders, keys,
> saves or firmware. You need your own legally obtained, decrypted dump of the game: a folder with `eboot.bin`,
> `sce_sys\` and the game data. Not affiliated with or endorsed by Sony Interactive Entertainment or Team ASOBI.

## How to play

### 1. Release package (recommended)

1. Download **`PlayroomNative-<version>-Windows-x64.zip`** from the
   [latest release](https://github.com/KakaoXI/PlayroomNative/releases/latest) and unzip it anywhere.
2. Start **`PlayroomNative.exe`**, choose the folder of your dump (**Folder...**) or its `.zar` archive (**.zar...**),
   and press **Convert**. It takes under a minute: the dump is only read, and its data is linked, not copied.
3. Press **Play**.

Nothing else has to be installed: no Python, compiler or extra download. Windows 10/11 x64 and a graphics card with
Vulkan 1.3 are needed.

### 2. RecompLauncher

The package includes a [`recomplauncher.json`](Source/package/recomplauncher.json), so
[RecompLauncher](https://recomplauncher.com) can install it from the releases, ask for your dump, convert it, show the
settings on the game's page and keep it up to date. Get it from its
[RecompLauncher page](https://recomplauncher.com/game/playroomnative).

### 3. From source

Double-click **`install.bat`** (or run `powershell -NoProfile -ExecutionPolicy Bypass -File install.ps1`). It checks
Git and Python and installs only what is missing, asking first. Then it:

- finds and checks your dump;
- builds AnyKyty from the pinned commit and downloads the fonts (every download is checked by SHA-256 or a pinned
  commit);
- converts the game;
- builds `PlayroomNative.exe` and creates a desktop shortcut.

The first install takes 10–30 minutes and about 15 GB. Details and the manual steps: [BUILD.md](BUILD.md).

### Checking your copy

Your dump is checked before anything is converted, so a wrong copy is refused with a one-line reason instead of
crashing later:

| Who checks | What | When it fails |
|---|---|---|
| RecompLauncher (`inputs` → `check` in `recomplauncher.json`) | the folder has `eboot.bin`, and its title ID is `PPSA01325` | another game's copy is refused with the ID it has |
| `PlayroomNative.exe` (window, `--prepare`, also inside a `.zar`) | `sce_sys\param.json` is readable, its title ID is `PPSA01325` and its `contentVersion` is `01.905.000` | "This is not Astro's Playroom (PPSA01325)." or "Version … found; only 01.905.000 is supported." |
| The conversion | `eboot.bin` is a decrypted executable the relinker can read | the conversion stops and the log says why |

RecompLauncher's "verified copy" badge (`dumps`) is not used: it compares the CRC32 of a single disc image with
[Redump](http://redump.org), and a PS5 dump is a folder of thousands of files with no Redump entry. Its values must
never be guessed, so a copy is checked by title ID and version instead.

## What the release package contains

| In the zip | What it is |
|---|---|
| `PlayroomNative.exe` | the launcher: settings window, Convert, Play (also `--prepare` / `--play` for RecompLauncher and scripts) |
| `recomplauncher.json` | how RecompLauncher sets the game up, starts it and shows its settings |
| `runtime\relinker.exe`, `runtime\libs\` | AnyKyty built from the commit in `SOURCE.txt` with the project patches in `licenses\anykyty-patches\`: the relinker and the PS5 system libraries with the Kyty graphics core (GPL-2.0), plus the MinGW runtime DLLs |
| `runtime\zarextract.exe` | reads `eboot.bin`, `sce_module` and `sce_sys` out of a dump packed as `.zar` (AnyKyty's ZArchive and zstd libraries) |
| `runtime\patches\`, `runtime\input\` | the game patches ([PATCHES.md](PATCHES.md)) and the keyboard/mouse profile |
| `runtime\fonts\` | Noto Sans substitutes for the console's system fonts (SIL OFL 1.1) |
| `licenses\`, `SOURCE.txt`, `LICENSE`, `THIRD_PARTY_NOTICES.md` | license texts of every component, and where the exact source of each binary is |
| `README.txt` | short instructions |

Converting creates `Output\anykyty\` beside the launcher: `AstroPlayroom.exe` made from your dump, the libraries,
and `app0\` with links to your dump's data. Saves are in `Output\anykyty\_sd_mem`, logs in `Logs\`. Nothing is
written into the dump.

### Dumps packed as .zar

A [ZArchive](https://github.com/Exzap/ZArchive) (`.zar`) of the dump folder takes about 13 GB instead of more than
30 GB. Two forms work:

- **One `.zar` of the whole dump folder**, with `eboot.bin` at the top of the archive. Choose it with **.zar...** in
  the launcher, or pass `--prepare --game <file.zar>`.
- **A dump folder** with `eboot.bin`, `sce_module\` and `sce_sys\` loose, and the rest of the data in a `.zar` beside
  them, for example `app0.zar`. This form also works from RecompLauncher, which asks for a folder.

The conversion copies `eboot.bin`, `sce_module` and `sce_sys` out of the archive. It then places the archive beside
the game as `Output\anykyty\app0.zar`, which AnyKyty reads directly. Where the archive is, matters:

- **Same drive as PlayroomNative**: a hard link, with no copy and no extra space.
- **Another drive**: a symbolic link, which needs Windows' developer mode; otherwise the archive is copied. Putting
  PlayroomNative on the same drive as the archive avoids the copy.

### How releases are made

Every release package is built by GitHub Actions ([`release.yml`](.github/workflows/release.yml)) from the tagged
source, on GitHub's servers, not on a personal PC. The run's summary shows the zip's SHA-256. A new release starts as
a draft, is tested, and only then published; RecompLauncher only offers published releases. The packaging script
refuses a zip that contains game files or folder names of the machine that built it.

## The launcher

`PlayroomNative.exe` keeps its settings in `PlayroomNative.settings.json` beside it, a JSON file you can also edit:

| Group | Settings |
|---|---|
| Game | dump folder, Convert / Update |
| Graphics | resolution (follow the display, 1080p, 1440p, 4K or any `WIDTHxHEIGHT`), window / fullscreen / borderless, frame-rate limit, VSync, upscale type, DLSS mode, Frame Generation, output filter (FSR 1, CMAA2, sharpening), HDR, stretch |
| Controls | mouse camera speed, touchpad swipe with the mouse (free cursor, or a held key), vibration strength, motion with the mouse (with its strength) or any controller, microphone |
| Advanced | game language, performance overlay, shader-compiling mode, GPU, frame-time recording, "Compiling shaders" notice on/off |

Buttons: **Play**, **Saves**, **Logs**. Command line and every option: [BUILD.md](BUILD.md#launcher-playroomnativeexe).

**Upscale type** defaults to **Game Original (TAA)**. Choose **DLSS** to select Quality, Balanced, Performance, or Ultra Performance. **Resolution** still controls the output size and **Output filter** retains the existing presentation filters.

DLSS requires an NVIDIA RTX GPU and `nvngx_dlss.dll`. Put the DLL in `runtime\dlss` beside the launcher, or set `KYTY_DLSS_FOLDER` to its folder. The first Play in each DLSS mode prepares and caches a matching executable. All modes use the same save folder.

**Frame Generation** defaults to **Off** and can be selected independently of the upscaler. Its 2× through 6× settings request an output frame multiplier. Higher multipliers depend on the GPU and installed driver. The log shows the multiplier in use. Frame Generation uses the compatible NVIDIA Streamline runtime in `runtime\streamline` or the folder set in `PLAYROOM_STREAMLINE_DIR`.

## Controls

- **DualSense / controllers**: work directly (DualSense haptics included).
- **Motion (tilt)**: DualSense, DualShock 4 and Switch Pro use their own sensor. Controllers without one (Xbox and
  others): hold **Back** (View) and move the right stick. Mouse: turn on "Mouse also tilts the controller" and capture
  the mouse (middle button or F7); "Strength" sets how far it tilts.
- **Microphone** (blowing in a few places): the Windows default, or the one chosen in the launcher (a headset, a webcam,
  a DualSense on USB). One that is not plugged in when the game starts falls back to the Windows default.
- **Keyboard and mouse** (PC style):
  - WASD to move, Space to jump, left mouse button to punch.
  - Press the **middle mouse button** (or F7) to use the mouse as the camera.
  - With the cursor free, hold the left mouse button and drag to swipe the touchpad. With the mouse captured, hold
    **Left Alt** (the launcher's "Touchpad key") and move the mouse.
  - F11 for fullscreen, F10 for the performance overlay.
  - Full table: [BUILD.md](BUILD.md#keyboard-and-mouse).

## What this is (and is not)

AnyKyty takes the game's original x86-64 code (`eboot.bin` and its bundled modules) and **relinks** it into a native
Windows executable, `AstroPlayroom.exe`. The game code runs directly on the CPU, with no CPU emulation. It still
depends on a **compatibility runtime**: AnyKyty's reimplementations of the PS5 system libraries (kernel, libc, pad,
audio, save data, …) and the Kyty graphics core, which translates the PS5 GPU command stream to Vulkan. So this is
**not** a source port or a full static recompilation of the game.

On top of a pinned AnyKyty, this project adds:

- **Game patches** applied while relinking ([PATCHES.md](PATCHES.md)): a real-time timestep and physics assert
  handling.
- **The launcher**, including a conversion without Python: a C# port of AnyKyty's `unwrap_self.py`, checked byte for
  byte against the original.
- **The release package** and its RecompLauncher manifest.
- **Build, install and analysis scripts.**

## Base: AnyKyty

| | |
|---|---|
| Repository | <https://github.com/simnJS/AnyPS5> |
| Branch | `AnyKyty` |
| Commit used | [`334040173f`](https://github.com/simnJS/AnyPS5/commit/334040173fef0325fb709057b67420898caf360d) |
| License | GPL-2.0 |
| What it combines | the [AnyPS5](https://github.com/boykopovar/AnyPS5) relinker and system libraries, and the Kyty graphics core ([KytyPS5](https://github.com/KytyPS5/KytyPS5)) in pipelined threads |

The AnyKyty source is used with the project patches in `Source/anykyty-patches/`, which
`Tools/build_anykyty.ps1` applies in order and the release package carries in `licenses/anykyty-patches/`:

| Patch | Change |
|---|---|
| `0001-compile-notice-switch.patch` | `ANYPS5_COMPILE_NOTICE=0` hides the small in-game "Compiling shaders" box (launcher: **Show the "Compiling shaders" notice in game**). The full-screen progress at startup stays. |
| `0002-stick-gyro.patch` | `ANYPS5_STICK_GYRO=1`: on a controller without motion sensors, Back held with the right stick moved turns the motion sensor (`ANYPS5_STICK_GYRO_SPEED` rad/s at full tilt, default 3) instead of the camera. Back alone still presses the touchpad. |
| `0003-mouse-gyro-scale-touch-key.patch` | `ANYPS5_MOUSE_GYRO_SCALE` scales the mouse tilt (launcher: **Strength**, default 0.5). `ANYPS5_MOUSE_TOUCH_KEY` (a key such as `Left Alt`, or `Mouse X1` / `Mouse X2`) held with the mouse captured puts a finger on the touchpad and moves it with the mouse instead of the camera (`ANYPS5_MOUSE_TOUCH_SPEED` touchpad units per count, default 2). |
| `0004-trigger-state-without-dualsense.patch` | Without a DualSense trigger report (DualShock 4, Xbox and other pads, keyboard), the adaptive-trigger state the game asks for (`scePadGetTriggerEffectState`) is worked out from the trigger's travel and the effect the game set, instead of always "off". Fixes the minigun on R2 that aimed but never fired. |
| `0005-playroom-dlss.patch` | DLSS Super Resolution and a native-resolution HUD, including the Options map. |
| `0006-playroom-frame-generation.patch` | Optional Streamline Frame Generation with hardware-checked multipliers. |
| `0007-windows-resource-compiler.patch` | MinGW resource compilation works in Windows paths with spaces. |

The build also maps source paths to relative ones (`-ffile-prefix-map`) so the binaries carry no build-machine folder
names.

## Status (preliminary)

Observed by one tester on Windows 11, i7-13700K, RTX 5080, DualSense, 2560×1440 at 144 Hz. These are results from a
few sessions, **not a verification of the whole game** and not a benchmark.

| Area | Result |
|---|---|
| Boot, menus, saves | work |
| CPU Plaza | playable, mostly 55–60 fps, some stutter |
| Measured run (2026-11-29, CPU Plaza and five worlds, about 3 minutes) | no crash; median 60 fps, 86 % of 30-frame windows at 55 fps or more |
| GPU Jungle | 60 fps in several sections, with some drops and microstutter |
| Cooling Springs | completed (with an earlier runtime; the save carried over) |
| DualSense | haptic feedback works; adaptive triggers not yet verified |
| Keyboard and mouse | playable; mouse camera tuned in v0.1.3 |
| Graphics / audio | no black flashes or audio distortion observed |
| World loading | a freeze of 1–3 s when a world loads |
| Release package and launcher's Play button | conversion tested from a clean folder; starting the game from the package not yet tested by a tester |

## Known issues

- **Freeze when a world loads.** On the first visit, the Kyty core compiles the new world's graphics pipelines while
  the game waits.
  - Quit the game from its menu: the pipelines are then kept in `Output\anykyty\_PipelineCache` and prepared before
    the next start, which shortens later freezes.
  - The rest is the game's own level loading: 1–3 s in the log.
  - Upstream issue: [simnJS/AnyPS5#33](https://github.com/simnJS/AnyPS5/issues/33).
- **World loading is disk-bound.** Entering GPU Jungle reads about 5.5 GiB in about 108,000 small reads, and AnyKyty
  runs them one at a time.
  - A first read patch (v0.1.2) cut the number of reads by four, but was withdrawn after crashes at start.
  - A safer version, with no helper threads, is ready but not yet tested in game.
- **Frame-rate drops.** The graphics core's execute stage is the limit in busy scenes
  ([simnJS/AnyPS5#168](https://github.com/simnJS/AnyPS5/issues/168)). A variable-refresh display (G-SYNC) hides most
  drops; the launcher's 30 FPS limit gives the steadiest play.
- **Physics NaN asserts** in Cooling Springs. The root cause is unknown; the `silence_asserts` patch lets the game
  continue as its own code does.
- Only game version `01.905.000` is supported by the patches.

## Roadmap

The goal is a complete, polished unofficial PC port, not only a technical demonstration.

1. ~~One-step install, settings launcher, release package, automatic release builds~~ (v0.1.2–v0.2.1).
2. ~~RecompLauncher listing~~ ([game page](https://recomplauncher.com/game/playroomnative)).
3. **Stability and native performance**: shorter world-load freezes, fewer stutters at 4K / 60 fps.
4. **Upscaling and frame generation**: test more display modes, scenes, and GPU configurations.

[AstroHybrid](https://github.com/imnotsharingmyname/pcportastrobot) (Astro Bot, built on the same AnyPS5 + Kyty
approach) shows what such a port can offer. It is used as an architectural reference only: it has no license, so none
of its code is copied here.

## Repository layout

| Path | Content |
|---|---|
| `install.ps1`, `install.bat` | one-step install from source: tools, dump detection, AnyKyty build, fonts, conversion, launcher, shortcut |
| `Source/launcher/` | `PlayroomNative.exe`: settings window, `--play`, `--prepare` (`PlayroomNative.cs`), conversion with the prebuilt runtime (`Prepare.cs`), C# port of `unwrap_self.py` / `prepare_eboot.py` (`SelfUnwrap.cs`) |
| `Source/package/` | `recomplauncher.json` and license texts for the release package |
| `Source/patches/` | game compatibility patches and DLSS scene-size profiles ([PATCHES.md](PATCHES.md)) |
| `Source/input/anyps5-input.PPSA01325.ini` | PC-style keyboard and mouse profile |
| `.github/workflows/release.yml` | builds the release package for every tag and attaches it to a draft release |
| `Tools/build_anykyty.ps1` | fetch (pinned) and build AnyKyty with WinLibs GCC + LLVM |
| `Tools/build_anykyty_game.ps1` | convert the dump from source (Python tools), assemble `Output\anykyty` |
| `Tools/build_launcher.ps1` | build `PlayroomNative.exe` with the C# compiler that ships with Windows |
| `Tools/package_release.ps1` | make `PlayroomNative-<version>-Windows-x64.zip` (with game-file and privacy checks) |
| `Tools/get_fonts.ps1`, `Tools/release_notes.ps1` | fonts at a pinned commit (SHA-256 checked); release notes from CHANGELOG.md |
| `Tools/check_unwrap_port.ps1` | checks that the C# conversion matches the Python tools byte for byte |
| `Tools/play_anykyty.bat`, `Tools/play_anykyty_measure.bat`, `Tools/play_anykyty_overlay.bat` | start the game from source; record stutter telemetry; show the overlay from the first frame |
| `Tools/check_dump.py`, `Tools/prepare_eboot.py` | read-only dump check; code-cave preparation for the timestep patch |
| `Tools/sample_load.ps1`, `Tools/sample_stacks.ps1`, `Tools/aggregate_stacks.py` | read-only profiling of loads and threads |
| `Tools/bench_anykyty.ps1`, `Tools/bench_report.py` | benchmark without a controller |
| `Tools/find_asserts.py`, `Tools/disasm.py` | analysis of the game's code |
| `astro.paths.json` | defaults for the source scripts; your dump location goes in `astro.paths.local.json` (git-ignored) |

## Credits and licenses

- [AnyKyty](https://github.com/simnJS/AnyPS5/tree/AnyKyty) by simnJS and contributors — GPL-2.0.
- [AnyPS5](https://github.com/boykopovar/AnyPS5) by boykopovar and contributors — GPL-2.0-only. Relinker and system libraries.
- [KytyPS5](https://github.com/KytyPS5/KytyPS5) / Kyty by InoriRus and contributors — graphics core.
- Timestep patch data: ported from [Kestrel](https://github.com/Yugendren/Kestrel) by yugendren (GPL-2.0).
- [Noto Sans](https://github.com/notofonts/notofonts.github.io) — SIL Open Font License 1.1 (in the release package).
- [Packwright](https://github.com/itsmemac/Packwright) — GPL-3.0, can be used to extract your own package (not distributed).

Details: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). This project: GPL-2.0-only (see [LICENSE](LICENSE)).
