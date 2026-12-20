# Backstage Pass Slow Practice

Practice songs slower than the game allows. The game's song speed stops at **75%**. This mod adds **70%, 65% ... down to
10%**, in the game's own speed control:

- **Before a song:** each player's modifier panel has a song speed slider. It now goes down to 10%. Values below 75%
  read like `40% (offline)`.
- **Practice mode (Training):** pause, choose **Select New Section**, then press **Left/Right** on the section list.
  The speed (top right of the list) now keeps going below 75%, in steps of 5%, down to 10%.

At 75% and above nothing changes: the game's own code runs as usual.

## Screenshot

![Practice mode at 10% speed (Speed: 10 % in the top right).](docs/screenshots/slow-practice-10.png)
*Practice mode at 10% speed.*

## Offline only (hard rule)

A song played below the game's minimum is **offline practice**. It never reaches anything online and never touches your
progress. The rule is sticky: once a song goes below 75%, even for a moment in practice mode, the whole song stays
offline. It ends when the next song starts.

- **Never sent:** leaderboard scores (the live performance stream), replays, stats uploads and gameplay analytics.
  - During a slow song, **every** online request is stopped.
  - After a slow song, every result-carrying request stays stopped until the next song starts.
- **Never saved:** XP, best scores, quests, song stats and achievements.
  - The game's progress, replay/stat saving and achievement updates are skipped.
  - The band's stat saving is turned off, the same way the game does when a player's result doesn't count.
- **Online rooms:** the extended range is never offered.
  - The game already hides the speed slider in rooms.
  - If a slow speed is requested anyway, it is clamped to 75%, as the game would.
- **Tour mode:** the game's own tour mode is the same: it is clamped to 75%.

All of this is installed when the game starts. If any part of it can't be installed, the mod keeps the game's normal
range and logs why.

The game's log (`BepInEx\LogOutput.log`) says clearly when a song runs offline:

```
Song speed 40% is below the game's 75% minimum: OFFLINE PRACTICE - this song sends no scores, ...
```

A short note also appears at the top of the screen.

## How slow speeds sound

The game changes speed by resampling the song: slower, and lower in pitch. It then shifts the pitch back up with its
own pitch shifter. That shifter can raise the pitch by at most one octave (x2), which is why the game's audio can't go
below 50%. Below 50% this mod adds FMOD pitch-shift stages for the rest of the correction (one stage at 25-45%, three
at 10%).

| Speed | Sound |
|---|---|
| 50-70% | The game's own processing, like 75%. |
| 25-45% | Pitch kept. A little more "phasey", and transients get softer. |
| 10-20% | Pitch kept, but heavily smeared. Good for hearing which notes are played, not for listening. |

- **Whammy pitch bend** isn't heard below about 50%: the game's own pitch-shift parameter is already at its limit.
- **Latency:** each extra stage adds a little audio latency (FFT pitch shifting). At slow speeds this is a few
  milliseconds of song time.
- **No pitch correction:** set `PitchCorrection = false` to get plain resampling below 50%. The music then drops in
  pitch, like a record played slow.

**Timing:** chart timing, highway scroll and hit windows follow the speed through the game's own song clock, exactly as
they do for 75-125%. The game never makes hit windows narrower than at 100%, so slow speeds are forgiving.

## Install

Use the **Backstage Pass Mod Manager**: put `backstagepass.slowpractice-<version>.zip` into `<game folder>\Mods\` and
start the game. It also appears in the **Backstage** menu as "Slow Practice", which shows a short info note.

## Config

`BepInEx\config\local.backstagepass.slowpractice.cfg`:

| Section | Key | Default | Meaning |
|---|---|---|---|
| General | `Enabled` | `true` | `false` = the game's normal range only. |
| General | `MinSpeed` | `10` | The lowest speed offered, in percent (10-75). |
| General | `Step` | `5` | The step below 75%. The game uses 5; keep it a multiple of 5. |
| Audio | `PitchCorrection` | `true` | Add pitch-shift stages below 50% (see above). |
| Audio | `MaxPitchStages` | `3` | The most extra stages (each up to one octave). 3 covers 10%. |
| UI | `ShowToasts` | `true` | Show the on-screen note when a slow song starts. |

## Build

1. Install the .NET 8 SDK.
2. Copy `local.props.example` to `local.props` and set `GameDir` to the game folder. That folder needs BepInEx 6
   installed and the game started once.
3. Build and pack:

```
dotnet build src -c Release
dotnet run --project tests\SpeedTests -c Release
<mod manager>\tools\pack-mod.ps1 -Manifest backstage-mod.json -Plugin src\bin\Release\net6.0\BackstagePass.SlowPractice.dll -Out dist
```

How the game handles speed, and what the mod hooks: [docs/research.md](docs/research.md).

## License

MIT, see [LICENSE](LICENSE).
