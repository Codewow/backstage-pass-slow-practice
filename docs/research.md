# How the game handles song speed

These notes come from reading the game's method bodies in a decompiled reference. They are in our own words: no
decompiled code is in this repo. Names are as they appear in the interop assemblies.

## Where the limits live

- **`SongPlayer`** (`RebirthClient.Common.Playback`) is the song clock.
  - It declares four constants: `MIN_SONG_SPEED = 75` and `MAX_SONG_SPEED = 125` (public), and `MIN_REAL_SONG_SPEED = 50`
    and `MAX_REAL_SONG_SPEED = 150` (private).
  - `SetSpeedPercentage(int)` clamps the value to 75..125 and stores it in `SongSpeedPercentage`.
  - It then does three things:
    1. under a lock on the song audio, calls `SongAudio.SetSpeed(RealSongSpeed)`;
    2. re-anchors the input clock with `SetRelativeInputTime(InputTime)`;
    3. calls `UpdateTimes()`.
  - `AdjustSpeedPercentage(delta)` is `SetSpeedPercentage(current + delta)`.
  - `RealSongSpeed` is `clamp(SongSpeedPercentage + _syncSpeedAdjustmentPercent, 50, 150) / 100`. It's the audio rate
    plus the sync thread's small drift correction, which is whole percentage points chosen by `AudioSyncRoutine`.
  - `SongSpeed` is `SongSpeedPercentage / 100`, unclamped.
  - `UpdateTimes` and the input-time conversion read the percentage field directly. So song time, visual time and input
    time all follow it, and with them chart timing, highway scroll and hit timing.
- **Callers of `SetSpeedPercentage`:**
  - `GameplayManager.Awake` passes `GameplayParameters.SpeedPercentage`.
  - `SongPlayer.Initialize` passes its own speed argument.
  - `GameplayManager.SetSongSpeed` calls it directly.
  - `GameplayManager.AdjustSongSpeedPercentage` reaches it through `AdjustSpeedPercentage`. That's what practice mode's
    `PracticeManager.IncreaseSpeed` / `DecreaseSpeed` and `PracticeSectionSelect` left/right use, always in steps of ±5.
  - None of these callers clamp anything.
- **After setting the speed,** `GameplayManager` calls `Band.SetBandSpeed(SongSpeedPercentage)`.
  - The band stores the percentage, and it ends up in `ResultStats.SongSpeedPercentage`.
  - Each player's engine gets `max(1.0, speed)`, so hit windows never get narrower than at 100%.
- **Menu:** the speed control is `ModifierPanelMenu._songSpeedSlider`, a `SliderField`.
  - Its values are fractions from 0.75 to 1.25 with a 0.05 step, shown as percentages. The range is serialized in the
    prefab.
  - `InitializeWithSongSpeed` stores the getter and setter. The setter writes the menu state's speed, unclamped.
  - `Update` pushes `getter() / 100` into the slider every frame.
  - `OnSongSpeedChanged(value)` calls `setter((int)(value * 100))`.
  - `OnRefresh` hides the slider while `SocialManager.IsInRoom`.
  - `SliderField.MinValue`'s setter updates the Unity slider, re-applies the current value and fires `onValueChanged`.

## Audio

- `SongAudio.SetSpeed(speed)` does two things to the song's FMOD Studio event:
  - It sets the event's pitch to `speed`. This is resampling: slower and lower.
  - It sets four event parameters, `LeadPitch`, `BassPitch`, `RhythmPitch` and `OthersPitch`, to `1 / speed`. For the
    three whammy stems that value is multiplied by the whammy bend. `SetWhammy` recomputes it as `whammy / Speed`.
- Those parameters drive the event's pitch shifter, which brings the pitch back up, so the game keeps the original
  pitch.
- FMOD's pitch shifter covers 0.5..2.0, one octave each way. That matches the game's 50% floor on the real audio rate.
- The mod reads the parameter's real range at runtime and logs it (`Game pitch correction reaches x...`).
- FMOD resamples happily at 0.1. The limit is pitch correction, not playback.
- Below 50% the mod adds pitch-shift DSPs at the head of the event's channel group:
  - `FMOD_System_CreateDSPByType(PITCHSHIFT)`, then `FMOD_ChannelGroup_AddDSP`;
  - their pitch is set together on every `SetSpeed`;
  - they are removed in `SongAudio._Dispose`.
- **Quality:** an FFT pitch shifter at a total of x5 (10% speed: x2 from the game, x5 from the mod's stages) smears
  transients and sounds phasey. 25-45% is quite usable.

## What the mod hooks

| Hook | Why |
|---|---|
| prefix `SongPlayer.SetSpeedPercentage(int)` | Below 75 only, and only when allowed: mark the song offline first, then do the original's work without the clamp. Otherwise the original runs. |
| postfix `SongPlayer.get_RealSongSpeed` | Below 75: rate = speed x (1 + sync correction / 100). The correction stays proportional and isn't clamped to 50%. |
| postfix `SongAudio.SetSpeed`, prefix `SongAudio._Dispose` | Extra pitch stages below the game's correction range. |
| postfix `ModifierPanelMenu.InitializeWithSongSpeed` / `OnRefresh`, prefix `OnSongSpeedChanged`, postfix `Update` | Slider minimum, snapping to whole steps, and the "(offline)" label. |
| prefix `HttpClient.SendAsync` / `SendAsyncWorker` | HTTP gate (same as the song loader and World Tour). |
| prefix `ProgressionTracker.UpdateSongStats`, `GameplayManager.SaveReplayAndStats`, `AchievementManager.ApplyResultStats` | No progress, replay or achievement saving for slow songs. |
| prefix `GameplayManager.Awake`, postfix `SpawnPlayers`, prefix `OnDestroy` | Song lifecycle. On a slow song: `CancelPerformanceServer` and `Band.DisableSaves()`. |

## Online endpoints that carry results

- `/api/player/room/track_stream`: the live performance stream, which feeds leaderboards.
- `/api/player/replay/`
- `/api/player/stats/{id}`
- `/api/player/leaderboards/...`
- `/api/player/analytics/gameplay`
