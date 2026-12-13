# AOT3 Streaming Fix V2

An unofficial Steam launcher for **Attack on Titan 3 / A.O.T. 3**. It targets a specific kind of pop-in. You stand still, turn away from a building, then turn back and wait several seconds for an entire wall to reappear.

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

No installer, Python or admin rights required. The launcher applies the fix in memory for one session and leaves the game executable, DLLs and saves untouched. The EXE is unsigned. Check its SHA-256 against the release or build from source.

## Why scenery can return late

In Chapter 2's Ruins Cavern, the wall above the stairs still took **over three seconds** to return after we enlarged the streaming cache. The cache determines how much data can stay available. How quickly missing data returns also depends on how fast the game processes requests. Under heavy load, all 128 slots for tracking GPU work were occupied about 70% of the time.

### What V2 changes

| Problem observed in build 26917873 | How V2 addresses it |
| --- | --- |
| **Cache pressure.** The 6 GB preset filled all 28,112 cache slots. In one half-second interval, 5,224 slots changed. | Raises the ceiling from 1,757 to 2,510 MiB (40,160 slots). Keeping more data available can use up to **753 MiB of extra VRAM**. Texture quality stays unchanged. |
| **Lost queue updates.** A thread finishing a request could overwrite another thread's increment, making an occupied slot look free. | Records each GPU completion marker before counting it. Both threads use atomic updates so finishing one request preserves concurrent additions. |
| **Large batches.** During long bursts, the game could delay tracking completion of earlier requests until the batch ended. | Submits work at 32-request boundaries so the game can reclaim slots sooner. The 128-slot limit and GPU completion checks stay in place. |
| **Repeated retries.** The worker could immediately retry the same blocked request while waiting for the GPU. | After releasing its locks, the worker executes 256 CPU pause instructions only if work remains and the queue hasn't advanced. |

### What the tests showed

On an RTX 4050 Laptop 6 GB, we compared periods with **more than 10,000 requests waiting**. All three runs used the same 2,510 MiB cache.

| Queue behavior | Requests processed per second | Time all 128 slots were full |
| --- | ---: | ---: |
| Original queue, first run | 931 | 68% |
| Original queue, second run | 973 | 70% |
| Atomic updates and 32-request batches, before retry pacing | 1,453 | 69% |

The patched queue processed more requests while spending about as much time full. Camera routes varied, so these figures cannot predict how much sooner a specific wall will appear.

- **Queue accuracy.** In the second run, the reported count disagreed with the queue positions by one for 42.85 seconds. An offline test reproduced a lost update. The patched code passed that test, and the count agreed in all 30,501 samples of the patched run.
- **Retry pacing.** With the queue nearly empty, the GPU signal counter advanced about 505,000 times per second before pacing and 25,000–46,000 times per second in two paced runs. All three processed about 60 requests per second. This shows less repeated signaling. Completion times varied across scenes.

**Beta status.** The player reported smoother camera turns. We verified the standalone EXE launched the game with all four changes active on this laptop. We haven't measured an FPS gain or faster save loads. Use for single-player only. Crashes, stutter or visual glitches are possible.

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
