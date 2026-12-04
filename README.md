# Gatsby — Cuphead boss-fight AI

**A C# bot that plays Cuphead inside the game.** Gatsby reads player state and hitboxes, forecasts attacks, and simulates its next move before sending controller inputs. A BepInEx host handles input and logging while the planner runs in a hot-reloadable DLL.

> [!NOTE]
> Gatsby has verified **19 out of 19 main-story bosses on Normal** with standard lives and unseeded RNG. These are individual clears; some took retries.

## Table of contents

- [Quick start](#quick-start)
- [Boss coverage](#boss-coverage)
  - [Main story](#main-story)
  - [King Dice minibosses, DLC, and secret encounters](#king-dice-minibosses-dlc-and-secret-encounters)
- [Methods](#methods)
- [Run and verify](#run-and-verify)
- [Project layout](#project-layout)

## Quick start

Requires a local 64-bit Windows installation of Cuphead and the .NET 10 SDK.

1. Close Cuphead and install Gatsby from the repo root:
   ```powershell
   .\scripts\install.ps1 -GameDir "D:\Games\Cuphead"
   ```
2. Start Cuphead, load a save, and wait for the world map.
3. Launch the Windows app from the repo root:
   ```powershell
   dotnet run --project tools\gatsby-gui -c Release
   ```
4. Pick a boss and difficulty, set the attempt limit, and click **Start run**.

> [!TIP]
> Once built, you can open `tools\gatsby-gui\bin\Release\net10.0-windows\gatsby-gui.exe` directly. In-game **F10** releases control.

## Boss coverage

![Stacked bar chart: 32 Normal standard-lives clears, 3 Simple-only standard-lives clears, and 5 practice-only clears across 40 encounters.](docs/assets/boss-coverage.svg)

> [!NOTE]
> Each encounter is counted once, at its best verified result. Standard-lives runs use full boss health, no phase skips, and `practice=0`. The main-story clears use `seed=0`; the side encounters can include seeded runs.

### Main story

All entries in this table have an unseeded **Normal** win with standard lives.

| Boss | CLI `level=` |
| --- | --- |
| The Root Pack | `Veggies` |
| Goopy Le Grande | `Slime` |
| Ribby and Croaks | `Frogs` |
| Cagney Carnation | `Flower` |
| Hilda Berg | `FlyingBlimp` |
| Baroness Von Bon Bon | `Baroness` |
| Beppi the Clown | `Clown` |
| Djimmi the Great | `FlyingGenie` |
| Wally Warbles | `FlyingBird` |
| Grim Matchstick | `Dragon` |
| Rumor Honeybottoms | `Bee` |
| Captain Brineybeard | `Pirate` |
| Sally Stageplay | `SallyStagePlay` |
| Werner Werman | `Mouse` |
| Dr. Kahl's Robot | `Robot` |
| Cala Maria | `FlyingMermaid` |
| Phantom Express | `Train` |
| King Dice (full board and final fight) | `DicePalaceMain` |
| The Devil | `Devil` |

### King Dice minibosses, DLC, and secret encounters

| Encounter(s) | Best verified clear |
| --- | --- |
| King Dice minibosses: Tipsy Troop, Chips Bettigan, Mr. Wheezy, Pip and Dot, Hopus Pocus, Phear Lap, Pirouletta, Mangosteen, and Mr. Chimes | Normal, standard lives (individual encounters) |
| The Howling Aces | Normal, standard lives |
| Glumstone the Giant, Mortimer Freeze, and Esther Winchester | Simple only, standard lives |
| Moonshine Mob and Chef Saltbaker | Practice only |
| King's Leap: Pawns, Bishop, and Queen | Normal, standard lives |
| King's Leap: Knight and Rook | Practice only |
| Graveyard secret boss (Angel and Demon) | Practice only |

> [!IMPORTANT]
> **Eight encounters still need a Normal clear with standard lives:** Glumstone, Mortimer Freeze, Esther Winchester, Moonshine Mob, Chef Saltbaker, the Knight, the Rook, and the Graveyard secret boss.

## Methods

```mermaid
flowchart TD
    A["Read player state, hitboxes, and attack timers"] --> B["Forecast hazards and platforms"]
    A --> C["Simulate candidate moves"]
    B --> D["Score collision risk, landings, parries, and shots"]
    C --> D
    D --> E["Apply the first input and replan"]
    E --> A
```

- **Forecasting:** Use observed motion for general hazards and game-specific models for attacks with readable timers, coroutine state, or animation-driven hitboxes. These are predictions; attacks and landings can still be missed.
- **Planning:** Simulate candidate moves over roughly one second, using separate ground and plane models. Score collision risk, safe landings, opportunities to damage the boss, and parry objectives such as switches or the King Dice board. Apply controller inputs through Rewired.
- **Verification:** Count a clear from a completed fight record and check its settings in `summary.json`. Use unseeded runs for natural attack patterns and matched seeds and settings when comparing planner changes. The coverage graph counts encounters, not attempts or win rates.

See [MECHANICS.md](MECHANICS.md) for game rules and attack behavior.

## Run and verify

The app streams each fight's results and uses natural RNG, full boss health, standard lives, and no phase skips. Use **Stop run** to give back control and **Open logs** to inspect the latest run folder.

<details>
<summary>Run from the CLI</summary>

This example runs up to six unseeded attempts on Normal:

```powershell
dotnet build tools\gatsby -c Release
.\tools\gatsby\bin\Release\net10.0\gatsby.exe run level=Train difficulty=Normal seed=0 practice=0 hp=1 phase=0 steps=4 every=4 fights=6 untilwin=1
```

Turn off **Render game** (`render=0`) for faster tests. The CLI command `tune nohit=8` changes the planner's firing preference; `tune` alone resets tuning. `off` alone clears disabled features.

</details>

> [!WARNING]
> The game bridge accepts one client at a time. Connecting from a second app instance or CLI command interrupts the active result stream.

The log directory is under the **game installation** at `BepInEx\gatsby\runs\<time>-<level>`. `summary.json` records the build and settings, `fights.jsonl` records individual outcomes, and `hits.jsonl` records damage events. A King Dice run also records miniboss clears in `segments.jsonl`. Example unseeded run folders: `1204-142254-Mouse`, `1204-141521-DicePalaceMain`, and `1204-142818-Bee`.

## Project layout

| Path | Purpose |
| --- | --- |
| [`plugin/host/`](plugin/host/) | BepInEx host, input bridge, and brain hot reload |
| [`plugin/brain/Observation/`](plugin/brain/Observation/) | Read player state, boss state, and collision geometry |
| [`plugin/brain/Forecasting/`](plugin/brain/Forecasting/) | Hazard forecasts, attack timers, and movement models |
| [`plugin/brain/Planning/`](plugin/brain/Planning/) | Player simulation, move selection, and parry objectives |
| [`plugin/brain/Runtime/`](plugin/brain/Runtime/), [`plugin/brain/Diagnostics/`](plugin/brain/Diagnostics/) | Run control, input mapping, overlay, and timing |
| [`tools/gatsby-gui/`](tools/gatsby-gui/) | Windows Forms app for starting and watching runs |
| [`tools/gatsby/`](tools/gatsby/) | CLI for scripts, benchmarks, and game inspection |
| [`tools/shared/`](tools/shared/) | TCP client code shared by the GUI and CLI |
| [`tools/decompile/`](tools/decompile/), [`tools/ildump/`](tools/ildump/) | Game-code reference tools |
| [`scripts/install.ps1`](scripts/install.ps1) | Install or uninstall Gatsby |

From the repo root, `dotnet run --project tools\decompile -c Release` generates the game reference in `.local/decompiled/`. `.local/` also holds any local install backups and is ignored by Git.

For brain-only changes, `dotnet build plugin\brain -c Release` deploys the brain and triggers a hot reload. Finish active runs before rebuilding. If Cuphead is installed outside the default directory, pass `"-p:CupheadDir=X:\path\Cuphead"` on each plugin build. Host updates require closing Cuphead and rerunning the installer.
