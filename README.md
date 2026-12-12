# AOT3 Streaming Fix V2

An unofficial, one-session launcher for **Attack on Titan 3 / A.O.T. 3** on Steam. It targets delayed scenery when you turn the camera back toward a wall or building.

**[Download AOT3-Streaming-Fix.exe](https://github.com/stmSi/aot3-streaming-fix/releases/download/v2.0.0-beta.1/AOT3-Streaming-Fix.exe)** · [Release notes and SHA-256](https://github.com/stmSi/aot3-streaming-fix/releases/tag/v2.0.0-beta.1)

| Supported configuration | Requirement |
| --- | --- |
| Game | Steam app 2916700, build **26917873** only |
| System | Windows 11 x64 with .NET Framework 4.8 or newer |
| Graphics | A 6 GB graphics adapter using the game's 6 GB preset |
| Installation | Clean Steam install without a dinput8 proxy or other runtime mods |

## Play

1. Sign in to Steam and close AOT3. Save the EXE somewhere convenient, such as your desktop. Leave the game folder alone.
2. **Double-click the EXE** whenever you want to play with the fix. It finds the Steam library, checks the game and starts it for you. Keep the launcher open until it says **ACTIVE** and closes automatically.
3. Quit normally when finished. Start from Steam next time for the original behavior. To remove the launcher, delete the downloaded EXE.

No installer, Python, admin rights or account credentials are required. The launcher is unsigned. Check the SHA-256 against the release or build from source if you prefer. Leave Windows security protections enabled.

## What changes

- The 6 GB streaming cache ceiling rises from 1,757 MiB to 2,510 MiB, an extra **753 MiB**. This can help keep more scenery available but leaves less VRAM for other graphics settings.
- The streaming worker submits at 32-request boundaries. It updates the count of outstanding requests atomically and briefly pauses when a retry makes no progress.
- Your selected texture quality stays in effect. The launcher applies changes to the newly started game in memory. It never edits the installed executable, moves DLLs or accesses saves.

**Beta status** — The original V2 profile improved camera turns on an RTX 4050 Laptop 6 GB. The standalone launcher matches that profile in offline tests. It has not completed a fresh in-game launch test. Results vary by scene and hardware. There is no established FPS gain or reduction in save loading time. Crashes, stutter or visual glitches are possible. Use for single-player only.

## If it stops

| Message | What to do |
| --- | --- |
| Unsupported AOT3.exe | Check for a matching release. Steam updates can change the code this version expects. |
| AOT3 already open | Save and exit normally. Launch using the EXE once. |
| Found dinput8 | Finish any existing mod session and consult the mod's instructions for returning to a clean installation. The launcher leaves these files alone. |
| Could not confirm a 6 GB adapter | The driver may omit its memory size or the GPU may be unsupported. No override is provided. |
| Startup missed or unverified session | Quit AOT3 normally before retrying. If it persists, play through Steam and report the message. |

Start with Low textures if you're near the VRAM limit. If performance gets worse, exit and launch normally from Steam.

## Inspect or build

The project uses the Windows .NET Framework C# compiler. Run these in the source directory from Command Prompt.

```bat
build.cmd
out\AOT3-Streaming-Fix.exe --check
build.cmd test
```

The first command creates the launcher in `out`. The second runs read-only checks without launching a game. The tests require the supported Steam image for the exact V2 comparison. They use simulated changes and test missing libraries, mod conflicts, unexpected builds, partial failures and rollback. The tests never launch AOT3.

[Launcher.cs](Launcher.cs) handles Steam discovery and preflight checks. [Profile.cs](Profile.cs) contains the fixed build hash and the V2 changes. [Session.cs](Session.cs) verifies image mappings, checks that the renderer has not started before each change, and confirms the renderer's selected preset. If startup is interrupted, the launcher only attempts rollback while the renderer is still absent. Exit the game if verification fails.

The launcher has no telemetry, auto-updater or bundled game files. Please include the game build, GPU model and exact launcher message in [bug reports](https://github.com/stmSi/aot3-streaming-fix/issues). Leave out personal paths and save files.

Independent community project. Unaffiliated with the game developers, publishers or Valve.
