# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

**WIRED** — a Unity 6 (6000.x LTS) third-person survival horror game with a PSX aesthetic. Render pipeline: **URP 17.4.0**, Compatibility mode. All game scripts live under `Assets/_Project/Scripts/` (formerly `Assets/Scritps/`, with the typo — renamed during the asset reorganization).

## Assets layout

`Assets/` has exactly five top-level entries, and new content must go into one of them:

- **`_Project/`** — everything the team authors. `Art/` (`Animations`, `Fonts`, `Materials`,
  `Models`, `Textures`), `Audio/`, `Input/`, `Prefabs/`, `Scenes/`, `ScriptableObjects/`,
  `Scripts/`, `Settings/`. The leading underscore keeps it pinned at the top of the Project window.
- **`ThirdParty/`** — imported packs, each kept exactly as it shipped so a future re-import
  from the Asset Store overwrites cleanly. **Never edit or reorganize a pack in place.** If you
  need a variant of a pack asset, copy it into `_Project/` and change the copy.
- **`_Archive/`** — kept but not part of the game: crash-recovery scenes (`Recovery/`) and old
  screenshots. Nothing here should be referenced by a shipping scene.
- **`Resources/`** and **`TextMesh Pro/`** — Unity resolves both by folder name; do not move them.

Where imported content goes (the folders drifted twice; these are the rules the 2026-09-25 cleanup applied):

- A pack with its own folder tree (Asset Store, a `.unitypackage`) imports at the `Assets/` root by
  default: move its folder into `ThirdParty/` right after importing.
- A single downloaded model (Sketchfab and the like) goes to `_Project/Art/Models/Downloaded/<name>/`
  with the `source/` and `textures/` it came with. Prefabs built from it go to `_Project/Prefabs/`.
- `Prefabs/` holds prefabs only, and `Materials/` holds materials and shaders only. Loose models go
  to `Art/Models/`, textures to `Art/Textures/`, materials to `Art/Materials/`.
- Exception: a texture that an FBX's embedded material finds **by file name** at import time stays
  next to that FBX. Moved elsewhere, a re-import (any fresh `Library/`) can come out untextured.
  Example: `Art/Models/Environment/LampBaked1k.png`.
- Unity drops crash-recovery scenes in `Assets/_Recovery/`: move them to `_Archive/Recovery/` or
  delete them. Never commit them at the root.
- Always commit an asset together with its `.meta`, and never regenerate a `.meta`: the GUID in it
  is what every reference points to. Almost every broken reference found in the cleanup came from
  assets created before 2026-06-07, when `.meta` files were git-ignored.

Scenes live in `_Project/Scenes/` under `Bootstrapper/`, `Data/`, `GameScenes/`, `UI/`, and
`Dev/` (test and sandbox scenes). Editor tooling that hardcodes an `"Assets/..."` string —
`PlayModeStartSceneSetter`, `SO_PostProcessToggle` — must be updated whenever one of these folders moves; asset **references**
survive a move on their own because Unity resolves them by GUID, but **path strings do not**.

## Language rule (hard requirement)

**All code is written in English.** This covers, without exception:

- Comments — inline `//`, block `/* */`, and XML doc comments (`/// <summary>`).
- String literals — `Debug.Log`/`LogWarning`/`LogError` messages, `[Header]` and `[Tooltip]`
  attributes, `[CreateAssetMenu]` and `[ContextMenu]` labels, and **player-facing text**
  (interaction prompts, UI labels, save-slot descriptions).
- Identifiers — class, method, field and local names.

The whole of `Assets/_Project/Scripts/` was migrated to English. Do not reintroduce Spanish in code,
including in new files. Team-facing documentation under `docs/` stays in Spanish (except this
file) — the rule applies to code, not to docs.

Files must be saved as **UTF-8**. A previous non-UTF-8 save corrupted accented characters
across the codebase (`V�lvula`, `M�dulos`); the English migration removed those, but check
your editor's encoding before committing.

## Development

This is a Unity project. There are no CLI build commands. All compilation, scene editing, and testing happen inside the **Unity Editor**. Open the project by launching Unity Hub and selecting the repo root. The Editor auto-compiles on file save.

To run the game from a fresh state, open the `Bootstrap` scene and press Play. Do not press Play from an isolated scene unless you are intentionally testing that scene in isolation.

**Tests** (Window › General › Test Runner › EditMode, all of them):
- `Tests/EditMode/` (asmdef `WIRED.Tests.EditMode`) — the pure logic of `WIRED.Utils` and `WIRED.Nemesis.Logic`. That asmdef cannot see the game code (Assembly-CSharp has no asmdef).
- `Tests/Integration/Editor/` (no asmdef → **Assembly-CSharp-Editor**, which does see the game code):
  - `GameRulesEditModeTests` — game classes on throwaway GameObjects (the checkpoint rollback, the player's owner locks, the save format, `RunSeed`).
  - `ProjectIntegrityTests` — assets: build scenes exist and start Bootstrap → Data, unique `itemID`s, console comments that fit in 3 lines, no missing scripts in prefabs or game scenes.
  - `BootPlayModeTests` — an edit-mode `[UnityTest]` that enters Play itself (`yield return new EnterPlayMode()`, its first statement), so it boots the real game from Bootstrap to the main menu and fails on any `Debug.LogError` on the way. Read-only on the player's data: no run, no save slot, no setting written. One Play session only, because each enter/exit is a domain reload.
- Run through Unity MCP, a run that enters Play loses its job after the domain reload (the job stays "running"); read the results from the Test Runner window, or run them with a `TestRunnerApi` callback that writes a file.

Additional documentation in `docs/`:
- `docs/Nemesis-System.md` — the Nemesis for designers and level artists: activation, senses, routes, audio, tuning, how to verify
- `docs/UI-System.md` — UI architecture, MVC pattern, scene lifecycle, pause system
- `docs/Ambience-System.md` — ambient audio: the four layers, mixer setup, zone profiles, verification
- `docs/Materials-System.md` — shaders, vision fog, item highlight, flicker scripts
- Pending UI work: the *Pendiente* section at the top of `docs/UI-System.md` (`TODO-UI.md` was retired on 2026-11-29)

## Design specs

Nine GDD documents define the intended scope of the systems below. They are team documents (Docs /
Drive), not files in this repo. They were written at different moments against different states of
the code, so read them with one rule: **where a spec and this file disagree about how something
works *today*, this file wins; where they disagree about what the feature is *meant to be*, the
spec wins.**

| Spec | Version | Where it stands in code |
|---|---|---|
| Inventory System | v2.0 | Built. Gaps: the audio player and the item catalogue — see *Inventory* |
| Player System | v1.1 | Built, and **deliberately divergent** — there is a sprint the spec forbids. See *Spec deltas — Player* |
| Interaction System | v1.0 draft | Built for Variant A. Variant B (lateral inventory) was dropped — see *Spec deltas — Interaction* |
| Nemesis System | v1.0 draft | Built, and well past the spec. The spec is the document that is behind — see *Spec deltas — Nemesis* |
| Audio System | v1.1 | **Routing built, content still thin.** 53 `SO_SoundData` for ~255 clips on disk — see *Spec deltas — Audio* |
| Music Spec | v1.1 | 1 of 7 pieces. No `MusicManager` — see *Spec deltas — Music* |
| Light System | v1.0 draft | Built as something else: the **vision fog**, not the spec's light model — see *Spec deltas — Light* |
| Hiding System | v1.0 draft | **Built** (`Scripts/Hiding/`, plan Phases 1–2), but **no spot is placed in `WIRED_Zona1_Blockout`** — only the Dev scenes have them. See *Hiding spots* |
| Obstacle System | v1.0 draft | **Not built.** Nothing in the project climbs, vaults, pushes or clears — see *Environmental obstacles* |

### Spec vocabulary that does not exist in this codebase

The three newer specs are written in a generic Unity idiom and name APIs this project never had.
Implemented literally they compile against nothing, or worse, they get re-implemented alongside the
real system and the two disagree. The mapping:

| The spec says | This project actually has |
|---|---|
| `PlayerController` | `PlayerStateManager` (`_Project/Scripts/Player/Player FSM/`) |
| `OnNoiseGenerated(origin, radius)` | **No noise event exists.** See *Noise is a sphere, not an event* |
| `SetHidden(bool)` | `PlayerStateManager.IsHidden`, a plain settable bool, today toggled only by the `R` debug key |
| `SetTrapped(bool)` / "block all input" | `IsDisabled` → `EPlayerState.Disabled`, or `IsInteracting` → `Interacting`. There is no `SetTrapped` |
| `SetSpeedMultiplier(float)` | `PlayerStateManager.SpeedMultiplier`, written by the states. `EffectiveMoveSpeed` is the penalty-scaled base it multiplies |
| `CharacterController`, capsule height 0.6, step offset | Rigidbody + `CapsuleCollider`; stance heights are `SO_Movement.StandingHeight` / `CrouchHeight`, and standing up is gated by `HasHeadroomToStand()` |
| `HidingData` / `ObstacleData` SOs | Do not exist. Create them under `ScriptableScripts/` — tunables belong in an asset, not on the component |
| `NemesisController.Activate()` | `NemesisStateManager.Activate()`, gated on `NemesisController.activatedByPuzzleId` |
| `NemesisController.SetDifficultyLevel(n)` | **Does not exist.** `NemesisEscalation` (Data scene) installs the tier for the **completed puzzle count**, not a module count: `ModuleManager` is the device timers and never advances the story. Nothing calls it; it re-reads the count by itself — see *Nemesis: escalation* |
| `visionRange` / `hearingRange` / `proximityDetectionRange` | `SO_NemesisData.ViewRange` / `ListenRange` / `ProximityDetectionRange` — plus `FocusAngle` and a peripheral awareness band the spec predates |
| "state X transitions to Y" | States never decide transitions. `NemesisDecision` + `SO_NemesisPriorities` do — see *Nemesis: the decision layer* |
| "the Hub blocks the Nemesis" (in code) | A NavMesh `Not Walkable` modifier volume. There is no C# side — see *Safe zones* |
| `ModuleManager.GetActiveModuleTimeRemaining()` / `GetActiveModuleTotalTime()` | `GetActiveModule()` returns the `ModuleRuntime`; it already exposes `TimeRemaining`, `TimerProgress` (the bar fill the spec computes by hand), `FormattedTime` and `BarColor`. The total is `Data.TimerDuration`. `GetExplodedCount()` exists exactly as specified |
| `AudioManager.PlaySFX(AudioClip, pos)` — an `AudioClip` argument | Every `Play*` takes a **string id** that must resolve to an `SO_SoundData` asset dragged into the `AudioManager.sounds` array. A clip sitting in `_Project/Audio/` with no SO is unreachable; a wrong id logs a warning and plays nothing |
| `IInteractable.GetPromptText()` | `GetPromptText()` (the same name since 2026-09-25; it was `GetInteractText()`) **plus** `GetInfoText()` — the second is exactly the spec's §6.1 "Necesitas X" informative prompt, and it already exists |
| `IInteractable.OnInteract(PlayerController player)` | `Interact()`, no argument. Interactables reach the player through `PlayerRegistry` and the manager singletons |
| `PlayerController.OnDangerDetected()` | **Does not exist**, and neither does the `InDanger` state it would set. The danger *feedback* survives as `VignetteProximityView` (the dark gradient) and the static `PlayerCameraFeed` adds as the Nemesis closes in (the red `VignetteChaseView` was removed on 2026-10-05), driven straight off `NemesisEvents` |
| `MusicManager` (`SetZone`, `PlayChaseMusic`, `OnEnterHiding`, `OnPuzzleResolved`, stinger source) | **Does not exist.** `NemesisChaseMusic` covers the chase cue only; `AudioManager.PlayMusic(id)` owns one 2D source and has **zero callers**. The one other music player is `MusicCrossfadePlaylist` (menu music, driven by `MainMenuController`) |
| `AmbientManager` / `DuckAmbience` / `RestoreAmbience` | `AmbienceController` + `AmbienceZone`. The duck hooks are `FadeOutAll` / `FadeInAll` (already used by `NemesisChaseMusic`) and `SetTensionScalars` (no callers) |
| `ZoneTracker.OnPlayerZoneChanged` / a `ZoneType` enum | **Does not exist.** The project has no notion of "which zone is the player in". The nearest equivalents are two independent trigger push/pop stacks: `AmbienceZone` → `AmbienceController` and `LightZone` → `VisionRangeController` |
| `FootstepSystem` (player or Nemesis) | `FootstepEmitter` + `SO_FootstepBank`, one component on both walkers — see *Footsteps and breathing*. The spec's `footstepInterval = distance / speed` is not how either of them is cadenced today: both run on `AnimationEvent` |
| `AudioMixerSnapshot` (`Paused`, `InHiding`, `NemesisMuffled`, `NemesisClear`) | `MasterMixer.mixer` has exactly one snapshot, the default. Pause ducking is `AudioManager.PauseDuck`, a global multiplier; Nemesis occlusion is `NemesisAudio.occludedVolumeMultiplier`, eased per source. Neither applies a lowpass |
| `NemesisController.PlayVoiceLine(VoiceLineType)` | **Does not exist.** `NemesisAudio` crossfades one looping clip per state and nothing else |
| `LightManager`, `ZoneLightController`, the generator | **Do not exist.** No light in the project can be switched on by the player |
| `AdaptationController` / `adaptationProgress` / `darkThreshold` | **Do not exist.** Standing still buys the player nothing today |
| per-zone `lightLevel`, `playerVisibilityFactor`, `encendedorContribution` | **Do not exist.** `FieldOfView` has no light term at all — darkness does not shorten the Nemesis's sight and a lit room does not lengthen it. The per-zone knob that *does* exist is `SO_VisionFogConfig`, and it drives what the **player** sees, not what the Nemesis sees |
| "the device's light" / "el encendedor" | The fog's player light range, driven by `PlayerModuleLight` (`playerLightRange`) and read by `VisionRangeController` to punch a hole in the vision fog. `FogLightSource` exists but is placed nowhere |

### Noise is a sphere, not an event

Every spec that talks about noise — hiding (breathing, exhaling), obstacles (scraping a shelf,
crossing rubble) — assumes a fire-and-forget event the Nemesis subscribes to. **That is not how
this project hears.**

The player carries a `SphereCollider` (`PlayerStateManager.AudioEmitingZone`) on the listen mask.
The movement states set its radius per gait from `SO_Movement` (crouch 1 / walk 2 / run 6) and
`PlayerIdleState` switches the whole GameObject **off**, which is why standing still is silent.
`FieldOfListening` sweeps every `listenDelay` (0.1 s), reads the emitter's real radius off the
collider it caught, and scales it by `SO_NemesisData.NoiseRangeScale` before attenuating through
walls (`WallOcclusionMultiplier`) and floors (`FloorOcclusionMultiplier`).

Three consequences for anything that wants to "make a noise":

1. **A noise is a duration, not an instant.** Enable the emitter at the radius you want and leave
   it on for longer than one sweep — anything under 0.1 s can fall between two sweeps and be heard
   by nobody. A single-frame pulse is a coin flip.
2. **Restore what you changed.** The emitter is shared with the movement states. A radius or an
   active flag left behind makes the player permanently loud or permanently deaf-to-the-monster for
   the rest of the run, and nothing errors.
3. **The number in the spec is not metres of audibility.** It is the emitter radius, before
   `NoiseRangeScale` and before occlusion. Tune against `NemesisGizmos`, which draws the three gait
   radii to scale, rather than against the spec table.

Adding a real `OnNoiseGenerated` event is a legitimate design change, but it is a change to the
Nemesis's hearing model and has to replace the sphere, not sit beside it. Two sources of truth for
"how loud is the player" is the same failure the project already paid for with layer masks.

### Spec deltas — Nemesis

The Nemesis spec v1.0 is the oldest of the four and the code has moved past it. Things it describes
that are **no longer true**: transitions living inside states, a single vision cone, `Vector3`
distance checks, and detection being all-or-nothing. Its difficulty escalation (§7.2) is built with
three deltas — by puzzles, never speed, search time untouched — see *Nemesis: escalation*. Things it
asks for that are **still missing**:

- **The capture cinematic (§5) is the grab** (see *The grab*): both bodies staged on one animation and
  a shot that picks its own angle. Anything the spec asks beyond that is not built. The capture
  **stinger** (`NemesisAudio.captureStingerSoundId`) and the activation cue (`activationSoundId`)
  both play now; the cue is skipped when the Nemesis is woken by script, so in Zona 1 it is heard
  only in the escape's reveal.
- `underTableVisionMultiplier` (hiding spec §3) **exists**: `SO_NemesisData.UnderTableVisionMultiplier`
  (0.5), read by `FieldOfView`.

**`NemesisStateManager.BaselineData` is a trap that has already been disarmed once.** The Director's
sensory boost is a *loan*: widened senses installed for the length of a pressure request and handed
back. It used to cache the first `SO_NemesisData` it ever saw and restore that, which is correct
only for as long as nothing changes the Nemesis's tuning permanently. Escalation is exactly such a
change, and against a cached restore target the first pressure request after a puzzle would silently
revert the whole progression — with the monster still behaving, so nothing would look broken. Both
ends of the loan read `BaselineData` fresh, and since plan Fase 7 it really moves:
`NemesisEscalation` swaps it through `InstallBaseline`, which raises `NemesisEvents.OnBaselineChanged`
so the Director rebuilds a loan cloned from the old one. **Do not reintroduce a cached restore
target**, and scale from `AuthoredData`, never from the current baseline.

### Spec deltas — Player

The player spec is the one where **the code deliberately left the spec behind**, so read the
divergences as decisions, not as bugs to fix back:

- **Sprint exists, and the spec forbids it.** Spec §1.2 lists "correr (sprint)" among the
  restrictions that "no deben implementarse". The project has `SO_Movement.SprintSpeedMultiplier`
  (1.5), a `Sprint` action in `InputSystem_Actions`, `CameraSprintEffect`, a third noise radius
  (`runNoiseRadius` 6, against walk 2 / crouch 1) that `NemesisGizmos` draws to scale — **and the
  M2 module penalty is defined as a sprint reduction** (`SprintPenaltyFactor`). Removing sprint now
  would delete one of the three module penalties. The spec is the document that is behind.
- **Third-person orbital camera**, which is what spec §4 asks for: `CinemachineOrbitalFollow` plus a
  Deoccluder plus a pivot that drops on crouch (`SO_CameraConfig.CrouchPivotDrop`). The spec's
  `shoulderOffset`, `maxVerticalAngle` (80) and camera-wall raycast are all present; `fov` ships at
  72 rather than the spec's 70, and `crouchSpeedMultiplier` at 0.45 rather than 0.6.
  **The Deoccluder is the spring arm, and its blind spot must fit inside the capsule:**
  `MinimumDistanceFromTarget + 2 × CameraRadius` stays under the capsule radius (0.3). It ships at
  0.05 + 2 × 0.12 = 0.29. Its sweep starts that far from the pivot and misses whatever already
  overlaps the first sphere, so raising either value lets the camera go through a wall the player has
  their back to (at 0.4 / 0.2, 6.7% of sampled Zona 2 shots ended behind geometry; now 0.1%).
  Geometry the camera must not cross needs a collider on Default, Ground, Wall or Props.
- **Crouch is not a plain toggle.** Standing up is gated by `HasHeadroomToStand()` against
  `standBlockMask`, with a `wantsToStand` latch honoured the frame the ceiling clears. A C press
  under a duct does nothing, on purpose. The same rule covers a *lock*: a plain `IsDisabled = true`
  sends the FSM through Disabled, whose way out of Crouch stands the capsule up into the ceiling
  and the player sinks through the floor. `ModuleExplosionSequence` therefore locks with
  `DisableKeepingCrouch()`: with no headroom the FSM stays in Crouch, frozen
  (`HoldsCrouchPose`), and control returns crouched; with room it is exactly `IsDisabled = true`.
  Captures, the Architect lines and the escape sequence still use the plain lock.
- **`InDanger` was deleted** (spec §7 lists it as a state). It was never registered in the state
  dictionary. Its feedback half survives in the vignette views.
- **Movement is Rigidbody + CapsuleCollider**, not `CharacterController` — see the vocabulary table.

Matching the spec without drama: `moveSpeed` 3.5, `acceleration` 8, unlimited inventory, capture →
checkpoint against three modules → Game Over as two different endings, ESC always live, and the
interaction/inventory input locks.

**Missing from the player spec:** nothing structural any more — footsteps and breathing are built
(*Footsteps and breathing*) and so is `Hidden` (*Hiding spots*).

**Sprint mode (09/11).** Settings > Controls has *Toggle Sprint (Shift)*: off (default) = hold Shift as
always; on = a press starts the sprint and the next stops it. The key is `Settings_SprintToggle`, read
by `GameInput.SprintActive` (reloaded on `SettingsModel.OnSettingsApplied`). `PlayerMovingState`
calls `GameInput.ReleaseSprint()` on exit, so stopping, crouching or hiding ends a toggled sprint.

**Crouch mode (09/11).** *Toggle Crouch (Ctrl)*, on by default (the original toggle). Off = crouched
only while Ctrl is held: `PlayerStateManager.InputUpdate` crouches on the press and asks to stand on
the release, through the same `wantsToStand` / `HasHeadroomToStand()` latch. It reacts to edges only,
never to the held state, so a crouch another system set (a box released, a capture) is not undone.
Key `Settings_CrouchToggle`, read by `GameInput.CrouchToggleMode`. In both modes Ctrl is ignored while
a box is grabbed (`IsInteracting`): there is no crouched push, and `IsCrouch` alone drops the camera and
shortens the Nemesis's sight.

**Settings, what applies each control** (all on `SettingsModel.OnSettingsApplied` unless noted):
Brightness / Contrast / Gamma → `PostProcessSettingsApplier` (Data, on the Global Volume), **live while
the slider moves** (`SettingsModel.OnPicturePreview`); CRT / Dither → `PS1EffectApplier`; Sensitivity /
Invert Y → `CameraSensitivityApplier` (Player prefab); Sprint / Crouch modes → `GameInput`;
Resolution / Window / FPS / VSync → `ScreenSettingsApplier` (Resolution does nothing in the editor);
Graphics → `GraphicsQualityApplier`; volumes → `AudioManager`, live. Apply saves and closes; Reset and
Back revert to the values Settings opened with.
- **Brightness did nothing until 09/11**: the level's Main Camera has `renderPostProcessing` off, so
  no Volume effect ever rendered. `PostProcessSettingsApplier` now turns it on for the main camera of
  every scene that loads. Its mapping was also off-centre (the default 0.7 meant +0.8 EV, and gamma
  wrote `w = 1` where URP's neutral is 0); now 0.5 on all three sliders is the picture as authored:
  exposure −1.5..+1.5 EV, contrast −40..+40, gamma `w` −0.4..+0.4. A saved value from before still
  applies as saved: Reset in Settings, or delete the `Settings_Brightness` / `Contrast` / `Gamma` keys.
- **Graphics (Low / Medium / High)**: `GraphicsQualityApplier`, static and self-starting (no component).
  Texture resolution full / half / quarter (`QualitySettings.globalTextureMipmapLimit` 0 / 1 / 2),
  LOD bias 2 / 1 / 0.6, anisotropic forced / per texture / off. Only textures with mipmaps shrink. In
  the editor it puts the original QualitySettings back when Play ends. Key `Settings_GraphicsQuality`,
  default High.

### Spec deltas — Interaction

Built to spec, and in one place stricter than it:

- One `E`, a 0.2 s cooldown (`InteractionManager.InteractCooldown`), exactly one prompt on screen,
  `CanInteract()` / `IsRepeatable()` honoured, and the four simple types (recoger, activar,
  inspeccionar, abrir puerta) all shipping.
- **Target selection does not use the spec's dot-product rule.** `InteractionProbe` fires a sphere
  cast through the crosshair's own viewport point, measures reach **from the player** rather than
  from the lens, and judges occlusion separately, with a thin solid-only line of sight, so
  interaction volumes may stay triggers. On a rig whose camera orbits ~3.4 m behind the character,
  the dot-product rule picks the wrong object. Do not replace this with the spec's version.
- **Variant A ships** (`SocketInteractable`: E plus the item in the inventory = immediate insertion).
- **Variant B is not built and not planned.** The lateral-inventory skeleton (`LateralInventoryView`,
  `LateralInventorySlotView`) was deleted on 2026-10-05; no puzzle in the project requested it.
- **Spec §8's specials**: hiding is built (*Hiding spots*); climbing, the window vault, the shelf push
  and the sync station do not exist. The elevator panels are real and not in the spec at all.

### Spec deltas — Audio

The **plumbing matches the spec closely; the content does not reach the game.**

Built as specified: the eight-bus mixer (`Master > Music, Ambience, SFX, Player, Nemesis, UI,
Voice`), an `AudioManager` singleton with one entry point per bus, `PlayLoop(id, source)` for
externally-owned loops, `spatialBlend` 1 for anything played at a position and 0 otherwise, and
`ignoreListenerPause` forced on UI and Voice so menu clicks survive the pause.

**The content gap is the headline.** `_Project/Audio/` holds about 255 clips — footsteps for
six surfaces, five breathing loops, the whole module set (tick normal and urgent, activation,
explosion, damage loop, resolve, game-over, device hum, M2 chest vibe), Nemesis breathing and voice,
generator and flicker audio, the save-point set, the UI set. **53 `SO_SoundData` assets exist** (16
until October). The rest is a file on disk that no id resolves to and no call site asks for.
Authoring the SO is the cheap half of the work and it is the half that is missing, not the recording.

Where audio actually fires today: doors (from `AnimateOpen`/`AnimateClose`, so the Nemesis opening a
door is audible), notes, pickups (with the `SO_ItemCategoryConfig` fallback), sockets, valves, the
sequence panel, the elevator, the sub-puzzle completion sting, the module countdown and explosion,
the Nemesis activation cue and capture stinger, and the UI (`UISounds` + `UICanvasSounds` on 8
canvases).

**Footsteps and hidden breathing are built** — see *Footsteps and breathing* under Architecture.
That covers `PLY_01`–`PLY_07`, `PLY_08`/`PLY_11` and `NEM_01`/`NEM_02`.

**Missing outright, in spec-table order:** `NEM_06`–`NEM_13` voice lines (there is no
`PlayVoiceLine`); the module activations, penalties and resolutions (`ModuleManager` has no audio
call; the countdown and the explosion do sound); every `TRP_*` (the traps themselves do not exist);
every `LUZ_*` — `FlickerLight`, `MonitorFlicker` and the generator have no `AudioSource` between
them; and every `SAV_*`. `PLY_09`/`PLY_10` (hold breath and the exhale) are built with hiding.

Deltas in mechanism rather than in scope:

- **Pause.** The spec wants a `Paused` snapshot with a lowpass on everything but UI. What exists is
  `AudioManager.PauseDuck`, a global multiplier that `AudioBackgroundApplier` fades and that exempts
  UI. Same intent, no lowpass, and `NemesisChaseMusic` still ignores it.
- **Nemesis occlusion.** The spec wants `NemesisMuffled` / `NemesisClear` snapshots driven by a zone
  comparison. `NemesisAudio` instead eases a per-source volume multiplier off the same wall raycast
  `FieldOfListening` already runs — attenuation, never a cut, and no zone system needed.
- **`SO_SoundData` carries 3D rolloff, `minDistance` and `maxDistance` per clip.** The spec assumes
  the AudioSource is configured at the call site; pooled sources are created in code and would
  otherwise inherit Unity's `maxDistance` of 500, which makes distance useless as information.
- **Bank content does not go through ids.** `AudioManager.PlayClip` (and the `PlayPlayer` /
  `PlayNemesis` / `PlaySFX` overloads that take an `AudioClip`) plays a clip the caller already
  holds, with per-shot volume, pitch and falloff. The id-based path cannot express any of those:
  `PlayInternal` plays everything at volume 1 and pitch 1. Content drawn from a bank — footsteps
  today — uses the clip overloads; content with one fixed sound per event keeps using ids.

**Past the spec:** the entire ambience system. Spec §11 asks for one loop per zone plus an
`OccasionalSoundPlayer`. `_Project/Scripts/Ambience/` ships four layers, coprime loop pairs to defeat
loop detection, weighted event tiers with a repetition penalty, occlusion-aware 3D placement, an
offline tone baker, and a low-frequency comfort toggle for players sensitive to the sub drones. None
of that is in the spec.

### Spec deltas — Music

**One of the seven pieces exists.** `_Project/Audio/Music/` holds a single chase track, and
`NemesisChaseMusic` plays it off `NemesisEvents.OnChaseStarted` / `OnChaseEnded`.

There is **no `MusicManager`**, and therefore none of the spec's transition table: no `ZoneType`, no
`SetZone`, no exploration pieces for Hub / zone / corridor, no crossfade pair of AudioSources, no
stinger source, no ending piece (`AudioManager.PlayMusic` has zero callers anywhere). The menu music
is the one exception to "unreachable as code", and it does not go through `MusicManager` or
`PlayMusic`: `MainMenuController` builds a `MusicCrossfadePlaylist` (`Scripts/Managers/`) over
`mus_mainmenu` and `mus_mainmenu_alt_01`, each played whole twice (A A B B A A ...) with a 4 s
equal-power crossfade at every transition, the loop point of a track included. `Music/` also holds
two short dark stingers (`mus_stinger_dark_01/02`) that nothing plays.
`MUS_02`–`MUS_05` and `MUS_07` are unwritten as content *and* unreachable as code.

Two deltas in the one piece that does exist:

- **Fade timings.** Spec §2 wants 0.5 s in and 2 s out with a reversible fade. `NemesisChaseMusic`
  uses a single `fadeDuration` (2 s default) in both directions. The reversal itself works — the
  target volume is retargeted, not restarted. A capture is the one exception: on
  `PlayerEvents.OnPlayerCaptured` it waits out the grab's shot (`CaptureShotSeconds`) and fades over
  `captureFadeSeconds` (0.6 s, the black cover's fade-in), because the Catch state lasts until after
  the respawn and the music used to play through the whole black screen (WIR-066).
- **It fades the ambience out under itself.** `FadeOutAll` / `FadeInAll` on `AmbienceController` for
  the takeover. The music spec does not ask for this; the *audio* spec §11 does, as
  `DuckAmbience(0.3, 0.5)`. What ships is a full fade rather than a duck to 30% — a stronger reading
  of the same idea.

### Spec deltas — Light

**The light spec describes a system the project did not build. It built a different one, better
suited to the PSX look — but the two are not interchangeable, and the spec's gameplay consequences
are all missing.**

What the spec asks for: a per-zone `lightLevel`, a device light that contributes to a
`playerVisibilityFactor` the Nemesis reads, visual adaptation earned by standing still, and
generators the player switches on for a timed window of visibility.

What exists instead: the **vision fog**. A fullscreen shader (`VisionRangeController` +
`SO_VisionFogConfig`) whose radius is pushed and popped by `LightZone` trigger volumes, with the
player's amber device Light punching a hole through it via `FogLightSource`. It answers "how far can
the player see here", which is the spec's §5 table by another road.

Mapping, so nobody builds the second copy:

| Light spec | What plays that role here |
|---|---|
| per-zone `lightLevel` | the `SO_VisionFogConfig` preset a `LightZone` pushes |
| the device's light (§3.1) | `PlayerModuleLight` driving the fog's `playerLightRange` (`FogLightSource`, which reads a real `Light`, is placed nowhere) |
| degradation by module count (§3.1.1) | **scaffolded, no caller.** `FogLightSource` reads the live `Light`, so dropping its intensity shrinks the fog hole for free — but nothing listens to `ModuleEvents.OnExploded` to drop it |
| flickering lights (§2.3) | `FlickerLight` — and it already follows the spec's own advice: a deterministic `AnimationCurve` per instance with a per-instance offset, never `Random.Range` in `Update` |
| monitors (§2.2) | `MonitorFlicker` (emission pulse through a `MaterialPropertyBlock`) |
| red emergency lights (§2.1) | level dressing, no script — which is exactly what the spec asks for |

**Missing outright:**

- **The generator / timed zone activation (§2.4).** No `ZoneLightController`, no `IInteractable`, no
  timed routine, no fade warning. The single most gameplay-bearing item in the whole spec.
- **Visual adaptation (§3.2).** No `AdaptationController`, no `adaptationProgress`, no exposure or
  lift drive on the post-process volume. Standing still is currently worth nothing to the player,
  which also removes the spec's risk/reward beat.
- **Light as an input to detection (§4).** `FieldOfView` has no light term whatsoever. Hiding in the
  dark does not shorten the Nemesis's sight, the device light never gives the player away, and
  `playerVisibilityFactor` does not exist. The vision fog changes what the *player* sees and nothing
  about what the *Nemesis* sees — the spec's central bargain is not in the game.
- **All of `LUZ_01`–`LUZ_07`.** The clips are on disk; no light component owns an `AudioSource`.

**Past the spec:** the fog shader itself, its 16 bypass zones, the linear-colour discipline in
`VisionFogState` (`Shader.SetGlobalColor` does no sRGB conversion, so every write goes through one
method), `VisionFogClip`/`VisionFogTrack` for driving the fog from Timeline, and
`FogLightBypassPlayerFade`.

### What the code has that no spec asks for

Useful to know before "finishing" a spec: a large share of the project is in none of the nine
documents, and none of it should be deleted for failing to match one.

Ambience (four layers, event scheduler, placement resolver, tone baker, comfort toggle) · the vision
fog and its Timeline track · the whole Nemesis director layer (`NemesisDirector`,
`NemesisRouteGraph`, `NemesisPathOracle`, `NemesisPressureZone`, zone gravitation,
stuck escalation, telemetry, the test console and the editor validators) · the freight elevator and
its own NavMesh · `MovingPlatform` and the carrier hookup · the additive-scene MVC UI framework,
`UIStateManager` and `PauseManager` · the checkpoint system · the PS1 effect and every settings
applier · `SequencePanelInteractable` and its panel UI · `StabilizationCheckController` (the
Ventilation Hub's checks, easy to hard, an orange perfect slice that eases the next check;
`StabilizationPanelInteractable` completes `puzzle_central_piso2` and so resolves M2) · the
ball/basket push puzzle.

## Architecture

### Additive Scene Loading

Navigation between screens is done by loading and unloading **groups of scenes additively**, never by a single scene swap. The system has three pieces:

- **`SO_SceneList`** (ScriptableObject) — maps string labels (`"Menu"`, `"Level1_Group"`, `"UI_SaveSlots"`) to lists of scene names, and declares which scenes are **persistent** (never unloaded).
- **`ScreenEventChannel`** (ScriptableObject) — exposes `RaisePushScreen(label)`, `RaisePopScreen()`, `RaiseClearAll()`.
- **`ScreenManager`** (`_Project/Scripts/Managers/ScreenManager.cs`) — singleton that listens to the channel and performs async load/unload via UniTask.

**Persistent scenes** (`Bootstrap`, `Data`, `LevelUI`, `UI_Settings`, etc.) are loaded at boot by `BootingSceneLoader` and live for the entire session. Their singletons are always accessible. **Pushable scenes** (`Menu`, `Level1_Group`, `UI_SaveSlots`, etc.) are loaded on demand; managers in them die when unloaded. Cross-scene references must use static events or ScriptableObject channels — Unity breaks serialized cross-scene references.

### UI: MVC + UIStateManager

Every screen follows MVC:
- **Model** (`BaseScreenModel`) — plain C# state (no MonoBehaviour), with `Initialize()`, `IsInitialized`, and `OnDataChanged`.
- **View** (`BaseScreenView`) — wraps a `CanvasGroup`; exposes `ShowAsync()`/`HideAsync()` that use `Time.unscaledDeltaTime` so they work during pause (`Time.timeScale = 0`). Never call `SetActive` directly on UI GameObjects — always use these methods.
- **Controller** (`BaseScreenController<TView, TModel>`) — orchestrates. Overrides `OnBeforeOpen`, `OnAfterOpen`, `OnBeforeClose`, `OnAfterClose`.

**Modal UIs** (Inventory, Settings, SequencePanel, DocumentReader, Pause) live in persistent scenes and implement `IModalUI` (`_Project/Scripts/Interfaces/IModalUI/IModalUI.cs`). They must call `UIStateManager.Instance.Push(this)` on open and `UIStateManager.Instance.Pop(this)` on close. The `UIStateManager` is the single authority over `Time.timeScale` and `Cursor` state while any modal is open — individual controllers must not manipulate these directly.

`IModalUI` requires:
- `ModalId` — unique string for deduplication logging.
- `CloseKey` (`ModalCloseKey`: `None`, `Escape`, `Tab`) — which key closes it while it is on top. **Every gameplay UI closes with TAB** (`UI/Close`: Tab, gamepad Select / B); only the pause menu and Settings use ESC (`UI/Exit`). `UIStateManager` routes both keys to the top modal and ignores a key that is not its `CloseKey`, so ESC over a TAB modal opens the pause menu on top (unless `BlocksPause`). One press closes one modal: gamepad B sits on both actions, and `ClosedByKeyThisFrame` keeps the inventory from reopening on the TAB that just closed a note. `UI/Close` is looked up by path (`closeActionPath`), so no scene holds a reference to it. Replaced `ConsumesEscape` on 08/11.
- `BlocksPause` — if `true`, the Pause menu cannot open on top of this modal.
- `RequestClose()` — called externally to request closure.

### FSM (Player and Nemesis)

Both the player and the Nemesis AI use the same generic FSM base:

- **`StateManager<EState>`** (`_Project/Scripts/FSM/StateManager.cs`) — `MonoBehaviour` that owns a `Dictionary<EState, BaseState<EState>>`, drives `Update`/`TransitionToState`, and forwards `OnTriggerEnter/Stay/Exit` to the active state.
- **`BaseState<EState>`** (`_Project/Scripts/FSM/BaseState.cs`) — abstract class with `EnterState`, `ExitState`, `UpdateState`, `GetNextState`, and trigger callbacks.

**Nemesis states**: `Patrolling -> Investigating -> Chasing -> Searching`, plus `Traversing` and the terminal `Catch` (managed by `NemesisStateManager`). `Traversing` means "getting there needs the freight elevator" (or a drop between floors, see *Drops between floors*); it holds that decision open for `SO_NemesisData.ElevatorCommitTime` even with the player out of sight, because a floor slab breaks line of sight for the whole trip and without it the lift ride was abandoned every time. **Which state the Nemesis is in is not decided by the states themselves** — see *Nemesis: the decision layer* below. Detection uses `FieldOfView.cs` (cone + obstacle raycast, polled every 0.1s) and `FieldOfListening.cs`, which occludes sight and sound with *different* masks — a floor blocks sight but only attenuates sound, and that is the Nemesis's only channel to the storey above. Route questions ("reachable? which floor? is the lift on the way?") go through `NemesisPathOracle`, which throttles them; that interval is a stability knob as much as a cost one, since a verdict flipping frame to frame makes the FSM oscillate. `NemesisTelemetry` fires `NemesisEvents.OnChaseStarted/Ended` when entering/leaving the `{Chasing, Catch}` set — `Traversing` is deliberately NOT in it, since the player is a storey away and unreachable — and `OnProximityChanged` every frame from the real distance to the player (`SO_NemesisData.proximityRadius`). Proximity drives `VignetteProximityView` in the HUD and the static of `PlayerCameraFeed` (`SO_PlayerCameraFeedConfig` § Nemesis closing in); the red `VignetteChaseView` was removed on 2026-10-05. Entering `Catch` also schedules `GameResultManager.ReportLoss` after `captureDelay`.

**`NemesisStateManager` is a facade, not an implementation.** It owns the FSM and the shared references; everything else lives in sibling components on the same GameObject, all auto-added when missing so no existing prefab needs re-saving: `NemesisPathOracle` (throttled route queries), `NemesisTelemetry` (the events above), `NemesisStuckEscape` (no-progress watchdog and its warp out), `NemesisLifecycle` (dormancy, agent tuning from `SO_NemesisMovement`, and every teleport), `NemesisLookAround` (sweeps the gaze while standing still), `NemesisAudio` (the per-state loops — added **last, after the sensors**, for the reason its own entry gives). `NemesisElevatorUser` is resolved with `GetComponent` but deliberately **not** auto-added: unlike the others it is a real feature with scene wiring behind it, and a level with no freight elevator should not silently grow one. The states keep calling `NemesisStateManager`, which forwards — that is what the facade is for. Teleports must go through `NemesisStateManager.WarpTo`, which invalidates the cached route verdict and resets the stuck sample; a warp that skips either leaves the FSM steering from the floor it just left, or the watchdog reading the jump as ground covered on foot. In editor and development builds it also adds `NemesisTraceRecorder`, a debug tool nothing holds a reference to: it writes one CSV row every 0.25 s, one per state change and one whenever a sighting is gained or lost (state, winning rung and note, gait, senses, belief age and source, path pending/status, commanded vs real speed, lift, stall, stuck counters, position; and, from 05/10, the range the last vision sweep used with the crouch in, why that range is what it is, whether the player is crouched / hidden / holding their breath, why it is not seeing them — `SightMiss`, filled in by `FieldOfView` from what the sweep already worked out, no extra ray — why it last lost them and how long ago) to `Logs/NemesisTrace/` (persistentDataPath in a dev build) — read it after a playtest instead of reconstructing the frame from memory.

Adding a state to `ENemesisState` has three non-obvious consequences: `NemesisAudio.stateLoops` is a designer-authored array, so a state with no entry crossfades the monster to **silence**; `NemesisStateManager.IsNavigatingState()` decides whether the stuck watchdog runs in it; and no rung of the priority ladder will ever ask for it until you add one, so it is unreachable by default. **Append the new value at the end of the enum** — `SO_NemesisPriorities.asset` stores every rung's target as an integer, so inserting in the middle silently rewrites the designer's whole ladder into a different one.

**Player states**: `Idle, Moving, Crouching, Hidden, Interacting (BoxInteracting), Disabled` (managed by `PlayerStateManager`). `Hidden` is the working hiding state (`HidingSpot` puts the player in it; breathing and holding breath live there); see *Hiding spots*.

### Singletons

`Singleton<T>` (`_Project/Scripts/SingletonCreator/Singleton.cs`) is the base for global managers. Call `CreateSingleton(dontDestroyOnLoad)` in `Awake`. Use `Singleton<T>.Exists` before accessing `Instance` from contexts where the singleton might not be initialized.

Persistent UI controllers that live in persistent scenes (e.g., `SettingsController`, `InventoryManagerUI`) use a plain `public static T Instance { get; private set; }` set in `Awake` — they do not need `DontDestroyOnLoad` because the scene already ensures one instance.

### Static Event Bus

Communication between systems in different scenes uses **static C# events**. Key events:

| Event | Dispatcher | Consumers |
|---|---|---|
| `PauseManager.OnPauseStateChanged` | PauseManager | PauseManagerUI |
| `GameResultManager.OnGameResult` | GameResultManager | WinController, ResultScreenController |
| `SettingsModel.OnSettingsApplied` | SettingsModel | CameraSensitivityApplier |
| `NemesisEvents.OnChaseStarted/Ended` | NemesisStateManager | PlayerCameraFeed (its disturbance is gated by `threatOnlyWhileChasing`, on by default), NemesisChaseMusic, NemesisTension |
| `NemesisEvents.OnProximityChanged` | NemesisStateManager | VignetteProximityView, PlayerCameraFeed (corrupted blocks of picture and a scrambled overlay that grow with proximity) |
| `NemesisEvents.OnStateChanged` | NemesisTelemetry | NemesisAudio, NemesisEyes |
| `NemesisEvents.OnCaptureResolved` | NemesisCatchState | CaptureFadeView |
| `NemesisEvents.OnSearchEnded` | NemesisTelemetry | PlayerHabitTracker |
| `NemesisEvents.OnChaseStalled` | NemesisChaseProgress | PlayerHabitTracker |
| `NemesisEvents.OnBaselineChanged` | NemesisStateManager.InstallBaseline | NemesisDirector |
| `HidingEvents.OnEntered/Exited` | HidingSpot | NemesisHidingAwareness (entered only), HidingOverlayView, PlayerHabitTracker |
| `InteractionEvents.OnTargetChanged` | InteractionManager | InteractionPromptView |
| `InteractionEvents.OnGlobalMessage` | any system, via `RaiseGlobalMessage` | InteractionNotificationFeed |
| `InventoryEvents.OnItemAdded/Removed/Consumed` | InventoryManager | InteractionPromptView, InteractionNotificationFeed, ModuleHUDView |
| `UIStateManager.OnModalPushed/Popped` | UIStateManager | (subscribers as needed) |

**Subscribe in `Awake`, unsubscribe in `OnDestroy`** — never in `OnEnable/OnDisable` for static events, as the delegate outlives the GameObject's enabled state.

### Gameplay Input Guard

```csharp
// In any Update() that reads gameplay input:
if (PauseManager.IsGameplayInputBlocked) return;
```

`IsGameplayInputBlocked` is `true` when the game is paused OR when any `IModalUI` is open (`UIStateManager.IsAnyModalOpen`). `Time.timeScale = 0` stops physics but does NOT stop `Input.GetKey*` — the guard is required for all logical input.

### Interactable System

`IInteractable` (`_Project/Scripts/Interfaces/IInteractable/IInteractable.cs`) defines `CanInteract()`, `Interact()`, `IsRepeatable()`, `GetPromptText()`, `GetInfoText()`.

Detection is a **crosshair SphereCast**, not trigger registration, and all of it lives in `InteractionProbe` (`_Project/Scripts/Interactables/InteractionProbe.cs`), shared by `InteractionManager` and the Scene-view `InteractionRangeGizmo`. The cast goes through the crosshair's viewport point but **starts at the point of that line closest to the player's chest**, and reaches `SO_InteractionManager.InteractionDistance` from there. It runs in steps:

- **Candidate**: the thick ray (`CastRadius`) against `InteractableLayers` only, triggers included, so aiming at small items stays forgiving. The nearest collider that resolves to an `IInteractable` (on itself or a parent) wins.
- **Line of sight**: a **thin** raycast against `BlockingLayers` (solid only) from the start to the point the thick ray touched. Judging it with the thick ray made the surface an item rests on hide the item. Never hiding the candidate: its own solid parts, and its **support** — a solid met within 3 cm of the aimed point, or a convex/primitive collider that holds the candidate whole (a key inside a toilet's convex MeshCollider), or a prop on `SupportLayers` (Props) that **touches** the candidate (a corner or the centre within 5 cm of it; a concave mesh falls back to its bounds overlapping): the barrel a fuse stands in, the crate a key lies on. The same prop with a gap before the item hides it, so a crate blocks a key on its far side. A wall between the player and a panel on its far side still hides it. A solid *interactable* in front (a crate, a door leaf) replaces the candidate.
- **Legacy layout**: with no candidate, the thick ray against `BlockingLayers` resolves interactables whose own collider is solid (door leaves, push boxes on Default). The same pass makes a solid interactable the player is pressed into win over what lies past it.
- **Close range**: with nothing ahead, the last `CloseRangeLead` metres before the player.

`Props` is in `BlockingLayers` (6153, the shared occlusion mask `NemesisSetupValidator` checks) and in `SupportLayers` (4096). From `9330589e` (22/09) until 03/10 it was left out of `BlockingLayers`, which made crates see-through: a key behind a crate could be taken. Now a prop blocks whatever is behind it but never the item it touches, so **a prop that holds a pickup must be on the Props layer** (set it on the prefab instance; walls are not support layers on purpose, a panel in a wall stays hidden from the next room). Barrels `Barrel_3`, `Barrel_3 (1)` and `Barrel_1 (11)` carry that override. `BaseRangeInteractable` only describes *what* the interaction is. Each interactable needs a Collider on itself or on a child in the Interactable layer so the cast has something to hit. When something is not detected, `InteractionRangeGizmo` (Show Hit Point) labels the candidate, the line of sight, what blocked it and what was skipped as its support, each with its layer.

The manager fires `InteractionEvents.TargetChanged(interactable)` when the target changes. Key `[E]` is processed in `InteractionManager.Interact()` with a 0.2s cooldown.

Selection is the **nearest candidate along the crosshair line**, with no dot-product priority when several interactables overlap.

**Zone interactable (the third target slot).** The manager picks its target in this order: the forced one (`SetForcedInteractable`: a push box in hand, a locker the player is inside), then the crosshair cast, then the **zone** one (`SetZoneInteractable` / `ClearZoneInteractable(owner)`). The zone slot is the prompt of the *place* the player stands in rather than of a prop, so it shows only while the crosshair is on nothing else: a door or lever under the reticle still wins. One slot; a caller whose volumes overlap decides who owns it, and clears only with its own reference.

**`LookDownTrigger`** (`_Project/Scripts/Interactables/`) is the one user of it today: a trigger volume with a `CinemachineCamera` as its shot. Standing in it the prompt reads "Look down" (`[E]` key cap from the prompt view); E raises the camera over the player rig (`shotPriority` 100, under the defeat camera's 1000), holds it `holdSeconds` after the brain's blend in has landed, drops it and returns control once the blend out has landed too — both blends are the brain's Default Blend, nothing is hand-lerped. The player is frozen for the shot through `PlayerStateManager.SetInputFrozen` (movement zeroed like `hidingTransition`, minus the Nemesis reading it; `PlayerCameraController` stops reading look input so control comes back facing the way it was left). E again ("Go back") cuts the shot short, even during the blend in; while it plays the trigger is pinned with `SetForcedInteractable`, because the crosshair belongs to the shot's camera and could otherwise find a lever below and pull it with that same E. **No looking down in the dark**: with `requireLightsOn` (default on) the prompt only shows while `PoweredLightSwitch.LevelLightsOn` is true — the lights of any `PoweredLightSwitch` are active, read off the lights themselves because the two `ButtonLights` share one array. A level with no switch is never held back, and a shot already running is not cut when the lights go. The switch's `RequestPromptRefresh` is what makes the prompt appear or vanish while the player stands in the volume. **No looking down in a chase**: `NemesisEvents.IsChasing` (the "being hunted" set, Chasing plus an unresolved Catch) hides the prompt, and a chase that starts mid-shot ends it at once. A capture, a respawn, a cinematic or the trigger being disabled end it at once too. The camera frame (`PlayerCameraFeed`: area name, recording dot, module readout) is only drawn while the player's own rig is the live shot, so the shot camera registers with `PlayerCameraFeed.RegisterPlayerView` in Awake; without that the frame dropped for the whole look and came back with static. Add one with **GameObject > WIRED > Look Down Trigger** (builds volume + camera + wiring; frame the camera with Ctrl+Shift+F). Its volume is drawn in the pale blue of `CameraAreaZone`, in the GizmoManager's `cameras` family.

### Puzzles

Progress is **not** stored on the puzzle objects. `PuzzleStateManager` (`_Project/Scripts/Managers/`) is the
single source of truth and holds five collections keyed by string id: completed puzzles, inserted
sockets, opened doors, valve positions and container slots. Everything else reads from it and
writes to it — which is what lets a scene reload, a checkpoint rollback or a save restore work
without every puzzle object having to serialize itself.

It raises one event, `PuzzleStateManager.OnPuzzleCompleted(string puzzleId)`, and that string is
the spine of the whole game: routes unlock on it (`NemesisRoute.unlockedByPuzzleId`), the Nemesis
wakes up on it (`NemesisController.activatedByPuzzleId`), checkpoints activate on it
(`Checkpoint.puzzleId`), and modules resolve on it (`ModuleData.associatedPuzzleId`). All four use
the same **subscribe + catch-up** shape, and they have to: the event only fires on the transition,
and an object loaded after the puzzle was solved would otherwise never hear about it. Subscribe in
`OnEnable`/`Awake`, then re-check `IsPuzzleCompleted(id)` in `Start`.

A second event says when the world may **react** to the completion:
`PuzzleCompletionAftermath.Settled(string puzzleId)` (`Scripts/Puzzles/`). For a puzzle with no
reward box it fires in the same call, right after `OnPuzzleCompleted`. For a puzzle with a box it
fires when the box's cinematic ends (or is skipped), because the player is frozen during it. The
three Nemesis listeners that would act on a frozen player use `Settled` instead of
`OnPuzzleCompleted`: the activation gate (`NemesisStateManager`), the Director's puzzle triggers
(pressure and staged entrance) and `NemesisEscalation`. Everything else (power, Architect lines,
checkpoints, routes, modules) stays on `OnPuzzleCompleted` and happens under the shot.

**Reward boxes** (`Scripts/Puzzles/RewardBox/`, prefabs `Prefabs/Box/Caja Panel` and `Caja
Teclado`). A sub-puzzle no longer hands its item straight to the inventory when a box is set up for
it: `PuzzleRewardDelivery.Deliver(puzzleId, …)` asks `PuzzleRewardBox.TryReceiveReward` first.
The box is linked by its `puzzleId` dropdown (`[PuzzleId]`); its inspector finds the puzzle asset
that declares that id (any SO implementing `IPuzzleRewardSource`) and shows the item it will give.
The flow:

- **Locked.** Red glow (lock LEDs and screen, the model's `Brillo` material) and a red `Light` +
  `FogBeacon` (`RewardLight` child), so it reads through the fog from the start. E says "Locked".
  It was amber from 26/10 to 08/11; the playday showed amber reads as a clue (it is the colour of the
  player's own light) and testers took the SP1 box for part of the panel, so it went back to red.
  Keep green and blue near zero in `lockedEmission`: a red with ~0.4 in both reads pale pink.
  The beacon hangs 0.47 m above and 0.42 m in front of the box, which at head height next to it read as
  a stray dot (green once unlocked, seen on opening); so it fades out when the player is closer than
  4 m (`nearFadeStart` 4, `nearFadeEnd` 7, measured from the player) and is a long-range tell only.
- **Solved.** A short skippable shot (`RewardBoxCinematic`): the player is frozen, the camera is
  the box's `Shot` child (an `EscapeShotCamera`, framed per box in the Scene view), the fog is
  measured from the shot, and an active Nemesis is held with `SetExternalHold`. The right latch
  opens and its lock falls, then the left one, the screen and light turn green (the glow is one
  channel high and the other two near zero, in linear: the old cyan at 5 on two channels and the old
  red with 0.41 in green and blue both read as white / pale pink under the shot; the unlocked light
  drops to 0.4), and the lid opens on the item model (`ItemAnchor/ItemVisual`, kept switched off until then; drag a model onto
  *Item Model* in the box's inspector to fill it, scaled to fit and stripped of pickup scripts and
  physics). `InteractionManager` targets nothing while `CinematicState.IsPlaying`, so the box the
  shot is aimed at does not light up or take the prompt. Latches and lid are the model's clips through
  `BoxController` (one layer per part, Write Defaults off). The locks fall procedurally
  (`RewardBoxRig`): the model has no animation for them.
- **Open.** E takes the item like a floor pickup (`AddItem`, the one-Special rule applies). The
  light and beacon go out.

A box that loads with its puzzle already solved opens at once, with no shot. Tunables (colours,
timings, prompts, sounds, skip key) live in `ScriptableObjects/RewardBox/SO_RewardBoxConfig`.
`Tools > Puzzles > Set Up Reward Boxes` (re-runnable) builds the controller and the config, wires
both prefabs and links the Zona 1 boxes (`BoxSupport P1_SP1..3`) to their puzzles. The glow parts
carry `ExcludeFromHighlight`, because the crosshair highlight would pin their emission back to its
Awake colour. To test in Play mode: F3 solves SP1, and the component's context menu has *Test: solve
this box's puzzle*.

Sub-puzzle types, each an interactable plus a controller that watches for its completion condition:

| Puzzle | Interactable | Controller | State key |
|---|---|---|---|
| SP1 — button sequence | `SequencePanelInteractable` + `SequenceButtonInteractable` | opens `SequencePanelUIController` | completed puzzle id |
| Sockets / fuses | `SocketInteractable` | — | `SetSocketInserted` |
| Valves | `ValveInteractable` | `ValvePuzzleController.CheckValves()` | `SetValvePosition` |
| Containers / balls | `BallPuzzleItem`, `BasketTrigger`, `GrabbableBall` + `PushBoxTriggerLogic` | `ContainerPuzzleController.CheckContainers()` | `SetContainerSlot` (keyed by **BallId**) |
| Hub | — | `HubPuzzleController.CheckHubCompletion()` | completed puzzle id |
| Doors | `DoorInteractable` | — | `SetDoorOpened` |

`SO_PuzzleData` and its siblings (`SO_SequencePuzzleData`, `SO_ValvePuzzleData`,
`SO_ContainerPuzzleData`, `SO_HubPuzzleData`, `SO_SocketData`, `SO_ValveData`, `SO_ContainerData`,
`SO_DoorData`) carry the ids and the solution. **The id string in the asset is the contract** — a
typo there fails silently, because nothing ever looks up a puzzle that does not exist.

`PuzzleController` / `PuzzleReward` are a generic wrapper that predates the per-type controllers and
still has no callers; see *Current state* below.

**Per-run solutions (Puzzle 1).** **Switched off since 03/11** (`8cc3de83`, for the playday):
*Randomize Each Run* / *Shuffle Each Run* are 0 on all three assets, so today the code is 3-1-4-2,
each SP2 box goes to the basket with its own symbol and the valves are yellow 2 / red 0 / blue 3.
Only the UV lamp's first spot still follows the seed. What follows is how it works when switched on.
Three solutions change every run: the SP1 code, which basket each
SP2 box goes in, and which SP3 valve gets which rule. `RunSeed` (`Scripts/Puzzles/`) holds one seed
per run, dropped by `GameSession.BeginNewSession` (New Game, Retry) and drawn again on first use;
each data asset derives its run's answer from it and its own puzzle id (`RunSeed.RandomFor`).
Nothing stores the answer, so checkpoints, captures and scene reloads keep it without help. Each is a
switch on the asset, and the asset's usual property returns the run's answer, so the controllers did
not change:

- `SO_SequencePuzzleData` · *Randomize Each Run*: a code as long as *Correct Sequence*, digits
  *Min Digit*–*Max Digit* (1–9: the newspaper cannot say "0th floor").
- `SO_ContainerPuzzleData` · *Shuffle Each Run*: deals the table's baskets out among its boxes.
  `ContainerPuzzleRunLayout`, next to the controller, moves the baskets' symbols to match (each
  basket is built showing the symbol of the box the written table puts in it). The baskets never move.
- `SO_ValvePuzzleData` · *Shuffle Each Run*: deals the table's Required Positions (0 untouched,
  2 pointing at the feet, 3 = three turns) out among the valves. The valves never change: yellow
  left, red centre, blue right: each row's *Clue Name* (colour) and *Clue Side* ("on the left").
  Completing it plays *Completed Sound Id* (`sfx_subpuzzle_3_completo` = `sfx_interaction_valvulas_all.wav`,
  the gas escaping, 28 s, volume 0.25, 35 m linear) in 3D from the valve named in *Completion Sound
  Valve Id* (`valve_sp3_2`), 2D if that is empty or not in the scene. It is NOT the generic
  `sfx_subpuzzle_1_completo` chime of the other puzzles: commit `14a6e2f5` (12/10) swapped it for that
  one ("the same 2D confirmation every sub-puzzle plays") and dropped the field; restored on 17/10 at
  Iñaki's request.

The SP2 UV lamp follows the seed too, though it is not a solution. `BoxSymbolRevealLightPositions`,
on the root of `Reflector Symbol Reveal.prefab`, draws one SP2 box in Awake (`RunSeed.RandomFor`, key
`sp2_contenedores.reveal_lamp`, unrelated to the basket shuffle's draw; the boxes are sorted by id
first, so only the seed decides) and moves the whole lamp, fixture included, to that box's X and Z:
that is the lamp lit first. Then it copies the prefab's `Lamp` child (the Light with its
`BoxSymbolRevealLight` and the fog pieces, no fixture model: nobody sees the ceiling through the fog)
over every other box, switched off. Only one lamp is lit at a time; the levers still power the whole
prefab. Heights never change, so the hand-fitted pool fits under every copy. **A box's lamp appears over its
box and then stays put** (Iñaki, 17/11, from a playtest: players pushed the boxes before turning the
lamps on and the lamps hung over empty floor; 26/11: the lamp must not chase the box while it is
pushed): `TurnOn` and `OnEnable` (the levers powering the prefab back on) copy the box's X and Z onto
its lamp once, so boxes pushed while the lamps were off are lit when they come on; there is no
per-frame follow. The extra spots are the fixed lamps; with 3 boxes and 1 spot the light has 4 places,
3 that appear over their box and 1 that never moves. The ceiling fixture stays over the drawn box's
starting place (it is not the light). If no box is found it warns and the lamp stays where the scene
has it. In the editor and development builds it logs `this run's UV lamp starts over …`.
*Extra Spots* adds places that are not over a box, copied the same way after the boxes (so a box keeps
its index and the seed its draw; a spot is never the first lamp lit): a fixed pool the player can
push a box into instead of bringing the light to it. Zona1 has one, `UV Lamp Spot - Frente Caja SP2`
under `PROPS SUELTOS LV1/LIGHTS`, in front of the SP2 reward box (Iñaki, 03/11: "una cuarta luz justo
en frente a la caja de SP2"). Only its X and Z count, and it must not be a child of the lamp root,
which moves over the drawn box on load.

The **UV lamp tablet** (`Prefabs/UV Lamp Tablet.prefab`, a kiosk: round base, pole and a tablet tilted 35° toward the player; placed on the catwalk edge over the box room, under `---- GAMEPLAY ----`, so it does not narrow the walkway — only the pole has a collider besides the head's interaction box) moves the light:
`RevealLampTablet` switches the lit lamp off with `sfx_uv_lamp_off` (an old fluorescent tube, played
where that lamp hangs) and lights the next place (the boxes in id order, then the extra spots),
`travelSeconds` (1.2) later. It
only works while the levers have the lamps on. Its screen (`RevealLampTabletScreen`, shader
`WIRED/Puzzles/UV Lamp Tablet Screen`) is a top-down map of the lamps as seen from in front of it: a
refresh band sweeps down, the violet light travels to its new place and pings when it lands. The map's
centre and scale are fixed once from where the lamps start; after that its dots follow the lamps, so
the dot of a lamp that is off follows its box (that is where it will appear), the lit one stays put (a
dot pushed past the picture's edge sticks to it). Where the tablet left the light is not stored: a reload, a checkpoint or a capture puts it back
over the drawn box.

The clue notes follow through `SO_InventoryItem` *Clue Source* (an `IClueSource`): `TextContent`
fills the text's placeholders with the run's values (`ClueText`). The newspaper uses `{1}`…`{4}`
for the digits, `{1:worker|workers}` for agreement and `{4:ord}` for "2nd"; the valve notes use
`{valve:N}` and `{side:N}`, the Clue Name and Clue Side of the valve that must end at position N:
the centre note names the untouched one (0) by where it is ("NEVER touch the valve on the left"),
the left note the one pointing at the feet (2) by its colour. The right note ("Turn it 2 or 3
times") names none, as it always did: the three turns are left to deduction. An unknown placeholder is left
visible on purpose. In the editor and development builds each asset logs its run's answer the first
time it is asked (`this run's code is …`).

**SP2 box area (WIR-064).** A `LimitColliderForBoxes` (`BoxLimitArea`) under `---- PUZZLES ----`
holds the push boxes inside the SP2 room: its floor plan is the room's inner wall faces (x −11.9 to
21.9, z 17.1 to 38.9, measured 26/10), so a box stops at a doorway like at a wall. 3.5 m tall from
y −0.5, which keeps it off the floor above. Resize it if the room's walls move.

**SP2 box symbols.** `BoxSymbolSignalLoss`, on each push box, covers the basket symbol on the box's
top face with a plain black disc (a runtime copy of the symbol's material, so it lights like the
symbol and gives nothing away). The symbol is readable when **the symbol is inside a lit
`BoxSymbolRevealLight`**, from wherever the player looks, above included. Looking down on it from
above without a lamp also reveals it only when `SO_PushableBoxConfig.revealSymbolFromAbove` is on
(off since 2026-10-19, Iñaki's call; the old rule, kept one tick away): then the plain symbol shows
at once, and each rule has its own hysteresis. Under a lamp it fades in from the black over
`revealSeconds` (1.5 s, a linear lerp) and fades back out to black in the same time when the box
leaves the light or the lamp goes off; the fade runs on scaled time, so the pause holds it. A
reveal lamp's area is its real `Light` (position, direction, Spot Angle, Range), narrowed by
`edgeReach` and `rangeReach`, and it reveals only while that Light is on. The Scene view always
draws the cone and the pool where the beam lands. While a reveal lamp lights it the symbol also
glows in its own colours (`revealGlow`, a runtime material copy, faded with the symbol): the lamp is
a violet blacklight, and under violet the red and yellow badges would otherwise go nearly black. The
look from above is unchanged. While hidden or fading the Plane carries a fully transparent decoy in
slot 0, the disc in slot 1 and, under the lamp, the symbol in slot 2: `ItemProximityHighlight` pins
`_EmissionColor` on slot 0 of every renderer under the box (from Awake, and it goes light grey while
the box is targeted or pushed), which would turn the disc white in the player's hands and overwrite
the glow. The decoy takes that block where it shows nothing.

The fuse box (`Prefabs/Puzzle1/Sockets/CajaFusible.prefab`, a `Socket.prefab` variant) shuts itself when
the fuse goes in: `FuseBoxCloseSequence` (`Scripts/Puzzles/`, UniTask, one job) listens to
`SocketInteractable.Inserted`, lifts the lever (`Cube.004`, -45 degrees around the box's Z, 0.45 s) and then
swings the door (`Puerta`, -127.15 degrees around its Y hinge, 0.8 s) closed, 1.8 s in all;
`InsertedStateSynced` snaps to the same pose after a load. Both parts stay authored in the prefab in their
BEFORE pose (door open, lever down) and the component stores only the turn, so moving either part in the
prefab moves the animation with it.

The SP2 lamps are not lit by the fuse. The fuse unlocks the SP1 panel, SP1 (`sp1_panel_electrico`)
powers the two `PoweredLightSwitch` levers (`ButtonLights.prefab`; each press plays the click plus `turnOnSoundId` = `sfx_warehouse_lights_on` when the lights come on and `turnOffSoundId` = `sfx_big_switch_lights_off` when they go off; the off clip, `Big switch sound effect.wav`, was trimmed on 17/10 to 0.5 s of silence before the sound, so the clunk lands half a second after the press. **On is a sequence**: with UniTask the lights come on one by one, nearest to the pressed lever first, each at one of the seven clicks of the warehouse sound (`turnOnTimes`: 0.69, 1.11, 1.80, 1.88, 2.48, 3.18, 3.25 s after the press, measured on the wav; both levers hold the same lights, so they share the run and the prompt hides until it ends). **Off is instant**: every light in the press; `turnOffDelay` (0) can push it to the clunk, 0.5 s), and a lever activates the
GameObjects in its `objects` list: the six catwalk lamps plus
`Prefabs/Light/Reflector Symbol Reveal.prefab`, the reveal lamp over the lower floor. Both levers
must hold the same list — a lamp missing from one is simply not toggled by it, with no error.

That reveal lamp is the one lamp whose `LightZone` **closes** the view instead of opening it: it
pushes `SO_VisionFog_UVPool` (vision 1 → 2.4 m), and its `FogLightBypass` keeps the pool itself
clear, so standing in the light the player sees the pool and darkness around it. The preset, the
bypass and the trigger are sized to the pool by hand on the prefab's `Lamp` child; a lamp moved to
another height needs the three re-fitted. See `docs/Materials-System.md` §6.4.1.

### Modules (the device timers)

The run's clock. `ModuleManager` (`_Project/Scripts/Player/Modules/`) owns one `ModuleRuntime` per
`ModuleData` in `SO_ModulesConfig`, in order, and enforces two rules: **one module Active at a
time**, and **module N cannot start until N−1 is Resolved**.

The loop is fully wired end to end:

```
ZoneTrigger (player walks into a zone)  -> ModuleManager.ActivateModule(data)   [timer starts]
  or PuzzleCompletionAftermath.Settled  -> ActivateModule (first start puzzle)  [timer starts]
PuzzleStateManager.OnPuzzleCompleted    -> ResolveModule(matching module)       [timer stops]
timer hits zero                         -> ModuleEvents.OnExploded              [penalty is permanent]
```

`ModuleData` › *Start Mode* picks what starts the timer. `ZoneTrigger` (the default) is the zone, as
every module worked until 19/10. `FirstPuzzle` ignores the ZoneTrigger: the first of *Started By
Puzzle Ids* to be solved starts it, on `Settled` (after its reward box's shot); with the list empty
it falls back to the zone. M1 is on `FirstPuzzle` with the three Zona 1 sub-puzzles, so the first one
is played off the clock (designer request, 19/10). `ZoneTriggerM1` stays in the scene on purpose:
switching M1 back to `ZoneTrigger` restores the old behaviour with no scene change. The session time
(the result screen's) still counts from the start: it ticks while the first module waits on its
puzzle.

`ModuleData` is the designer asset and the manager **never writes to it** — live values are in the
POCO `ModuleRuntime`, so a run cannot leave dirty state in a `.asset`. Timers tick on
`Time.unscaledDeltaTime` on purpose: the inventory sets `timeScale = 0`, and a timer you can stop
by opening a menu is not a timer. `PauseManager` pauses them explicitly instead, through
`PauseTicking`/`ResumeTicking` (ref-counted). A capture, the escape sequence and the note reader in
reading mode (the sheet a pickup opens by itself) each hold a request of their own: `timeScale = 0`
alone leaves the countdown running, and beeping, behind them.

Penalties are routed by `PenaltyType` into `PlayerStateManager.ApplyPenalty` and are **permanent
for the rest of the run by design** — there is no method to clear them:

| Penalty | Effect | Read by |
|---|---|---|
| `Legs` (M1) | `MoveSpeedPenaltyFactor` drops to `CojeraMultiplier` | `EffectiveMoveSpeed` |
| `Chest` (M2) | `SprintPenaltyFactor` drops by `SprintReduction` | `PlayerMovingState` sprint |
| `Head` (M3) | `IsBlindnessActive` | `BlindnessOverlayView`, which subscribes to `OnExploded` itself |

The movement states feed the Animator the **pre-penalty** speed so a limping player still plays the
run blend; only the physical velocity is scaled.

**Time jumps.** Besides the countdown, the active timer only moves through two calls, both no-ops
with no module running: `ApplyTimePenalty(seconds)` (clamped at 0 — the tick explodes it on the next
unpaused frame) and `ApplyTimeBonus(seconds)` (capped at `TimerDuration`, so it can never revive an
exploded module). Both raise `ModuleEvents.OnTimeAdjusted(module, delta)` with the delta actually
applied — it also fires while the timer is paused, where no tick would follow to show it.

**The Architect's console (since 18/12).** Besides his voice, the Architect writes short comments
for nobody, on his own, in a console window over the taskbar's CONSOLE button
(`ConsoleCommentDirector` + `ConsolePopupView`, `docs/UI-System.md` §7.8). To add or change what he
writes, edit `ScriptableObjects/Architect/SO_ConsoleCommentBank.asset`: pick the trigger and type the
comment as plain text; the console adds the time, the prompt and the wrapping, and warns in the
Inspector when a comment would take more than three lines.

**On screen (since 18/12).** Outside the inventory the countdown lives on **DEVICE.EXE**, a button of
the Architect's taskbar at the bottom of the HUD (`HUDCanvas` › `Taskbar`, `docs/UI-System.md` §7.8):
`--:--` until a module starts, `M1 14:35` while it runs, `M1 DISARMED` / `M1 FAILED` after, amber and
red with the feed readout's stages and blink. A module's start still plays on the camera feed (banner,
count-up in the middle); the line then travels into the button, the feed raises
`PlayerCameraFeed.OnReadoutDocked` and empties its line, so the time is never on screen twice. A start
with the inventory open waits for it to close. Before the taskbar (and in a scene without it) the
countdown was read off the player's camera feed
(`PlayerCameraFeed`, burnt into the picture bottom left): `00:00` until a module starts; its start
types the line in at 00:00, counts the time up to the module's and hands over to the countdown
(`M1:IN PROGRESS  14:35`), once per module. With none running it keeps the last one that ran
(`DISARMED` / `FAILED`). Its time turns amber with a quarter of the module's time left, red with a
tenth, and blinks red in the last 30 s (`FAILED` stays red). The old top-left Win95
window (`ModuleTimerHUDView`) was removed on 2026-09-26 at the designer's request; see
`docs/Materials-System.md` §7.3. `ModuleTimerBeeper` stays in `HUDCanvas.prefab` (object
`ModuleTimerBeeper`): it beeps from the start of the module, slow at first and quicker at every stage
(`BeepCadence`, `Scripts/Utils`, pure and tested): every 10 s from the start to the readout's amber (it was 30 s → 10 s until 26/10),
10 s → 5 s at its red, then 5 s → 0.5 s exponentially up to the last 10 s, which hold 0.5 s with
`sfx_modulo_tick_urgente` (the rest use `sfx_modulo_tick_normal`). Amber and red come from
`SO_PlayerCameraFeed` (`WarningSecondsLeft` / `CriticalSecondsLeft`, shared with `ModuleTimerStage`), so
colour and beep change pace together. It runs off `OnTimerTick`, so it goes quiet by itself whenever the
timer is paused.

### Capture, checkpoints and session reset

A capture is a **cost, not a Game Over**. The chain is deliberately one-directional so no system
reaches into another:

```
NemesisCatchState -> PlayerStateManager.OnCaptured() -> PlayerEvents.OnPlayerCaptured
                 -> CheckpointManager (subscribed)   -> respawn + PuzzleStateManager.RestoreCheckpointSnapshot
                                                     -> ModuleManager.ApplyTimePenalty
                 -> CheckpointManager.OnRespawned    -> NemesisStateManager (subscribed)
                 -> CaptureDefeatFallback            -> defeat, only if the scene has no CheckpointManager
```

**What the rollback never undoes** (2026-12-25): inserted sockets are a union — a core you put in
stays in, because inserting consumed it from the inventory and the inventory is not rolled back — and
a hub puzzle that is completed now stays completed. Everything else (doors, valves, container slots,
other puzzles) goes back to the checkpoint's snapshot. `RestoreSnapshot` (exact) is only for loading a
save, where the inventory comes from the same file. Both raise `PuzzleStateManager.OnProgressRestored`,
which sockets use to resync their visual and re-check their hub.

**The player lock has owners.** `PlayerStateManager.IsDisabled = true/false` is the shared lock (capture,
checkpoint respawn, escape, Architect wake-up). Anything that must stay locked across a respawn uses
`SetLock(this, …)` / `DisableKeepingCrouch(this)` instead — the module explosion and the reward box
shot do — so the respawn's `IsDisabled = false` no longer frees a player they are holding.

**A capture costs one minute of module time** (design decision, 2026-11-26; it was 0 before):
`SO_PlayerMovement.captureModuleTimePenalty` is 60, and `CheckpointManager.ApplyCaptureCost` takes it
off the running module at the respawn. The timer is still frozen from the grab until the player is
back on their feet (`PlayerStateManager.captureTimerPaused`), so the minute is the whole cost — the
cinematic and the black cover don't eat extra time. With less than a minute left the timer clamps at
0 and the module explodes on the first unpaused frame. 0 turns the cost off without code changes.

The Nemesis never calls into save or UI; it only raises and only listens. `Checkpoint` activates by
physical trigger, by puzzle id, or either, once only — and **snapshots puzzle progress at
activation, not at capture**, because the point of the rollback is to undo whatever you did after
the last safe moment.

`GameSession.BeginNewSession()` is the New Game / Retry reset, called from `MainMenuController` and
`ResultScreenController`. Persistent managers implement `ISessionResettable` and register in
`Awake`; statics subscribe to `GameSession.OnNewSessionStarting`. **Adding a new stateful manager
means implementing that interface — not editing the menu controllers.**

#### The grab (the capture's cinematic)

The capture is seen before it is covered. `E_KillPlayer` (the Nemesis's `Catch` animator state) and
`Grabbed` (the player's) are **one animation in two halves**: animated with the player 1.69 m in
front of the Nemesis, facing it, both clips starting on the same frame. Three pieces on the Player
prefab's root make a real capture match that, all reading `SO_CaptureGrabConfig`
(`ScriptableObjects/Player/`):

- **`CaptureGrabStaging`** closes the gap between where a capture happens (anywhere inside
  `CatchMaxReach`, 1 m, facing wherever the player was running) and where the pair was animated. Over
  `AlignSeconds`, before the hands close at 0.63 s: the Nemesis backs off along the line between the
  two as far as its NavMesh has room, the player is moved for whatever it could not give (over the
  NavMesh too, so nobody ends up in a wall or off a ledge), and the player's **model** turns to face
  it. It crossfades the player into `Grabbed` on the frame the Nemesis's Animator goes into `Catch`
  (0.15 s, the same as that controller's Any State → Catch), which is what keeps the two clips in
  step. Distances are measured from the Nemesis's **animated model**, not its root: a scene that
  offsets the model under the root (the test bed did, by 1.31 m, until 03/10) would otherwise leave
  the hands that far short.
  **29/11 (Iñaki: "the Nemesis's grab of the player feels rough").** The capture fires inside 1 m
  with the Nemesis braking at 0.6 m (`PursuitStoppingDistance`), so every grab slid the bodies 0.7 to
  1.1 m apart in 0.35 s, and the Nemesis snapped round in one frame. Now:
  - **A band instead of one distance.** Between `minPairDistance` (**1.2 m**) and `pairDistance`
    (1.69) nobody moves; closer is spaced only up to 1.2 (typically 0.2–0.6 m), further makes the
    Nemesis step in as before.
  - **The wrists find the player** (`CaptureGrabStaging.AimGrip`, every `LastUpdate` of the grab,
    after the arm wall guard has given the arms back): each wrist keeps `E_KillPlayer`'s own path,
    moved by how far the player stands from the spot the clip assumes (Pair Distance ahead on the
    same floor; height followed ±0.5 m, the shift capped at `maxGripShift`), bent with
    `NemesisArmWallGuard.TryReachWrist` (the hinge-aware solve), blended in over `gripAimSeconds`
    (0.45, before the 0.63 s close). Relative, not pinned to the player's bones, so the reach, the
    close and the lift stay the clip's.
  - **The Nemesis turns over `alignSeconds` too**: its rotation is read in the `OnPlayerCaptured`
    event (before `NemesisCatchState.FaceEachOther` snaps it), put back on the first LastUpdate and
    slerped like the player's model.
  - `CaptureGrabCamera` scores the wrists at `playerAt − axis · gripStandoff` (the same point as
    before at Pair Distance).
  Measured on the Nemesis prefab (E_Walk hinge learned, E_KillPlayer sampled at 0.63 / 0.9 / 1.4 s):
  the wrists land on their target (0 cm). The elbows bend 75–125° at 1.69 m, 0.6–0.9 m ahead of the
  pivot; at 1.3 m 25–30° more, still ahead; at 1.0 m they reach the body's line and closer they fold
  behind it, which is why the band stops at 1.2. Shortening the slide further means catching from
  further away (`CatchMaxReach` and the pursuit stop): a design call, left alone. **Not seen in Play.**
- **`CaptureGrabCamera`** is the shot: a `CinemachineCamera` spawned on the output camera's pose
  (priority 500; the escape's shots and the defeat camera sit at 1000) that orbits to a spot **chosen
  by what it sees**. Every candidate — five angles round the pair on both sides, four distances,
  three heights — is scored on five points of the grab (the Nemesis's two wrists, the player's head
  and chest, the Nemesis's head): no level geometry between the point and the camera, and the other
  body not in the way. Sight lines are cast from the grab outwards (a collider is not hit from
  within, so cast from a camera inside a wall they all come back clear), against the gameplay rig's
  own `CinemachineDeoccluder` mask plus the doors' layer. It holds `SO_CaptureGrabConfig.FogPreset`
  on the vision fog's stack while it is up, only where that opens the view.
- **`PlayerEvents.CaptureShotSeconds`** is how long the grab stays on screen. A standing value that
  `CaptureGrabCamera` holds while enabled, not something written at the grab, so every listener of
  `OnPlayerCaptured` reads the same number whatever order the event reaches them in.
  `CaptureFadeView`, `CheckpointManager` and `EscapeChaseRestart` each wait it out **before** their
  own delay, which keeps the gaps between them as tuned (the cover is closed 0.9 s before the
  respawn). With no camera in the scene it is 0 and the capture is covered at once, as before. With
  a shot, `CaptureFadeView` drops the chase and proximity vignettes at the grab instead of at black.
- **`CaptureCanvasGate`** (on `CrosshairCanvas`, in the `LevelUI` scene) takes the crosshair off the
  screen for the whole capture — `IsRecoveringFromCapture`: the grab, the shot, the black cover, the
  respawn and the stand-up. That canvas sorts at 1000, above the HUD's, so the dot sat in the middle
  of the shot and on top of the black. It switches the **Canvas** off rather than fading the
  `CanvasGroup`: that alpha belongs to the object's `ModalVisibilityGate`, and two writers of one
  alpha flicker. Polled off `PlayerRegistry`, like `SafeZoneAlert`: there is an event for the grab
  and none for control coming back.

`Tools > Player > Setup Capture Grab` builds all of it and is safe to re-run: it writes
`Grabbed (Player Rig).anim` from the `E_Grabbed` take of `Player.fbx`, adds the `Grabbed` state to
`PlayerController` (no transitions out), measures the pair off the two clips — **the distance is
the reach of the Nemesis's wrists in the hold pose at the prefab's scale, plus `GripStandoff`** — and
puts the two components on the prefab. Run it again after changing the Nemesis's scale or either clip.

**Never put the raw `E_Grabbed` take in `PlayerController`.** Its root node carries the placement
it was animated at (1.69 m forward, turned round, rising 25 cm), and a clip with root-path curves
anywhere in a controller makes the Animator own the model root's transform in *every* state: the
moving states' `PlayerBody.forward = …` is overwritten each frame and the player stops turning.
Measured: model yaw set to 90, one Animator update later it reads 0 with the raw take in an unused
state, 90 with the rebuilt clip. The rebuilt clip drops the root curves and folds the rise into the
Hips, the same rule `PlayerStandUpSetup` applies.

`NemesisCatchState` does its own half only: it stops the agent, turns both to face (the player's
**model**, not its root — the root never rotates in play, so turning it added the two headings) and
sets the Grabbing gait from `Capture()` and nowhere earlier. The pull-out of a hidden player stands
in the Idle gait for that reason: started there, the clip ran `HiddenPullOutTime` ahead of the
player's.

#### A capture while carrying a reward restarts its puzzle (`PuzzleCaptureRestart`, 26/11/2026)

If the player is caught with a puzzle's **reward in the inventory** (not yet installed in the hub; one
still in its box, installed, or on the floor does not count) the capture takes the item and the puzzle
starts over. `CheckpointManager` raises `OnPuzzleProgressRestored` right after the snapshot rollback
and the teleport, before `OnRespawned`; `PuzzleCaptureRestart` (`Scripts/Puzzles/`, static, installed at
load, nothing to place in a scene) listens, finds the carried rewards and, per puzzle, runs
`IPuzzleRestartable.ResetState` (the manager's progress: "solved", valve and switch positions, box
slots) and `ResetObjects` (the world), discards the item, and raises `Restarted(puzzleId)` and then
`CaptureRestartedPuzzles(count)`. It has to run before `ContainerPuzzleController.HandleRespawned`,
which would otherwise find the boxes still in their baskets and solve the puzzle a second time.

- Implemented by the six puzzles with a reward: `SequencePanelInteractable` (Zona 1 panel and the
  Zona 2 keypad), `ContainerPuzzleController` (`PushableBox.RestartAtStartingPlace`: unlocked and back
  where it stood at Awake; `BasketTrigger.ForgetOccupant`), `ValvePuzzleController`
  (`ValveInteractable.SnapToStoredPosition`), `LeverPanelController`, `SwitchPanelController`. Each
  registers in OnEnable.
- Listeners of `Restarted`: `PuzzleRewardBox` (locked and red again, locks back on their hasps
  through `RewardBoxRig.Close`, holds the next solve for its opening; `Close` samples frame 0 of the
  `Open` clips first, because the `Closed` states have no clip and write nothing) and `PuzzleGate` (shut again,
  silently: the keypad's `AccessDoor`, the Zona 1 gates the first panel opens).
- **The checkpoint's snapshot still says "solved"**, so `PuzzleCaptureRestart` keeps `Pending` (restarted,
  not solved again) and re-runs `ResetState` after every later rollback until `OnPuzzleCompleted`
  clears it. The snapshot is not edited.
- **What is final (Iñaki, 26/11)**: a piece installed in the hub is consumed (every hub socket has
  `consumeItem`), so it is never carried and its puzzle stays solved, the hub's lights being the sign.
  And once a module is Resolved, none of the sub-puzzles that start it can restart
  (`PuzzleCaptureRestart.ModuleIsDone`): the earlier module is behind the player and never asks them to
  repeat what they finished.
- **Taken back with the puzzle**: the power SP1 switched on (`PoweredLightSwitch` listens to `Restarted`:
  the levers are dead again and the lamps go out until SP1 is solved anew).
- **Not undone**: the Nemesis route and wake-up, the module clock and the checkpoint the puzzle
  activated. Those latch, so solving the puzzle again does not repeat them. The Director's puzzle
  triggers (pressure, staged entrance) do **not** latch: solving it again applies its pressure again.
- **The Architect says so**: `ArchitectLineID.PuzzleReset` (Mandatory, two text variants, no clips yet:
  the entries are `{fileID: 0}`), played when `CaptureFadeView.OnCaptureRevealed` fires after a capture
  that restarted something, so it is read, not heard behind the black. Independent of the 1-in-N rule of
  `Captured`; it queues behind it if that one is still speaking.
- Not played yet; checked only that it compiles.

#### Zona 1 → Zona 2 (`Zone2EntryTeleport`)

Zona 1 ends at the level's `WinTrigger`, past the gate: `GameResultManager.ReportWin` hands the win
to `EscapeSequenceDirector` (the `IWinPresenter` during the chase), which plays the gate shot (the
Nemesis's strike on the fallen gate lands with Zona 2's blow sound, `sfx_porton_golpe_metalico`, and a
shake: `SO_EscapeSequenceConfig.endingStrikeClip/ImpactDelay/Volume`) and
then calls the commit — the Win screen, game frozen. **`Zone2EntryTeleport`** (`Scripts/Escape/`, on
`Zona_2_Spawnpoint`) turns that into a handover: while it is enabled with `continueAfterEscape` on,
it sits in the static slot `EscapeSequenceDirector.ContinuePastEnding`, and the director, instead of
committing, runs `HandOverPastEnding` — shots released, shot fog and fog centre popped, HUD back,
player released, module clock resumed, sirens / alarm / escape fog ended, presenter unregistered,
proximity zeroed, `GameResultManager.ResetSession()` (the win was flagged and never raised, so
without it a later loss or game over would be swallowed) — and then calls it. Empty slot = the Win
screen exactly as before.

**Which of the two happens is decided in `ScriptableObjects/Escape/SO_EscapeEndingConfig`**, read by
the director when the last shot ends: `Outcome` = To Be Continued (the Win screen, whatever the slot
says; shipped from 30/10 to 08/11) or Continue To Zone 2 (the handover above; **the shipping setting
since 08/11**). Zona 2's end is `WinTrigger Zona 2` (15/11, see *Zona 2's exit A* under Current
state), which puts up that same "to be continued" screen.
`WinView` takes the screen's title from the same asset. F6 still teleports in either case.

`TeleportNow()` is the one path, shared with the **F6** key of `DevLevelKeys`: `PlayerStateManager.TeleportTo`
(the checkpoint respawn's own call) to the target, yaw only, then the look camera behind the player
at the rig's `VerticalAxis.Center` with `PreviousStateIsValid = false`. It refuses while the player
is in a hiding spot or being captured. It **activates the arrival checkpoint itself**: the one in its
`arrivalCheckpoint` field, or else the checkpoint whose trigger bounds contain the target + 0.9 m (a
warning if there is none). It does not wake or move the Nemesis, which the ending
leaves parked against the gate under `NemesisCinematicActor`, its FSM off. On the escape's end, a
teleport that fails logs an error and commits straight to the win screen.
leaves parked against the gate under `NemesisCinematicActor`, its FSM off.

**Zona 2's respawn is the ventilation hub (09/11/2026).** Under `---- GAMEPLAY ---- / ---- CHECKPOINTS ----`:
`Checkpoint Llegada Zona 2` (Physical Trigger, a 4 × 2.5 × 4 m box around `Zona_2_Spawnpoint`, so both
the escape's handover and F6 activate it on arrival) and `Checkpoint Zona 2` (its old trigger inside
the hub) both respawn at `Respawn Hub Zona 2` — (190.3, −21.08, 28.0), on the hub's floor inside the
Not Walkable `Safe Area Zona 2`, facing the panel. **Each hub sub-puzzle saves (15/11):**
`Checkpoint Zona 2 SP1 / SP2 / SP3` (same folder, Puzzle Completed mode, no collider) activate on
`p2_sp1_calderas`, `p2_sp2_switches` and `p2_sp3_mechanism` and respawn at that same point, like
Zona 1's `Checkpoint Puzzle N`. Before them the only Zona 2 checkpoints were the two physical ones,
whose snapshot is taken before any puzzle, so a capture rolled every solved sub-puzzle back and the
hub monitor went red again (seen in Play: levers solved, captured, `NemesisEscalation` back to one
completed puzzle). `p2_sp3_access_code` has none: a capture after the keypad still closes
`AccessDoor` again. Nothing locked stands between the entry and the hub,
so respawning there skips nothing. Measured in Play: F6, a capture in SUB_02, back on that point; the
Nemesis is put back at a Zona 2 spawn point. Before this, a capture after F6 sent the player to Zona 1.

#### The Nemesis's entrance in Zona 2 (`NemesisGateEntrance`, 26/11/2026, HacknPlan #890)

On the playday nobody noticed the Nemesis had come out: it woke in silence, out of sight. Now the
**first time the player takes an item out of one of Zona 2's three reward boxes** (Válvula de
calderas, Placa de relés, Bomba centrífuga — `NemesisZoneWake.wakeItems`, on
`InventoryEvents.OnItemAdded`) a ~10 s cinematic plays on a security camera (`Cam_5_Porton`, the
escape's `SecurityCameraFeed` look, "CAM 05 // ACCESS"): three blows on `Porton Zona 2` from behind,
each denting the leaf more; the last bursts it into pieces of torn sheet that fly into the vestibule,
with dust; the Nemesis is seen standing in the stretch of Zona 1's corridor behind it, where the
escape left it; its eyes light up and it walks out over the scraps and past the camera. Then the
player gets control back and `NemesisZoneWake` moves the Nemesis, unseen, to the safest Zona 2 spawn
point (the vestibule's NavMesh stops halfway down its stairs, ~(197, −12.4, 26), and does not reach
the zone's floors: left there it would patrol nothing). `wakePuzzleIds` is now only the load
catch-up. Skippable with F (the end state at once); with no free screen within 10 s it skips itself.

Everything hangs off `---- GAMEPLAY ---- / Nemesis Zona 2 / Entrada Porton`, tuned in
`ScriptableObjects/Nemesis/SO_NemesisGateEntranceConfig` (blows, timings, clips, flare) and
`SO_VisionFog_NemesisGateShot` (the shot's fog). Single-purpose pieces:
- **`GateKnockOff`** (`Scripts/Puzzles/`) moves the leaf: `Shudder` per blow, `KnockOff(impactPoint)`
  bursts it (this frame: the moment for the dust/sound/shake). Turns on `Bloqueador Abertura`: there
  is no level behind the gate for the player.
- **The leaf bursts into pieces with live physics** (14/12/2026; until then a fall baked once in the
  editor, `GateFallBaker` + `SO_GateFallTrack`, both deleted: it landed too hard and went through
  whatever had no collider when it was baked). The dented mesh (already subdivided by `MeshDent`) is
  cut at run time: its triangles are shared out among `pieceCount` (12) cells round seeded points on
  the leaf's plane, half of them within `clusterRadius` of the last hit point, so the pieces are
  smaller there and their edges ragged; the cut sides are open. Each piece: own mesh (turned like the
  leaf, unscaled), the leaf's materials, a convex `MeshCollider` of its own hull **shrunk 10 cm** at
  each edge on the plane (the leaf is 3 cm into each side wall and 9 cm into the ceiling), a
  `Rigidbody` (continuous, interpolated), layer `Ignore Raycast`. Launched away from a point
  `burstDepth` (1.2 m) behind the leaf at the blow, 11 m/s next to it down to 6.5 m/s far off, the
  downward part mostly taken off, with lift and spin (`LaunchVelocity`). 12 pieces + 3 shards. Measured
  14/12 in an edit-mode run (Zona1 additive, `Physics.Simulate` in Script mode, renders from
  `Cam_5_Porton`): straight out at 2.5–6 m/s the big pieces fell 1–2 m from the gate in a pile; now
  they land 0.5–9 m out, spread over the vestibule. The first `blastCount` (3) cells are
  shards cut within `blastRadius` (0.4 m) of the blow and shot at `blastSpeed` (16 m/s) in a 30°
  cone (`ShardVelocity`; 14/12, Iñaki wanted pieces to fly off from the blow). Pieces that start
  inside one another ignore each other only until `ComputePenetration` says they are apart (ignored
  for good they flew through one another); the blocker and whatever else they overlap when they
  appear, for good.
  Asleep or after 6 s each goes kinematic with no collider: the scraps trip nobody. A skip before the
  last blow bursts it anyway (off screen). Mesh not readable → the leaf flies out whole.
- **The burst's frame is kept light** (14/12, Iñaki saw the editor's FPS drop on it; measured with a
  copy of the leaf in edit mode: 85–120 ms → ~12, ~30 the first time). `NemesisGateEntrance.Start`
  does, behind the loading screen, the leaf's subdivision (`MeshDent.Prepare`, ~25 ms), the cut
  (`GateKnockOff.PrepareBurst`: which cell each triangle goes to, by vertex index, so the dents
  after it do not change it, ~9 ms) and `LoadAudioData` of both clips (Decompress On Load with
  Preload off: they decoded on the frame they first played). On the burst only positions are read
  off the dented leaf; normals and tangents are **copied** from it, not recalculated; each hull is
  cooked off ~40 extreme points (`HullPoints`), not ~1 000 vertices; and **the `MeshCollider` goes on
  before the `MeshFilter`**: added next to one it takes that mesh and cooks it, and again as convex
  when made convex (~2 ms a piece, 35 ms of the frame, on a mesh thrown away a line later).
- **The vestibule was cleared for it** (26/11/2026, for the old whole-leaf fall): the leaf, flat, covers 2.65 of the vestibule's
  3.5 m for 3.6 m from the gate, so the cabinet `Building_13` and the rusty pipe `Pipes_out_2 (2)` moved
  +2.35 m along it, the `Rock` +2.33 m to the far end, the leaning `MetalSheet` shortened to 55 % beside
  it, `Pipes_vertical_long` +0.12 m and `(1)` +0.42 m into the right wall. **Same offsets on their
  copies in Zona 1's `VESTIBULO_DESCENSO/PROPS (copia de ACCESO Zona 2)`**, so the two vestibules still
  match. The NavMesh was not rebaked (their old holes stay carved, the new spots are not).
- **`MeshDent`** (`Scripts/VFX/`, on `Porton Zona 2/Door`, the instance's one override) dents a
  runtime copy of the mesh. The garage-door mesh has 146 vertices, all on the slat edges: it is
  subdivided to ≤0.2 m edges (17 486 vertices) the first time, or a dent in the middle moves nothing.
  **`Garage Doors.fbx` has Read/Write on for this** (a build cannot read vertices without it). The
  dents bulge outward; the pieces are cut from the dented copy.
  Blow sound: `Audio/SFX/Puzzles/sfx_porton_golpe_metalico`.
- **`NemesisGateEntrance`** (`Scripts/Nemesis/`) is the conductor. Screen taken and given back with
  `RewardBoxCinematic` (new `Begin(shot, lookAt, skippable, prompt)` overload). The Nemesis is its own
  `NemesisCinematicActor`; behind the gate there is no NavMesh, so its agent is **switched off** and
  the body walked by hand to `NemesisMark_Abertura` (2.2 m/s), then back on the NavMesh (the legs
  follow the displacement, `TickLocomotionRate`) and on at the actor's `walkSpeed` (2.4 m/s, set on
  this actor only). It is never put in front of the gate before the leaf bursts: the leaf stands
  there. `NemesisArmWallGuard` is **switched off** (not suppressed: an added `NemesisPeekRig` lifts
  the suppression every frame) while the entrance has the Nemesis, and put back on release: folding
  the arm at the frame and the opening read as the hand twitching mid-shot (14/12/2026). `Luz Nemesis` (Light + `FogLightBypass`, the escape gate
  lamp's recipe) lights the gate during the blows and rides on the Nemesis after.
- `Pasillo Zona 1 (copia…)` is decoration copied from behind the escape gate (same place relative to
  its `V_Puzzle1Gate`) plus a cube shell (floor, ceiling, walls) in that corridor's materials. Not in
  the NavMesh bake.

### Inventory

Spec: *Inventory System v2.0*. **The inventory is unlimited** — no slots, no capacity counter, no
weight. **Items cannot be discarded** (no discard dialog; `InventoryManager.DiscardItem` is still
there but has no callers), which is why a key can lock the only way back and never strand the
player. Anything that reintroduces a cap contradicts the design, which puts the pressure on the
module timers and the Nemesis instead.

`InventoryManager` (`_Project/Scripts/Managers/`) is the model: a flat `List<SO_InventoryItem>` with
`AddItem` / `DiscardItem` / `ConsumeItem`, each raising an `InventoryEvents` static event, plus the
queries `HasItem`, `GetItemsByCategory` and `HasMetallicItem`, and the save hooks `GetItemIDs` /
`RestoreFromIDs`. It is an `ISessionResettable`, so New Game / Retry empties it and re-seeds
`initialItems` — that list is a testing convenience and ships empty.

`SO_InventoryItem` carries `ItemID`, `ItemName`, `Category`, `ItemDescription`, `IsMetallic`,
`IsConsumable`, `ConsumeDescription`, `IsUnique`, `ContentType` (`None` / `Text` / `Audio`),
`TextContent`, `AudioClip` and `TargetID`. **`ItemID` is the save contract.** `TargetID` has no
reader anywhere — world interactables reference the item *asset*, not its id — so leave it empty
rather than authoring a second, unenforced wiring scheme.

**Items are used in the world, never from inside the inventory.** There is no "[E] use / insert"
action on the list, and the spec's bottom hint implies one that does not exist. The key and
component loop of spec §9–§10 lives on the interactables: `DoorInteractable` requires
`SO_DoorData.RequiredKey` and consumes it on the first unlock when `ConsumeKey` is set (re-opening
never re-checks); `SocketInteractable` requires `SO_SocketData.RequiredItem` and records the insert
in `PuzzleStateManager`. Both surface "You need X" through `GetInfoText()`.

The UI (`_Project/Scripts/UI/Inventory/`, controller `InventoryManagerUI`) is a modal on `Tab` and
therefore goes through `UIStateManager` — which is what sets `timeScale = 0`, which is why the
module timers are unscaled. The layout is the spec's: topbar, device HUD, grouped list, detail
panel, discard footer.

- **LEDGER.EXE (18–19/12/2026).** The list is the Architect's ledger, not a bag: every discovered
  zone with **everything placed in it**, picked up or not. `LedgerListView` (was `InventoryView`,
  same GUID) rebuilds it on every refresh from `LedgerModel.BuildZones(InventoryManager.ZoneCatalog)`
  laid out by `LedgerLayout` (pure, `WIRED.Utils`, tested):
  - a `Zone Divider` per zone (`ZONE_02 - THE BASEMENT ..... 03/07`; from the second zone on,
    clicking it folds the zone, `[-]`/`[+]`), a `GroupLabelView` per non-empty category in the order
    KEYS, COMPONENTS, ESSENTIAL (`Special`), NOTES, items alphabetical (ties by ID), numbered from 1
    in each zone;
  - a carried item is an `ItemSlotView` (selectable, opens its detail) showing `RETRIEVED 02:14`, or
    an amber `NEW` until selected; anything else is a non-selectable `Ledger Row`: `AWAITING --:--`
    (muted), or `RETRIEVED` (used up — the ledger counts what was found, not what is carried).
    The time is the taskbar clock (`TaskbarClock.NowSeconds`) of the **first** pickup.
  - When it opens, what changed since the last open sweeps once in red (`LedgerRowSweep`,
    `LedgerListView.PlayUpdateSweep`): a new zone's whole block, items retrieved, rewards a capture
    took back (`PuzzleCaptureRestart.RewardLost` puts them back to AWAITING).
  - Footer `NN OBJECTS | NN RETRIEVED | SYNCED` and the Architect's last two console lines
    (`ConsoleLog`).
  - **Opens out of its taskbar button (19/12):** `LAYOUT`'s `InventoryTabPanelAnimator` has
    `opensFromTaskbar` on: the whole window, content and all, scales up on both axes (0.22 s
    easeOutCubic, unscaled) with the point of its bottom edge right above the LEDGER.EXE button
    riding from the button (`LedgerWindowOrigin` on it -> `TaskbarDock.LedgerOrigin`) to its place,
    and shrinks back into the button on close (0.16 s). Worked out from that point, not the pivot, so
    the stretched rect is never re-pivoted. **Through screen coordinates**: the button is on the HUD's
    Overlay canvas, the inventory is drawn by `CanvasCRTPresenter`'s own camera at y -10000, so world
    positions do not line up between them. Off, the animator grows the panel as before (the doc panel
    still does). The empty-outline version (`WindowZoomOutline`) was dropped: it read as a tab.
    LEDGER.EXE's badge is a big `+`, no count. Taskbar buttons up are dark grey (`SurfaceButton`
    #3A3A3A, white text), pushed in `SurfacePanel`; DEVICE.EXE turns only its TIME TEXT amber / red
    (`TaskbarButtonView.SetValueColor`), blinking at the feed readout's pace.
  - **New zones fold the old ones (19/12):** when a zone appears (and on the first list of a level)
    every earlier zone folds, so the ledger does not grow level after level; a folded zone with an
    item that changed sweeps its divider. `LevelTransition` no longer empties the inventory either
    (`SO_LevelTransition.clearInventory` is gone).
  - **Zones:** `SO_ZoneDefinition` (`ScriptableObjects/Zones/`, id, name, order, placed items —
    pickups and puzzle rewards) listed in `SO_ZoneCatalog`, which `InventoryManager` (Data scene)
    holds. A new item must be added to its zone, or it shows under the last discovered zone with a
    warning. A zone is discovered by `ZoneEntryTrigger` (prefab `Prefabs/Levels/ZoneEntryTrigger`;
    Zona 1 on level start, Zona 2 a box over the whole zone) and by `Zone2EntryTeleport.destinationZone`.
    The first zone always shows.
  - **The inventory travels between zones** (decision 18/12): `SaveGame.ReachLevel` no longer empties
    it. The save (v2) keeps `carriedItems`, `discoveredZones` and `retrieved`; a load restores them
    (`InventoryManager.RestoreFromIDs` through the catalog) and a scene pickup whose item was retrieved
    before the save destroys itself (`LedgerModel.WasRetrievedBeforeLoad`): Zona 1 and 2 share a scene.
    The save also keeps the taskbar clock
    (`clockSeconds`): a loaded run carries on from it (`TaskbarClock.ResumeAt`), so ledger times never
    go backwards. The three valve notes now have their
    own IDs (`nota_valvulas_center/left/right`).
  - **Time passes inside (19/12):** `TaskbarClock` starts at 01:00 (`clockStart`, scaled `Time.time`)
    and a zone's first discovery moves it forward to `SO_ZoneDefinition.arrivalClock` if it is behind,
    never back (`TaskbarClock.AdvanceTo`, from `LedgerModel.Discover`, not from a save's `Restore`):
    Zona 1 `01:00`, Zona 2 `02:00`. Security cameras burn the same clock in Play. The module countdown
    (DEVICE.EXE) runs on unscaled time, so it keeps counting while the inventory pauses; the clock stops.
- Rows carry two marks, state in `InventoryManager` (`IsNew`/`IsRead`, session only, not saved):
  `NEW` from pickup until the item is selected, and a grey text and icon for a `Note` already read
  (a note is read by being selected; a Text note shows its doc on the spot). `InventoryManagerUI`
  sets both and calls `LedgerListView.RefreshMarks`. The grey text is a theme role
  (`ItemSlotView.readTextRole`, `TextMuted`) set through the row text's `UIThemeApplier`, not a color
  written to the text: the applier repaints on every `OnEnable` and the rows are pooled, so a direct
  color was lost the next time the inventory opened.
- `ItemDetailView` fills header, description and metadata, and drives the **doc panel**
  (`DocPanelView`) for `ContentType.Text` items. There is no open-doc button: selecting a Text item
  shows its text in the panel at once (selecting another Text item swaps it, scroll back to the top),
  and anything else, no selection or a closed inventory hides it. Its X clears the selection.
  A note is read **as a message, in the doc panel alone**: the panel fills the whole right column,
  the bottom-right pop-up stays folded, and the panel carries what the pop-up would have said —
  the filename-style title in its bar, the item name as subject and the description under it
  (`Mail Header`), then the body. Any other item folds the panel and unfolds the pop-up as before.
  The panel is painted in the pop-up's grey (`SurfacePanel` / `SurfaceTabs`), on purpose not in the
  red of `DocumentReaderController`'s sheet: the inventory is re-reading, not the first pickup.
- `ModuleHUDView` + `ModuleRowView` + `ActiveModuleTimerView` + `FailuresPipsView` are the device
  HUD of spec §3, inside the inventory: they subscribe to `ModuleEvents` and read `ModuleManager`
  (`GetActiveModule()`, `GetExplodedCount()`) rather than polling, and they keep counting with the
  inventory open because the timers tick on `Time.unscaledDeltaTime`. `ActiveModuleDisplay` drains
  the circle around the timer (`radialFill = TimerProgress`) off the same events; before, nothing
  called it and the circle sat full.

**TAB opens and closes it; ESC is the pause menu's.** `InventoryManagerUI` only *opens* on
`Player/Inventory` (Tab / Select). Closing is `UIStateManager`'s, like every other gameplay UI
(`CloseKey = Tab`): `RequestClose()` is `CloseInventory()`, the whole inventory in one press,
selection and doc panel included. ESC over the inventory opens the pause menu on top (08/11; before,
ESC unwound selection → inventory one layer per press). It also refuses to open while the player `IsDisabled`: opening a menu sets
`timeScale = 0`, which used to freeze the Nemesis mid-capture for as long as the player kept the
inventory up.

Two gaps against the spec, both intentional for now:

- **The audio player is off.** `ItemDetailView.enableAudioFeatures` ships `false`; the play/stop
  buttons, progress bar and `AudioSource` exist but are inert, and `CloseInventory`'s `StopAudio()`
  call is commented out. Turning it on means honouring spec §14: `ignoreListenerPause = true` (the
  `Awake` already sets it), progress advanced unscaled, and the clip stopped on close — a recording
  still playing over the gameplay scene is the failure mode, and restarting from the beginning on
  reselect is the specified behaviour, not a bug.
- **Two document paths exist and they are not interchangeable.** An item with `ContentType.Text`
  goes to the inventory, is put in front of the player on the spot by `DocumentReaderController`
  (reading mode: the game freezes, module timer included, until they dismiss the sheet), and can be
  re-read forever from
  the inventory's doc panel; a `NoteInteractable` opens the same reader with an `SO_DocumentData`,
  with the world still running, and never enters the inventory. Spec §11 wants the notes to be held
  items, which is the first path — and it is the only one any note in the project actually uses.
  Choose one per piece of paper — wiring both means the same note exists twice with two different
  texts to keep in sync.

**Category is data, not a switch.** `SO_ItemCategoryConfig` holds, per category, the UI colours,
the group label, the tag, the pickup sound (`[SoundId]`, used when `PickUpInteractable` names none
of its own) and the 3D shader tint/emission. Worth knowing: the inventory palette in the asset
(red keys / green components / blue notes / amber special) is **not** the palette in spec §4.3 —
the spec's `#37474F` / `#4E342E` / `#263238` / `#1A237E` survive as the *world model* tints written
to the `ItemPSX` shader. Either can be changed in one asset; neither is a code change.

`IsMetallic` has exactly one reader, `HasMetallicItem()`, and **that method has no callers**: the
magnetic door of spec §13.1 does not exist yet.

**The item catalogue is a third built, and the placeholders are wrong in ways that will bite.**
Five of the spec's eleven items exist as assets, in `ScriptableObjects/Puzzle1/Items/` —
`llave_ingenieria`, `fusible_nuevo`, `nucleo_energetico`, `nucleo_mecanico`, `regulador_presion`,
all metallic and consumable exactly as specified. Missing: the room key, the three notes, the audio
recording and the chain cutter. The three `ScriptableObjects/InventoryItems/SO_InventoryItem*.asset`
placeholders are not a head start — **all three carry `itemID: 1`**, which makes them
indistinguishable to `GetItemIDs` / `RestoreFromIDs` the moment save/load is real, and the "Test
Note" is flagged `isMetallic` where spec §13.1 says a clue never is. Fix or delete them before they
get duplicated into the real items.

### Player

`PlayerStateManager` drives `Idle / Moving / Crouch / Interacting / Hidden / Disabled`, resolves its
own hierarchy references in `Awake` (so the character model is swappable) and disables itself with
one aggregated error if anything is still missing.

It is a **Rigidbody + CapsuleCollider** character, not a `CharacterController` — the built-in step
offset and slope limit do not exist here (the step is hand-made, below). Movement is written as `linearVelocity` through
`ApplyMoveVelocity(Vector3)`, which capsule-casts against `obstacleMask` and projects the horizontal
component along whatever it is about to hit. Without that deflection the raw assignment overwrites
the solver's collision response every frame and the player sticks to every prop. `CheckGround`
probes downward — masked, bounded, and with its return value checked — and its hit normal is what
`MoveDir` gets projected onto, so a bad probe corrupts movement rather than just grounding.

The probe is one ray down the middle, so it can miss what the capsule is actually standing on.
Since 2026-12-10 `IsSupportedBelow` is the fallback before "airborne". Walkable ground under the
bottom hemisphere counts at once. Anything else (a barrel rim, a fallen beam, a prop the capsule
hangs on by its side) counts once the body has been held still under gravity for
`heldSupportSeconds`, and it keeps counting until the body falls faster than 0.5 m/s. This matters
because `!IsGrounded` is not cosmetic: Moving drops to Idle while airborne and zeroes
`CurrentVelocity`. Before the fallback, a player who fell onto props never moved again, and the 70°
end face at the top of a pallet ramp read as one frame of air, which stopped the climb dead.

Three more pieces, same day:
- **Step-up (`TryStepUp`, `maxStepHeight` 0.25 m).** The obstacle cast meets the top edge of
  anything a few centimetres tall at 60° or more, so an 18 cm pallet deflected like a wall: the
  player ran on the spot against the two by the Zona 2 exit, next to ArrowWall. A ledge is climbed
  when the player stands on level ground (gravity on, so never from a ramp), the edge is within
  `maxStepHeight` of the feet, there is walkable `groundLeyerMask` ground just past it and the
  capsule fits up there. That mask includes Default, where most props live: crates and cabinets
  still block because they are tall, not because of their layer. The climb rises as fast as the
  walk but never past the top in one physics step.
- **Airborne grace (`airborneGraceSeconds` 0.1 s, `HasLostGround`).** Moving drops to Idle only
  after that long off the ground, not on the first frame the ray misses.
- **Slope re-solve.** When `ApplyMoveVelocity` deflects on a ramp, the vertical term is solved again
  from the ramp normal (`slopeNormal`) for the deflected direction. Before, it kept the rise for the
  input direction and the body peeled off the ramp at the crest.

The exit-room trash bags (`P_en_TrashBag_01_01 (4)`) collide through their `UCX_` hull, which is
set non-convex and whose faces point inwards: rays from above go through it, capsule casts and
overlaps do not. It matches the visible pile closely and nobody can stand on it, so it was left alone.

`SO_Movement` holds speeds, capsule heights per stance and the **noise radii** (crouch 1 / walk 2 /
run 6) that `FieldOfListening` picks up through the `AudioEmitingZone` sphere the states resize.
`SO_CameraConfig` holds the rig: FOV, shoulder offset, look limits and the crouch pivot drop.
`PlayerRegistry` is a static class (not a `Singleton<T>`) that every system uses to find the player,
with `SubscribeAndCatchUp` for consumers that load before the gameplay scene.

### Hiding spots (built; none placed in Zona 1)

> **Built.** What follows from "Spec:" on is the spec analysis written before the build, kept for its
> reasoning; where it says something does not exist, the plan is right and it is wrong. Prefabs:
> `Prefabs/HidingSpotFather/` (`HidingSpot_Locker`, `_UnderTable`, `_Container`). Since 14/11/2026
> `WIRED_Zona1_Blockout` has six `HidingSpot_Locker` under `---- GAMEPLAY ---- / Escondites Zona 2`
> (spot ids `z2_locker_*`; one by the Zona 2 arrival, the rest on the blockout's `HIDE_` markers).
> The locker model is `Art/Models/Props/LockerTall/LockerTall.fbx` (one full-height door, 40 tris,
> built in Blender from the industrial pack's rusty locker texture; the door is its own object,
> pivoted on the hinge). `HidingSpotDoor` (`HidingSpot.ClimbStarted`) opens it during the climb-in
> and shuts it just after, once the camera has CUT inside; on the way out it opens and shuts inside
> the climb-out; a pull-out (`HidingSpot.PulledOpen`) flings it open. Getting in is always a CUT
> to the interior camera, centred straight ahead: `HidingSpot` forces it through
> `CinemachineCore.GetBlendOverride` and zeroes the pan/tilt on every entry (15/11), because
> `CB_HidingSpotBlends` on the brain got lost from `WIRED_Zona1_Blockout` in a merge and the level
> fell back to the brain's 2 s blend. The way out is overridden too: the shoulder rig is turned to
> the exit pose's yaw first (`PlayerCameraController.FaceYaw`) and the blend back is
> `SO_HidingData.ExitCameraBlendSeconds` (0.3 s ease), so it reads as a pull back, not a 180° swing.
> While inside, `HidingSpotDoor` sets the door's renderers to ShadowsOnly (the interior camera sits
> a hand from it and would see only the door; the HUD overlay draws the door and its slits) and
> restores them on `HidingEvents.OnExited`, before it swings open. `HidingSpot_Locker` has an
> `InteriorCover`: one quad across the front opening, just behind the closed door, facing out
> (`M_LockerInteriorBlack`, unlit, back faces culled, no collider, no shadow). An open locker
> reads as black instead of showing the body's grey inner faces, and from inside the camera sees
> its back face, which is not drawn. While inside, `PlayerHiddenVisuals`
> (Player root) switches `HS_CHARA_RIG` off — body and the carried modules, whose LED lights lit
> the inside of the door orange — and back on at `HidingEvents.OnExited`, before the climb-out.
> Only the model: the root keeps the breathing and hold-breath logic running. The locker's
> overlay (`UI_HidingLocker.mat`) draws the door pure black (no lip light, grime or grain): only
> the slits show the room. It is visual only: the window and what the Nemesis can do
> in it are unchanged. Phases 1–2 of `docs/Plan-IA-Stalker.md` built the hiding system (`Scripts/Hiding/`, `NemesisHidingAwareness`); the plan's §3 and §17.6
> are the current description. One rule from 27/09 contradicts what follows: **holding breath
> inside a spot takes the player out of extreme proximity and out of what the Nemesis makes out
> through the slats** (`FieldOfView.CheckExtremeProximity` and `SenseThroughSpot` read
> `PlayerStateManager.IsHoldingBreath`, plan D21). Proximity is no longer "the single thing that
> breaks hiding": a spot the Nemesis suspects or knows is **opened** on arrival
> (`NemesisHidingAwareness.Open`, from `Searching` and `Investigating`), and that finds the player
> whatever their breath. `SO_HidingData.MaxHoldSeconds` (8) and the exhale that ends it are what
> keep holding from being immunity — never ship it at 0.

Spec: *Hiding System v1.0*. Three spot types — metal locker (medium risk), under a work table
(high risk, the only one that does not blind the monster), cargo container (low risk, no vision at
all). Entering and leaving are always deliberate `E` presses, there is no time limit, and while
inside the player controls only the camera and their breathing.

**What already exists, and it is more than it looks like.**

- `EPlayerState.Hidden` and `PlayerHiddenState` are registered and reachable, but the state is
  inert: it changes no collider, no camera, no visibility, and its whole `UpdateState` is falling
  back to `Idle` when `IsHidden` goes false. The `R` key in `PlayerStateManager.InputUpdate` is the
  current stand-in for a hiding spot and goes away when the real one lands.
- **The Nemesis side is already correct and should not be rewritten.**
  `FieldOfView.FindVisibleTargets` returns early while `PlayerRegistry.Current.IsHidden`, clearing
  the peripheral awareness meter as it goes — without that clear the monster reasons its way into
  the locker off the sweep that watched the player climb in. Extreme proximity is tested in
  `Update` *before* that early return, so `SO_NemesisData.ProximityDetectionRange` stays the single
  thing that breaks hiding, exactly as spec §5.2 asks. `NemesisTestConsole` has a Hide toggle for
  exercising all of this with no spot in the scene.
- Hearing needs nothing special: a noise made while hidden reaches the Nemesis through the same
  emitter every other noise uses, and lands it in `Investigating`, not `Chasing` — which is the
  spec's own distinction (§5.1).

**What has to be built, and the shape it should take here.**

- `HidingSpotInteractable : BaseRangeInteractable` — one component with an enum for the three
  types, a `Transform` for the interior camera pose, and a reference to a new `SO_HidingData`.
  Detection is the `InteractionManager` SphereCast, so the spot needs a collider on the
  Interactable layer; the spec's "two spots overlap, which prompt wins" case is already answered by
  first-hit-along-the-ray.
- Entering must set `IsHidden` **and** stop gameplay input. There is no `SetHidden` or `SetTrapped`
  to call: add the transition on `PlayerStateManager` and make `PlayerHiddenState` do the work —
  zero `CurrentVelocity`, stop writing `linearVelocity`, keep the camera live. `Tab` must not open
  the inventory while hidden (spec §6): `InventoryManagerUI.HandleInput` already refuses while the
  player `IsDisabled`, and hiding needs the same guard added next to it.
- The camera is Cinemachine. Give each spot an interior virtual camera with the specified look
  clamps (locker ±15 / ±10, under-table ±45 / −5..+15, container ±10 / ±10) and let the brain blend
  in and out over the ~0.3 s transition; do not hand-lerp `Camera.main` against
  `PlayerCameraController` and `SO_CameraConfig`, which own the normal rig.
- **Breathing is the part the spec cannot be followed literally on.** There is no
  `OnNoiseGenerated`. Breathing has to be expressed through the emitter the Nemesis already polls:
  while hidden and not holding breath, enable `AudioEmitingZone` at the breathing radius for a beat
  every `breathingInterval`, off in between; holding `F` keeps it off; releasing `F` pulses it once
  at the larger exhale radius. Read *Noise is a sphere, not an event* before writing a line of it —
  in particular a pulse shorter than `FieldOfListening.listenDelay` can be heard by nobody, and the
  emitter must be restored to what the movement states expect on exit.
- `SO_HidingData` holds `breathingInterval` (3 s), the breathing and exhale radii, the container's
  `containerNoiseMultiplier` (0.5) and the locker's `closetBreathingMultiplier` (1.2, a *volume*
  multiplier on the player's own audio, not a radius). Per-spot modifiers are applied on entry and
  **undone on exit**, including on the paths that are not a normal exit — capture, checkpoint load,
  scene unload.
- Under-table is the exception that costs code on the Nemesis side: it does not blind vision, it
  narrows it. That is a new `underTableVisionMultiplier` on `SO_NemesisData` plus a branch beside
  the `IsHidden` early return in `FieldOfView`. Add the field at the end, add the range to
  `SO_NemesisDataEditor` and `NemesisGizmos` so it can be seen, and if the spot type ever becomes an
  enum a designer asset serialises, **append to it, never insert** — same rule as `ENemesisState`.
- Audio: the locker and the container want `AudioMixerSnapshot`s (`InsideCloset`, `InsideContainer`).
  The mixer (`ScriptableObjects/Audio/MasterMixer.mixer`) today ships **only** the
  default snapshot — the same gap that keeps audio from responding to pause. One snapshot each; do
  them together.
- Checkpoints: spec §6 says a respawn never puts the player back inside a spot. `CheckpointManager`
  respawns at the checkpoint transform, so this holds for free — provided nothing leaves `IsHidden`
  set. Clear it in `OnCaptured()` and on respawn, not only in the exit interaction.
- The feedback already exists: `NemesisEvents.OnProximityChanged` drives `VignetteProximityView`
  from the real distance and keeps working while hidden, which is the "brief pulse of red while
  hidden" of Nemesis spec §6.2.

### Hanging cloth (curtains)

`HangingCloth` (`Scripts/Environment/`) makes a curtain panel behave like pinned cloth: a body walking
into it carries it forward up to a limit, walks through, and it swings back and settles. The
simulation is `HangingClothSolver` (`Scripts/Utils/`, pure, `HangingClothSolverTests`): a coarse
Verlet grid laid over the panel's own plane, pinned along the top; every vertex of the mesh rides it
with the displacement of the four particles around it, so the modelled pleats survive. Tuning is one
shared asset, `ScriptableObjects/Environment/SO_HangingCloth_Curtain` (`SO_HangingClothConfig`).

- **It cannot blow up, by construction.** After the constraints, every step: no particle farther from
  its rest position than `maxSwing` x its depth below the pinned edge (which is also the design: the
  body carries it up to a point), vertical links limited to `maxStretch`, speed capped, the frame time
  capped at three fixed steps, a NaN particle put back at rest, a body that teleported ignored for
  that step, and an exact snap onto the rest shape once settled. The mesh writer has its own NaN net.
- **Bodies are `ClothPusher`s**, a static list, not physics queries: the Nemesis has no collider. The
  player gets one when it registers (it follows the player's CapsuleCollider, so a crouch pushes
  less); the Nemesis adds its own in `NemesisStateManager`.
- **Asleep it costs nothing**: no simulation, no mesh copy. It wakes when a pusher is within reach and
  the renderer is visible, and makes its own copy of the mesh the first time.
- **Requirements**: the mesh readable, the object not Batching Static. `Tools/Level/Setup Hanging
  Cloth (Cortinas)` does both for every panel of `Cortina.fbx` in the open scene (24 on 10/11/2026;
  the six behind a solid collider were left still). A panel must not move: its rest shape is read
  once, in world space. It blocks neither movement, sight nor the NavMesh.

### Environmental obstacles (spec'd, not built)

Spec: *Obstacle System v1.0*. Nine obstacles in three categories — pass through (broken wall,
window, tight shelves, low pipe), act on (blocking shelf, furniture barricade, rubble) and climb
(low rubble, desk). None of them needs an inventory item, all are permanent, and several exist to
make noise the player has to decide about. Nothing of this is implemented: there is no
`ClimbableObstacle`, no `SO_ObstacleData`, no vault animation.

**One of the nine is built (10/11/2026): the low pass**, as `NemesisBreakLink` + the player's slide.
The barrier carves the NavMesh with a NavMeshObstacle while it stands and a NavMeshLink bridges the
cut; `NemesisElevatorUser.TraverseSimpleLinkAsync` finds the component on the link it steps onto and,
while the barrier stands, holds, faces it, plays `E_Attack` (`NemesisStateManager.PlayStrike`), calls
`Break()` and only then crosses. The slide is not a state: `PlayerCrouchState` bleeds the sprint's
speed off at `SO_Movement.SlideDeceleration` instead of clamping it. See *Pasos bajos* in
`docs/Nemesis-System.md`. `GameObject > WIRED > Nemesis > Low Pass` builds a blockout one.

What the project already gives you, and where the spec's implementation notes should be ignored:

- **Crouch-gated passages need real geometry, not a trick collider.** The spec proposes an
  invisible 1.0-high box that refuses a standing player. This project does not need one: the capsule
  really shrinks to `SO_Movement.CrouchHeight`, and `HasHeadroomToStand()` sweeps a sphere upward
  before allowing a stand-up, deferring it until the space clears. A low pipe modelled solid on
  `Wall` or `Props` behaves exactly as specified, *and* pressing crouch under it no longer wedges
  the Rigidbody — a real reported bug that an invisible blocker would reintroduce.
- **The Nemesis is excluded from a gap by the bake, not by a component.** `Props` bakes as Not
  Walkable and `Default` is excluded from the bake entirely, so a crouch-only opening is already
  closed to the agent once the geometry around it is on the right layer. See *Layers*.
  `Tools/Nemesis/Validate Navigation Setup` reports geometry that missed the bake; the bake itself
  is always manual.
- **An obstacle that opens must re-open the NavMesh.** Copy `DoorInteractable.EnsureNavMeshObstacle`:
  a `NavMeshObstacle` with Carve on the solid collider, switched off when the shelf is pushed or the
  rubble cleared. Not baked geometry — a bake is static and cannot be undone at runtime — and not
  `NavMesh.BuildNavMesh()` mid-run, which the spec suggests and which this project cannot afford.
- **Interaction is `IInteractable`.** `[E] Push shelf`, `Clear rubble`, `Climb` are
  `BaseRangeInteractable` subclasses: `GetPromptText()` is the prompt, `CanInteract()` goes false
  once the obstacle is done, `OnInteractAttemptBlocked()` is the refusal feedback, and
  `InteractionManager` owns targeting and the 0.2 s cooldown. The spec's "the climb prompt must not
  appear mid-puzzle" is already true — the player is in `Interacting` and the raycast targets one
  thing at a time.
- **Climbing needs an input lock and there is no `SetTrapped`.** Use `IsInteracting` →
  `EPlayerState.Interacting` for the 0.6–0.8 s of the vault and restore afterwards. Keep the spec's
  own ruling: a capture that lands during the animation still lands — a vault is not immunity. Move
  the player to the dismount `Transform` at the end rather than animating the Rigidbody through the
  obstacle.
- **Noise is the emitter sphere again.** The spec's numbers (shelf 12, rubble 10, tight passage 5–6,
  window frame 3) mean "enable the emitter at this radius for about a second", not "raise an event",
  and they are pre-`NoiseRangeScale`, pre-occlusion figures. Put them in an `SO_ObstacleData`
  alongside the clips and tune against `NemesisGizmos`.
- **Persistence belongs in `PuzzleStateManager`.** `hasBeenMoved` / `hasBeenCleared` have to survive
  a checkpoint rollback and a scene reload exactly like an opened door does; a bool on the prefab
  does not. The existing `SetDoorOpened` collection is the precedent, and adding a sixth collection
  is a smaller change than teaching every obstacle to serialise itself. An obstacle that forgets it
  was cleared re-blocks a corridor the player already paid noise for.
- **The tight-shelf passage is the one that touches `SpeedMultiplier`** (spec: 0.5) plus a noise
  pulse above a speed threshold. Write it on enter and **restore it on exit** — in `OnTriggerExit`
  and on disable — or a player who leaves the trigger during a scene transition keeps the penalty
  for the rest of the run, with nothing on screen to explain it.

### Nemesis: routes, activation and siblings

Beyond the FSM described above:

- **`NemesisRoute`** — a patrol route is a GameObject whose direct children tagged
  `NemesisWaypoint` are its waypoints, **in Hierarchy order**. Reordering the route means
  reordering the children. Each route has a weight and a lock, optionally gated on a puzzle id.
- **`NemesisRouteGraph`** — merges every unlocked route and works out which waypoints are on the
  same NavMesh island. This is what lets the Nemesis borrow a waypoint from another route and adopt
  it, which is how it changes floor without waiting for the route roll.
- **`NemesisController`** — owns the routes, rolls the active one (weighted, biased toward where it
  *believes* the player is), and picks the spawn point. Activation is gated on
  `activatedByPuzzleId`: until that puzzle is solved the Nemesis is dormant — invisible, no senses,
  no navigation, FSM not started.
  **The spawn-in has one rule and it is not negotiable: far, out of view, and behind cover.**
  `ChooseSpawnPoint()` runs from `NemesisStateManager.Activate()`, and that moment is the worst
  possible one for a bad spawn — the Nemesis wakes when a puzzle completes, so the player is
  standing still, looking at what they just solved, with no chase to explain a monster being there.
  Each point is graded `TooClose` / `FarButInView` / `FarAndBehind` / `FarBehindAndOccluded`, and
  **only the top tier is ever used**; the lower three exist to explain a failure, not as fallbacks.
  The pick among qualifying points is the distance-weighted roll, so the guarantee and the
  run-to-run variety come from different places.
  **A null is "not yet", not "never".** When nothing qualifies, `Activate()` puts the Nemesis back
  to sleep and retries every 0.5 s (`TickDeferredSpawn`), because the condition clears itself the
  moment the player walks on or turns round. It never settles for a worse point — an earlier version
  took the best available tier, which sounds equivalent and means that the one time nothing is
  hidden is exactly the time it spawns in plain sight.
  Two tests, not one: `IsHiddenFromPlayer` is only an occlusion raycast, so a point twenty metres
  down an open corridor the player is facing counts as perfectly hidden. `IsInPlayerView` adds the
  angle test (`SO_NemesisData.SpawnSafeHalfAngle`, measured off the character body, flattened to XZ
  so the storey above is not rejected wholesale). `SpawnMinPlayerDistance` is the distance floor.
  Later respawns are unaffected — they go through `NemesisLifecycle.RepositionAfterCapture` and its
  own `RepositionMinPlayerDistance`.
  `onAllSpawnPointsVisible` was **removed**: it existed to let a fade mask a visible spawn, and a
  visible spawn can no longer happen.
- **`NemesisNav`** — every distance and reachability question measured over the NavMesh instead of
  in a straight line. `Vector3.Distance` lies in a level with floors, and three separate bugs came
  from that one mistake.
- **`NemesisDoorUser`** — opens doors by sweeping along `desiredVelocity`, independent of the FSM,
  so it works in patrol, investigation and chase alike. It also checks the leaf it is already
  touching (a sphere cast does not see a collider it starts inside: the side doors it walked
  through), and shoves a door that is closing in its face back open (`DoorInteractable.IsClosing`).
  `DoorInteractable.nemesisCanOpen` / `nemesisCanForceLocked` are the per-door policy. **The leaf is
  not in the bake** (a `NavMeshModifier` on the hinge, or a scene that does not bake `Default`), so the
  doorway is walkable and a `NavMeshAgent` ignores the leaf's collider: what stops the Nemesis at a
  closed door is opening it. `EnsureNavMeshObstacle()` adds an avoidance-only obstacle on doors it
  can open (`autoCarveNavMesh` turns that off — `DoorMetalRed` and its variants, most of Zona1, ship
  with it off). A door it may NOT open — sealed by a sequence (`SetSequenceLocked`), `nemesisCanOpen`
  off, or **locked with `nemesisCanForceLocked` off and not yet unlocked by the player**
  (`LockedForNemesis`: a key or puzzle requirement and `wasEverOpened` false; carrying the key or
  having solved the puzzle is not enough) — carves the NavMesh for as long as that lasts
  (`RefreshNemesisBlock`, taking the door's obstacle or adding one on the leaf collider), since carving
  a door it can open would erase the doorway from its paths and it would never walk up to open it.
  The player's first unlock (`OpenDoor`) gives the doorway back, and from then on it is an ordinary
  door. Before 15/11 `nemesisCanForceLocked` off only refused the opening and left the doorway in its
  paths, so it walked into the leaf; no door had it off until Zona 2's service doors. On (the
  default, every Zona 1 door) locks do not exist for it.
- **`NemesisAudio`** — per-state looping audio with crossfades. `stateLoops` is a designer-authored
  array, so **adding a value to `ENemesisState` without an entry crossfades the monster to
  silence**. `NemesisChaseMusic` is separate and driven by `OnChaseStarted/Ended`.

  Auto-added like the other siblings, but **resolved after the sensors and not with them**: its
  `Awake` asks the state manager for its `FieldOfListening` exactly once, and `AddComponent` runs
  that `Awake` synchronously — resolved earlier the read lands before the field is assigned, and
  occlusion silently switches itself off for the whole run. It is also the one sibling that needs
  **content**: growing the component costs nothing, but an unauthored `stateLoops` is a mute
  monster, which is why it warns once on `Start` rather than leaving that indistinguishable from a
  crossfade to silence.

- **`NemesisClusterPatrol`** — patrol is by ZONE, not by waypoint: it picks a cluster of nearby
  waypoints, sweeps it, then moves to one next door, so the monster walks through the level instead
  of teleporting across it. Recently swept zones are down-weighted (`ClusterRecencyPenalty` /
  `ClusterRecencyMemory`), which is what stops it ping-ponging between two neighbours — excluding
  only the zone it just left is not enough, because the neighbour bias immediately favours it again.
  A zone's sweep is a list of `TourStop`s, not of waypoints — see *Nemesis: generated sweep points*.
- **`NemesisPursuit`** — where to run while chasing. Plain class, not a MonoBehaviour, owned by
  `NemesisChasingState`. See *Nemesis: chase and search*.
- **`NemesisLookAround`** — sweeps the gaze while the Nemesis stands still. Auto-added like the
  other siblings; tuned from `SO_NemesisData`, and inert at `ScanHalfAngle` 0.

Two shared helpers live in `_Project/Scripts/Utils/` and exist because the same code had been written by
hand several times over:

- **`RouletteSelection`** — weighted random selection. Takes a list of weights and returns an
  **index**, because every caller already holds parallel buffers it reuses to avoid allocating on a
  hot path; a `Dictionary`-shaped API would mean building one per call to throw it away. It owns
  the two edge cases each hand-rolled copy had rediscovered separately: every candidate at weight
  zero (uniform among them), and the float-rounding fall-through. Note it also skips zero-weight
  entries outright — `Random.value` can return exactly 0, and without that guard the first bucket
  wins even when the caller had weighted it out.
- **`LineOfSight`** — see *Nemesis: senses*.

The Nemesis rolls rather than picks the best almost everywhere — patrol zone, waypoint, spawn point,
pursuit detour, search target. That is deliberate and consistent: *"the zone you are in gets more
tickets"* reads as the monster prowling around you, *"it always goes where you are"* reads as it
seeing through walls.

### Nemesis: the decision layer

**The states do not decide which state comes next.** `NemesisDecision` does, once per frame, and
writes the answer through `NemesisStateManager.RequestState`. Every state's `UpdateState` is
therefore only about *doing* its job, not about *leaving* it.

There is **exactly one voter**, and that is load-bearing. An earlier version ran a Unity Behavior
graph alongside the C# ladder; both wrote the same `NextState` channel, so the FSM transitioned
every frame and — because `StateManager.Update` runs a transition **or** `UpdateState`, never both
— never executed a single frame of any state. That reads in game as a monster that looks straight
at you and stands there twitching. If you add a second thing that writes `NextState`, you will
reproduce it.

**The ladder is data, the tree is structure.**

- `SO_NemesisPriorities` (asset) holds the **order** and **which questions** each rung asks. It is
  a reorderable list, read top to bottom, first match wins. Reordering is a designer action with no
  recompile.
- `SO_NemesisData` holds the **numbers**. A rung says "younger than the chase grace", never
  "younger than 2", so a threshold keeps one home.
- `NemesisDecision` holds the **predicates** — one side-effect-free property per question, so the
  asset can reorder the reasoning but can never hold a second definition of what "sees the player"
  means.
- Evaluation builds a **decision tree** from that rung list (`_Project/Scripts/AI/`: `ITreeNode`,
  `QuestionNode`, `ActionNode`): one `QuestionNode` per rung, its false branch being the rung
  below. Same first-match-wins answer a `for` loop gave, minus the ceiling — a false branch can
  open a different sub-ladder instead of always being the next line down.

**Two rules that fail silently if you break them:**

1. **Append to `ENemesisPredicate` / `ENemesisState` / `ENemesisThreshold`, never insert.** Unity
   serialises an enum field as its integer, so the asset stores `predicate: 6`, not
   `predicate: IsInState`. Inserting a member renumbers everything below it and rewrites the
   authored ladder into a different one — the rung that asked "am I in this state" starts asking
   "have I arrived", and nothing errors.
2. **Add a new rung in BOTH places.** `NemesisDecision.Ladder` prefers the asset whenever it has
   rungs, and the shipped prefab has one assigned. A rung added only to
   `SO_NemesisPriorities.BuildDefaultLadder()` never runs. The code default exists so the two
   cannot drift, not as the thing that executes.

**Hysteresis.** `MinimumStateDwell` (default 0.35 s) holds the answer briefly so a sensor flickering
at the edge of its range cannot trade the Nemesis back and forth every frame. Inside the window only
rungs marked `interrupts` may win. Reserve that flag for what must never wait — seeing the player,
being able to grab them, and a physical fact like riding the lift. Marking everything an interrupt
is the same as switching hysteresis off.

**The tree is rebuilt when the ladder's shape changes**, compared **element by element**. Reordering
a `List<T>` changes neither its identity nor its length, so both cheap checks miss a reorder — and
reordering is the ladder's entire authoring workflow.

**The shipped order, and the two commitment groups.** Read top to bottom it is the design: a
capture in progress is never re-decided; the lift outranks plain sight, because a visible player
one floor up is the case a flat chase handles worst; the bottom rung is unconditional so the ladder
can never fall through to nothing. Two groups exist purely to stop oscillation, and both were added
after watching it happen:

- `esta cruzando el montacargas` + `ya se comprometio con el montacargas` — see *Freight elevator*.
- `la búsqueda sigue tibia` (antes "le queda presupuesto de búsqueda"), which sits **above** the noise rung. With the noise rung
  higher, hearing anything while searching voted the Nemesis into `Investigating` before
  `NemesisSearchingState.UpdateState` ever ran a frame, so its "a fresh noise re-aims the cut-off"
  logic was dead code and every noise cut the search short.
- `venia persiguiendo y todavia cree algo` / `venia hacia el montacargas y todavia cree algo` sit
  right under it, **above every Investigating rung** (22/09, WIR-006). At the bottom, a chase that
  arrived at the last seen point while the player was still audible dropped into `Investigating`
  instead of `Searching`: no look at the spot, no sweep anchored there (Plan-IA-Stalker §16.4), the
  red vignette off and the music tail cut (D5), and then a walking-pace pursuit by ear with none of
  the chase feedback.

`IsBeliefUnreachable` counts a path query that **cannot run** (the belief more than 2 m from anything
walkable: the upper stairwell, the Hub's interior, catwalk edges) as unreachable, not reachable
(22/09, WIR-018). Counted as reachable, "lo esta viendo" — an interrupt with no timeout — held the
Nemesis underneath the player, staring up, for as long as they stayed in view. A player on a crate
is not affected: the 2 m snap already lands them on the floor beside it.

**The verdict has to hold before the ladder reads it** (05/10, plan §19.4 T1). `IsBeliefUnreachable`
no longer answers with the last path query: `NemesisPathOracle.IsUnreachableSettled` runs it through
`SettledVerdict` (`WIRED.Nemesis.Logic`), which changes its answer only once the new one has held for
`SO_NemesisData.RouteVerdictSettleTime` (0.75 s, two queries in a row), in both directions. One
failed query used to drop a chase with the player in plain view, and the next good one restarted it:
Chasing for exactly the dwell window, over and over. The first answer after nobody asked for a while
is taken as it comes, so a Nemesis that has just laid eyes on a player it cannot reach does not chase
for the settle time first. The oracle keeps the memory; `NemesisDecision` still has no clock.
`Invalidate()` does not reset it. It is one remembered answer, for the belief: `NemesisPursuit`'s own
question (can the last seen point be reached) still decides per query through `TryGetRoute`.

**A sighting that blinks is not a loss** (05/10, plan §19.4 T2, D45). The rung "todavía sabe dónde
está", under "va a donde lo vio por última vez", keeps `Chasing` while
`BeliefRadiusUnder(ChaseHoldRadius)`, `SightAgeUnder(ChaseHoldMaxTime)` and `NOT IsBeliefUnreachable`
hold. Standing where it last saw the player, one missed vision sweep used to hand the chase to the
search and the next sweep take it back. The measure is the belief's radius on purpose: it is the one
number that already mixes the senses (a sighting pins it to `BeliefSightRadius`, a noise of the
player's sets it by how well it was heard, and time grows it at `BeliefGrowthSpeed`). The time bound,
counted from the last SIGHTING, is not optional: a chase without sight goes to the last seen point
and stays there, so footsteps keeping the radius tight would leave it standing at the corner. Do not
swap it for `BeliefAgeUnder`, which the player's own noise keeps young. Both predicates are appended
to `ENemesisPredicate` and read a threshold like the two time conditions; the two numbers are on
`SO_NemesisData` and appended to `ENemesisThreshold`. The asset's inspector draws them as a timeline
(*Perderlo de vista*). `NemesisLadderValidator` replays both fixes.

**The search a chase hands over to leans towards where the player was going** (05/10, etapa C).
The pick is a roll by worth (value ÷ (1 + walk)), never an argmax, and at the corner where it lost
them the places a step away are the cheapest walks: in the playtest trace three handovers out of
seven set off sideways. The FIRST pick after `Chasing`, and only that one, multiplies each place's
worth by `SearchPickRules.HeadingWeight`: `SearchMapChaseHeadingBoost` (4) dead ahead of the heading
the eyes last observed, 1 off to the side, 1/boost straight back. `NemesisSearchingState.ChaseHeading`
builds the hint from `FieldOfView.LastKnownPosition` / `LastKnownVelocity` (observed, never the
player's transform); `NemesisSearchPicker.TryPick` takes it as an optional `HeadingHint`.
`Candidate.Weight` is what a place rolled by; `Worth` stays what the threshold is asked of.

**A visit owed to fresh evidence is not cancelled for being far** (07/10, WIR-058). The pick that
answers new evidence (`EPickReason.NewEvidence`) and the first pick out of `Chasing` or `Traversing`
pass `owedVisit` to `TryPick`: a place takes part when its SHARE reaches `SearchMapWorthThreshold`
(`SearchPickRules.TakesPart`), the walk still weighs the roll, and "nothing worth the walk" is judged
on the best reachable share. Heard from a catwalk, the area below is a long walk round by the stairs
split into places of a few percent each; by worth every one fell under the threshold, the search
stood its `SearchMinTime` on the catwalk and went back to patrol. Every other pick (after arriving,
after an empty investigation) keeps the plain rule. F9's roll says "se lo debe a lo que sintió".

**A search that sees the player and cannot reach them watches them** (05/10, etapa C).
"lo está viendo" only takes a reachable player (WIR-018), so one on a catwalk leaves the Nemesis in
`Searching` with them in view. `NemesisSearchingState.TickWatch` sends it to the spot the eyes have
them at — the agent walks the partial path to its end — and stands it there; `NemesisLookAround`
keeps the gaze on them (`EGaze.OnPlayer`, now for a search that sees them too) instead of scanning;
and `SearchedEverything` is false while it sees them, so the search no longer cools and hands over
to patrol under their nose. With no path at all it stands rather than keep the running gait.

`NemesisDebugHUD` shows the winning rung's index and note every frame. "Why is it doing this" is
not answerable without it.

### Nemesis: senses

**Three zones, and they add up** (03/10, `VisionZones` in `WIRED.Nemesis.Logic`, EditMode-tested):
FOCUS sees, PERIPHERY suspects ("creo que vi algo por acá"), REAR feels ("siento que hay alguien
atrás"). The rear zone is everything outside `ViewAngle`, out to `RearSenseRange` (3 m, flat from the
body, on its floor, nothing in between; ×`CrouchVisionMultiplier` crouched): it fills the same
suspicion meter at `RearSenseStrength` (0.25) of the peripheral rate and, like a soft noise, never past
`NoiseOnlySuspicionCap` — never a sighting on its own. Past the threshold "vio algo de reojo" sends it
to Investigating, which turns to face the spot first; then the eyes decide. **Adding up:** a glimpse
that falls inside a belief younger than `GlimpseCorroborationWindow` (8 s) IS a sighting at once
(`VisionZones.Corroborates`) — what a full meter already did mid-chase, extended to a search or a walk
to the player's noise. That is what keeps Searching → Investigating → Chasing from happening when it
glimpses the player it is hunting: it goes straight to Chasing. A corroborated rear presence weighs as
much as a glimpse. F9's `sospecha` row names the zone filling the meter, and says "de reojo, donde ya
lo creía" for a corroborated sighting; `NemesisGizmos.drawRearSense` draws the rear wedge.

**The search's half-second commitment does not hold against sight** (03/10): the rung "compromiso: la
búsqueda dura al menos medio segundo" asks `NOT SeesPlayer`. It sat above "lo está viendo" and kept a
Searching that had just started for half a second with the player in view. The loop it guards against
(a target seen but not reachable) is covered by `NOT IsBeliefUnreachable` on the sight rung since
WIR-018.

**Vision is two cones, not one.** `SO_NemesisData.FocusAngle` is the inner cone where detection is
instant, exactly as it always was. Everything between it and `ViewAngle` is **peripheral**: it does
not trip a sighting, it fills an `Awareness` meter (0..1) for as long as the exposure lasts, faster
the closer the target is. At 1 it promotes to a real sighting and everything downstream behaves
normally; above `AwarenessTriggerThreshold` but below 1 it reads as `IsSuspicious`, which the
`vio algo de reojo` rung turns into `Investigating` — the Nemesis walks over to look instead of
sprinting. Losing the exposure decays the meter at `AwarenessDecayRate`, so leaning out twice in a
row is worse than leaning out once.

Before this, vision was all-or-nothing and "sees the player" is an **interrupt** rung, so peeking
round a corner started a full chase in the same frame with no beat for the player to react to.

Setting `FocusAngle` at or above `ViewAngle` removes the peripheral band entirely and restores the
old instant-detection behaviour. That is a legitimate choice and it fails invisibly, so
`SO_NemesisDataEditor` checks for it.

**The gaze is not the body.** `FieldOfView.LookDirection` is what the cone is cast from, and it
defaults to the view transform's forward but can be driven elsewhere. It has to be separable
because the `NavMeshAgent` owns the body's rotation — it turns towards whatever it is walking at —
so with the cone welded to that, a Nemesis standing still stares down the corridor it arrived from
for the whole wait and physically cannot look anywhere else. `NemesisLookAround` sweeps it
+/-`ScanHalfAngle` at `ScanSpeed` during the two moments the Nemesis is deliberately stationary:
waiting out a patrol waypoint, and pausing at a search point. It hands the gaze back on every other
state.

**`LineOfSight` (`_Project/Scripts/Utils/`) is the shared range/angle/occlusion test.** Use it rather than
writing the trio again — six hand-rolled copies existed before it. Two things about it are
deliberate:

- **Nothing flattens Y.** The angle test is full 3D, matching what `FieldOfView` has always done: a
  player on a catwalk directly overhead is outside a 90-degree cone. `NemesisGizmos` flattens when
  it *draws* a cone, which is a drawing concern and does not belong in the test.
- **`CheckConeSampled` samples three points up the target's bounds** (feet, centre, head) and tests
  angle and occlusion *together* per sample. Collapsing it to one central ray narrows detection
  everywhere at once — a head showing over a crate stops counting — and nothing errors; the monster
  just gets quietly worse at its job.

Hearing is described under the FSM section: `FieldOfListening` occludes sight and sound with
**different** masks, and how loud the player is (their emitter radius) decides the real range.

**The ear is not a GPS** (Plan-Busqueda-Nemesis Fase 1, WIR-057, D39). A noise of the PLAYER's is
reported at a *perceived* point: the real one plus an offset of up to `HearingLocalizationError` ×
that noise's belief radius (`NemesisBelief.NoiseRadiusFor`, shared so the two never drift apart),
drifting smoothly over `HearingErrorDriftTime` (`HearingLocalization`, pure, in
`WIRED.Nemesis.Logic`) and walked out from the player's spot on the NavMesh with a NavMesh raycast, so
it stays on their floor and never lands through a wall. `HeardNoise.Position` is that point and
`HeardNoise.LocalizationError` the longest offset it could have; the real transform never leaves the
sensor. `TryGetLastPlayerNoiseTruth` exists under `UNITY_EDITOR` only, for `NemesisGizmos`
(`drawHearingError`) and F9's `oído` row. Leads (decoys, Director pulses) stay exact.

### Nemesis: the rig (arms, eyes, view point)

The model (`TLLStalker`, the child of the prefab root that holds the Animator) is **scaled unevenly**
— 0.75 wide, 0.61 tall and deep — and its arms measure 2.25 m. Three things on `Nemesis.prefab`
follow from the shape of that rig (03/10):

**`NemesisArmWallGuard` (on the model) lowers an arm that would end up beyond a wall.** The walk
carries one arm stretched out at shoulder height, fingertips 3 m ahead of the pivot, and paddles the
other along the floor with the elbow 0.8 m out to the side, while the NavMesh only keeps the body's
**axis** clear, by the agent's radius: 0.3 m. The shoulder joints ride up to 0.55 m to the side of
that axis and 0.8 m ahead of it, so the creature is wider than its own agent.

In `LateUpdate`, after the Animator, each arm is tested **from the agent's axis**: the elbow, the
wrist, the middle of each bone and every fingertip have to be reachable from the axis, at their own
height, in a straight line with nothing upright in between (a sphere cast; a part that is not is
beyond a wall by as far as it lies behind that wall's face). The axis is the one place the NavMesh
guarantees is clear; testing from the shoulder failed exactly where it mattered, because hugging a
wall the shoulder is already inside it and a cast that starts inside a collider sees nothing. If
the animated pose is beyond something, the same test runs on the pose a quarter lower, half, three
quarters, fully lowered, and then lowered with the hand drawn in towards the middle of the body (a
wall at its side, `tuckedOffset`), drawn back beside the hip (a wall in front, `retractDistance`),
or both; the arm takes the first that clears (`lowerSpeed` 8 per second down, `raiseSpeed` 1.5 back
up), or the one that is beyond the least when none does. Each pose is a two-bone solve — the wrist
taken to a low spot beside the body, the elbow pointing back like the dragging arm's — so nothing is
scaled and the hand keeps the pose the clip gave it; the fingers are lifted to `floorClearance`
instead of sinking.

- **It holds a pose for a stride** (`holdCycles`, capped by `maxHoldSeconds`). A walk asks for
  something different on every frame of its cycle; giving way the moment one frame was clear pumped
  the arm up and down on every step beside a wall. A pose is dropped at once only for one that is
  needed more; otherwise it stays until a whole cycle of the clip has gone by without needing it.
- **The solve runs in the model's own space.** Under an uneven scale a bone turned in world space
  does not carry its children round rigidly: the pose that was tested and the pose that was applied
  came apart by 20 cm at the wrist, enough to test clear and put the hand in the wall. Only the
  casts, which need real distances, are done in the world.
- **Floors, ceilings and small things do not count** (`floorNormalY`, `minObstacleSize` 0.6 m), and
  the mask is Default, Interactable, Wall and Props — not Ground, not Player.
- **It stands down in `Catch`** (`suppressWhileState`): the grab needs the arms at full length.
- **The elbow folds about its hinge (29/11; Iñaki: "the arm looks broken in half while it
  chases").** The elbow used to be pointed by slerping the clip's elbow toward `Vector3.back` and the
  bones turned by the shortest arc, which knows nothing about which way the joint folds. Replayed
  on `E_Walk` on the prefab (16 frames × 7 candidate poses, an editor tool since deleted), the
  half-lowered poses folded the stretched front arm (`upper_arm.R`) up to **107°** off its hinge,
  sideways or backwards, and the dragging arm up to 40°. Now:
  - `LearnHinge` reads the fold axis off every animated frame where the elbow is bent ≥ 20°, kept in
    the upper arm's own frame (model-space rotations) and averaged (rate 0.2); a reading pointing the
    other way is ignored. Until one exists the old pointing is used.
  - `Bend` places the elbow at `axis × hinge` (the only point on the circle that folds about the
    hinge), carrying the hinge with the upper arm's swing and placing it again (3 passes). A clip arm
    bent under 15° (the stretched one) says nothing about its elbow: the hinge takes over from the
    first lowering.
  - `Apply` rolls the upper arm about its own length so the hinge stands square to the plane it
    bends in (capped at 75°), and swings past 120° (an arm stretched ahead drawn back by the hip) go
    in two halves through the point under the shoulder (`Swing`): the shortest arc between nearly
    opposite directions turns about whatever axis the rounding picks.
  Re-measured the same way: front arm ≤ 28° off the hinge, dragging arm ≤ 13°, except one pose of
  224 (frame 1.41 s, fully lowered, drawn back **and** in, 102°): there the hinge lies along the
  shoulder-to-wrist line and no elbow folds it there without a roll past 75°. That pose is the last
  resort for a passage narrower than the shoulders. `lowerSpeed` (8) was left as it was.
  **Not seen in Play** at the time of writing. `TryReachWrist(arm, point, weight)` exposes the same
  solve to whoever aims a hand on purpose (the capture's grip).
- **It does not shorten the arm.** The first version scaled it towards the shoulder, which read as
  a small arm on a big body. It does not touch the body, the agent or the clips either: walking
  along a wall at the NavMesh edge the shoulder itself is some 16 cm into it, and the head leans
  past the pivot into a wall it walks straight up to. Only a wider agent would change that.

Measured in Play on Zona1's own walls, a copy of the model walking in place (share of the arm's
skin beyond the wall, averaged over the cycle): hugging a wall at the NavMesh edge (axis 0.38 m from
it) 26-36 % without the guard, 2-3 % with it, the arm held down and tucked in with no pumping; 0.8 m
from the wall the paddling elbow went 17 cm in without it and 0 with it.

**The eye lights hang from `Face.Upper`, not from `spine.006`.** They are the anchors of the two
`FogBeacon`s that `NemesisEyes` makes. The eyes' vertices are skinned 87-89 % to `Face.Upper`, which
turns against `spine.006` by up to 12° standing, 19° walking and 26° in the grab: on the spine bone
the lights sat 2 to 9 cm off the eyes, on `Face.Upper` they stay within 1 cm. A re-import that
renames the face bones needs them re-parented by hand.

**`ViewPoint`, where `FieldOfView` casts its cone from, is a child of the prefab ROOT at
(0, 2.0, 0.3) — not of a bone.** On the head bone it moved with the clip: 0.6 m from side to side on
the walk, turned between 9° and 30° off the body's heading, pitched down by up to 14° (40° in the
grab), so what the Nemesis could see depended on the frame of the animation. On the root it looks
where the body faces — the gaze is steered through `LookDirection`, see *senses* — from inside the
NavMesh clearance, so the cone never starts beyond a wall the head leans through. The cost is that
the eye sits 0.4 to 0.8 m behind where the head is drawn.

### Nemesis: belief (plan §17)

`NemesisBelief` — a facade sibling, added by `ResolveSibling` like the others — is the one answer to
"where is the player": `NemesisStateManager.TryGetBelief` and `BeliefAge` forward to it. It replaced
a *selector* (the freshest of the two sensors, the other discarded), under which the senses
competed instead of adding up and any noise at all — a decoy's, a Director pulse's — became the
player's position.

- **Only evidence that IS the player moves it:** sightings, and the player's own emitter.
  `FieldOfListening` tells the two apart by what the collider is (`PlayerStateManager.AudioEmitingZone`
  or anything under the player), and reports the best player noise and the best **lead** of each
  sweep separately (`HeardPlayer`, `HeardLead`, `TryGetLastPlayerNoise`, `TryGetLastLead`), with the
  measured distance and whether a wall or a floor was in the way. `HasAudioTarget` is still *any*
  noise, and the states that still read it are plan Fase 2B parts 2 and 4.
- **Position + radius.** A sighting sets a small radius; a noise one that grows with distance and
  with what it passed through (`SO_NemesisData` › *Creencia*). Evidence inside the grown radius is
  merged by inverse variance — the radius shrinks, which is the senses adding up — but **never below
  the newest noise's own radius** (D22, extended to every noise by Plan-Busqueda Fase 1): the sensor
  re-hears one continuous noise every 0.1 s, and folding those as independent witnesses is what let a
  run of footsteps pin the player to a locker door. Only a sighting anchors finer. Evidence that
  cannot be the same spot (outside it, or another floor: a merge would land in the slab) replaces
  it. With no evidence the radius grows at the player's top speed.
- **`BeliefAge` counts the player only.** A lead never keeps it young — that is what let a 30 s fire
  alarm hold chases and searches open. The walk towards a lead is held by its own rung, *sigue yendo
  hacia la pista* (`HasFreshLead`).
- **`HearsPlayer` means the player** (it used to read `HasAudioTarget`). Leads reach the ladder only
  through the focus (next section): *su atención está en una pista* (`FocusIsLead`).
- `IsAnchoredBySight` — what `TryGetBelief`'s `fromSight` returns — holds for 0.25 s after a
  sighting, so it no longer flickers while the player is both seen and heard (the two sensors tick
  on independent 0.1 s timers).
- `NemesisController` reads the facade too; it kept its own sight-first copy of the belief.
- Still to come: plan Fase 2B part 5, removing the per-state patches that worked around the old
  belief (parts 2–4 are built; see the plan's §9).
- `Sequence` goes up on every folded piece of evidence, roughly 10 times a second while the player is
  seen or heard. It is not "something new arrived": a consumer that re-targets on it re-targets every
  frame. Compare places ("same spot = update"), not sequence numbers alone.

### Nemesis: the focus (plan §17.4, Fase 2B part 4)

**`NemesisBelief` knows; `NemesisChoice` chooses what to follow.** The choice — a sibling added by
`ResolveSibling`, ticked right after the belief and before the ladder — keeps one FOCUS: the player,
a lead (a decoy, a Director pulse) or a glimpse. Every time something new comes in (the belief's
`Sequence`, its `LeadSequence`, a fresh glimpse once the meter is past the threshold — never because
a sensor is merely on) it asks `FocusArbiter` (pure, `WIRED.Nemesis.Logic`, `FocusArbiterTests`) the
§17.4 questions in order: sight switches at once; busy (breaking the radio, opening a spot at its
door) keeps; the same thing (the same decoy, the player again, the same kind within 3 m — but two
different decoys are never the same thing) updates without restarting anything; discarded (a decoy it
already checked while it still sounds) is ignored; a lead where it is already searching sums; under
the attention floor it is ignored; otherwise the new thing has to beat the current one by a margin,
against the commitment bonus of a fresh choice and "almost there".

- **The one repeat:** a lead still sounding that is not the focus is asked about again every 1 s. A
  decoy that never goes quiet (the fire alarm) does not move `LeadSequence`, so without it a lead
  that lost once — to a fresh belief, while busy, summed into a search — was ignored for as long as
  it sounded, however cold the belief got. The lead that IS the focus takes its age from the last time
  it was heard instead.
- **Letting go falls back on the player.** `MarkFocusChecked`, a glimpse or lead going stale, or a
  suspected spot dropping the lead leave the focus on the player while there is a belief — without
  the commitment bonus — not on "nothing": any Director pulse beat "0 + margin" and pulled a warm
  search out from under itself. "Nothing" only when there is no belief.

- **Value** = base (the player 1, radio 0.6, alarm 0.7, chains 0.45, other 0.4, glimpse 0.5) ×
  confidence (the evidence radius) × freshness (half-life 6 s) × the cost of getting there × the
  decoy's habituation (×0.6 per fruitless visit, for the session). All on `SO_NemesisData` ›
  *Elección*. "Almost there" never applies to the player's focus: a search circles the belief.
- **Who reads it.** The ladder, through `FocusIsLead` (22, appended): *su atención está en una pista*
  → Investigating, ABOVE the search budget — a lead that won the choice can pull it out of a cold
  search (case 31), and one that lost (habituated, or far while the belief is fresh) never moves it.
  It replaced *oye un señuelo u otro ruido* (`HearsLead`). The lift rung *para llegar hay que tomar
  el montacargas* asks `Not FocusIsLead`: it would otherwise ride towards the belief the choice just
  turned down. `NemesisInvestigatingState` walks to the
  focus and, on a switch, stops ~0.4 s turning to the new thing first ("it changed its mind"); after
  looking at a lead or a glimpse for the dwell it calls `MarkFocusChecked` (habituation, and the
  focus is let go). `NemesisDecoyBreaker` breaks the decoy that is the focus (`FocusDecoy`), not
  `FieldOfListening.LastHeardDecoy`, and is now installed by `ResolveSibling` (it was on no prefab).
- A hiding spot it suspects or knows outranks any lead: the choice drops a lead focus while one
  exists, which keeps the lead rung (above *sospecha de un escondite*) from sending it to the radio.
- `DecoyNoiseSource.Kind` (radio / alarm / chains / other) is read off the decoy component next to
  it, and `DecoyNoiseSource.Id` identifies it (`GetInstanceID` is obsolete in Unity 6.4).
- F9 row "foco": the focus, its value, how long ago it was chosen, and the last decision with its
  question number, e.g. `cambió: radio 0.36 > vos 0.28 [11]`.

**Shared suspicion (§17.3).** A SOFT player noise (emitter radius ≤ `SoftNoiseLoudness`, crouching;
not from a hiding spot) feeds `FieldOfView`'s suspicion meter the way a glimpse does
(`FieldOfListening.HeardSoftPlayerNoise` → `FieldOfView.NoteSoftNoise`), so a soft step and a glimpse
together cross the threshold sooner (case 26). A noise alone raises the meter only up to
`NoiseOnlySuspicionCap` (under 1: never a sighting) and never lowers it — clamping the whole meter
used to drop it the moment a glimpse ended and the steps went on.

**Hiding spots in the choice (§17.6, and the Nemesis half of Fase 2D).**
`NemesisHidingAwareness.ConsiderSpotsByMap(rolled)` (22/10, plan §19.5 E2; D38/D41): whenever Searching
chooses a place, the spots the possibility map holds value in are rolled once each per search, most
valuable first, against `SpotOpenRules.Chance` (pure, `WIRED.Nemesis.Logic`): a spot the player USED
by value × habit (`PlayerHabitTracker.OpenChance`, scaled by the spot's share up to
`SpotMapHabitFullShare`), a spot never used only from `SpotMapNeverUsedMinShare` of the map, with
`SpotMapNeverUsedChance`. The first that comes up becomes SUSPECTED ("lo usaste antes … y el mapa lo
marca") and the state walks over and opens it (case 39). A spot the map has cleared is not opened,
however used (case 40). Investigating no longer rolls spots (D41). R3, kept: until the first opening
by habit has happened (`CheckHidingSpots`, `HasRun`), used spots are not rolled unless the player is
within 12 m of the map's densest node and on its floor — one **gate** about the map, never a per-spot
filter against the player's real position (Plan-Busqueda Fase 1); a spot never used is not part of
the lesson and is not held back. `MarkRun` is called when a habit spot is OPENED (`Open`), not when it
is picked. A spot with no chance yet is not rolled: the map may close in on it later in the search.
The rolled set lives for a search (cleared on `EnterState`). And
D22's second half: a second noise from inside the same spot (a new burst after more than 1 s of quiet,
within 1.5 m + the ear's `LocalizationError` of the first, inside 60 s) makes the spot nearest to
where it was HEARD suspected ("volvió a sonar ahí") — possibly the next locker along.
Breathing counts: two breaths heard from ~2 m send it to open the door, which is D21's band where
holding your breath decides. The first noise is forgotten on `MarkChecked`, capture, respawn, or
seeing the player out in the open. Investigating tracks a suspected spot as its own source (`Spot`),
not as a glimpse, and swallows focus switches while walking to it.

### Nemesis: habits (plan Fase 3, and the spot memory of 2D)

`PlayerHabitTracker` (`Scripts/Nemesis/`, in the **Data** scene: `Singleton` + `ISessionResettable`)
counts what the player keeps doing to get away and remembers which hiding spots they use. It is
**director-side** (plan R4): it reads the real player and the real Nemesis, but all it may change is
*which* behaviours exist. Whatever acts on it aims with what the Nemesis sensed ("open the used spots
inside the area it is searching"), never with the tracker's knowledge of where the player is.
**Fase 3 counts and does not react:** nothing in the game reads an unlocked counterplay yet.

- **What is counted** (`EExploitKind`, append-only):
  - `EscapedWhileHidden`: a search ended without finding the player, within `NearbyRadius` NavMesh
    metres of where they were hiding. Counted once the stay becomes an escape (below), one per
    **hunt** outlasted, not when the search ends. A hunt lasts until the Nemesis is back in
    `Patrolling`, so searching, investigating a breath and searching again is one hunt. Hidden with
    no spot (the F10 *Hide* toggle) it counts at once.
  - `SameSpotReused`: an escape from a spot the player had already escaped from.
  - `ChaseStalled`: one per `NemesisChaseProgress` window.
  - `SafeZoneEscape`: a chase ended with the player in the Hub, and not in a capture. The capture flag
    is consumed at `ChaseEnded`, never reset at `ChaseStarted`: a grab from patrol raises the capture
    and the chase start in the same frame.
- **Escapes, not attempts (R1).** Hiding scores the spot's meter +1 when the stay ENDS (05/10,
  WIR-057: it used to be on the way in, so on a first hide the only used spot was the occupied one
  and the search's habit roll walked the Nemesis to its door). Everything else
  (the +1 of D23, the outlasted hunts, `SameSpotReused`) waits until the stay is an **escape**, which
  `HidingStayBook` (pure, tested) decides:
  - The Nemesis hunted nearby during the stay: `Investigating`/`Chasing`/`Searching` within
    `NearbyRadius` by NavMesh, sampled every 0.5 s; or a search ended near the spot.
  - The player walked out. A capture is not a way out: `PlayerStateManager.OnCaptured` disables the
    player *before* it raises the event the spot releases them on, so `IsDisabled` at `OnExited`
    says why. Neither is a cinematic (`CinematicState.IsPlaying`) nor the player going away with the
    level.
  - Then 5 s went by with no capture and no chase running. Walking out into the pull-out, or being
    seen leaving and caught in the chase, is being caught. The capture cancels the pending escape,
    and hiding again confirms it.
- **Keys and decay.** The meter is keyed by `SpotId`; a spot without one falls back to its GameObject
  name and logs a warning. Decay is lazy: computed on read from the time of the last raise. Counts
  hold for `HabitDecayDelayMinutes` before draining, so a count does not slip back under its
  threshold the moment it reaches it.
- **The arithmetic is pure and has its own assembly.** `HabitLedger`, `HidingStayBook`, the enums
  and `CounterplayRule` live in `Scripts/Nemesis/Logic/` (`WIRED.Nemesis.Logic.asmdef`, no reference to Assembly-CSharp),
  which is what lets `Tests/EditMode` test them. **Anything put in that folder has to stay pure:** no
  `HidingSpot`, no `SO_*`, no scene types. A test assembly cannot see Assembly-CSharp.
- **Tuning is `SO_CounterplayRules`** (`ScriptableObjects/Nemesis/`, assigned on the tracker).
  - Rows of *kind × threshold → counterplay*. The chance is 0.35 at the threshold, +0.1 per extra
    use, capped at 0.85.
  - The spot meter and `NearbyRadius`.
  - `CheckHidingSpots`, `PrioritizeSuspiciousSpots` and `BurnHidingSpot` have no row on purpose:
    they are answered per spot by the meter.
- **Read API** for plan §17.4 question 7 and Phase 6:
  - `GetSpotUsage`, `OpenChance`, `IsPrioritySpot`, `IsBurnable`.
  - `CollectUsedSpots(centre, radius, list)`: NavMesh distance, most used first.
  - `IsUnlocked` and `CounterplayChance`.
  - `HasRun` / `MarkRun`: the bookkeeping for R3, "the first run is witnessed".
- **Two events feed it.**
  - `NemesisEvents.OnSearchEnded(area, found)` is raised by `NemesisTelemetry` when the Nemesis
    leaves `Searching` for anything but `Traversing`. A search carried to another floor stays open.
    The area is the belief; found means it left for `Chasing` or `Catch`. A Nemesis switched off
    mid-search (the escape cinematic) keeps it open and reports it when it next leaves `Searching`.
    Leaving for `Investigating` is an end too, even to investigate the player's own breath: a
    listener that means "it gave up" has to tell the two apart.
  - `NemesisEvents.OnChaseStalled` is raised in `NemesisChaseProgress.Stall`.
- **Survives the capture and the checkpoint.** It is outside the rollback, which only restores
  `PuzzleStateManager`. New Game clears it.
- **Debug:**
  - F9 rows `hábitos`, `desbloquea` and `escondites`.
  - F10 section HABITS: *Log ledger*, *Clear habits*.
  - One console line per count and per hide (`logRegistrations`).
  - *Validate Navigation Setup* checks the rows.

### Nemesis: escalation (plan Fase 7)

`NemesisEscalation` (`Scripts/Nemesis/`, in the **Data** scene: `Singleton` + `ISessionResettable`)
makes the Nemesis sense further and patrol less predictably as the story advances. It is spec §7.2
with the three deltas the project decided: it counts **puzzles**, it **never touches speed**, and it
leaves the search time alone (plan D31).

- **The tier comes from a count.** `PuzzleStateManager.CompletedPuzzleCount` is re-read when a
  level's scene loads and on every completion, respawn, activation and Nemesis state change. It
  never tallies `OnPuzzleCompleted`: a checkpoint restore refills the set without the event, and a
  rollback lowers the tier with it.
  - **Only the area's puzzles, when it has some** (03/12). `NemesisZoneWake` hands the Nemesis its
    puzzle ids with its routes (`NemesisController.ReplaceArea` → `EscalationPuzzleIds`), and the
    count is then how many of those are completed. Zona 1 and Zona 2 share one scene and one
    session, so the plain count carried Zona 1's puzzles in and Zona 2 opened at the top tier. With
    no area ids (the testbed) it is `CompletedPuzzleCount`, as before.
  - The scene load is the one the route needs. It lands after the Nemesis's Awake and before its
    Start, and the Nemesis enters Patrolling, rolling its first cycle's route chances, **before** it
    raises `OnActivated`. The Nemesis is looked up in the scene that loaded, since on a Retry the
    old level's can still be alive.
- **It is permanent, through the baseline.** It clones `NemesisStateManager.AuthoredData`, applies
  the tier and hands the copy to `InstallBaseline`. Scale from the authored asset, never from the
  current baseline, or one tier compounds on the last.
  - With nothing lent, the copy is installed at once.
  - With the Director's loan out, `NemesisEvents.OnBaselineChanged` makes the Director rebuild the
    loan on top of the new baseline (`loanedFrom`), instead of waiting for it to end.
  - The asset itself is never written: Play-mode edits to a ScriptableObject persist in the Editor.
  - A new session (New Game, Retry) throws the copy away. A Retry resets with the old level still
    loaded, so a Nemesis that is still alive gets its authored asset back first: its senses never
    point at a destroyed asset.
- **What a tier moves** (`SO_NemesisEscalation`; the tier with the highest threshold reached wins,
  whatever the list order):
  - sight: `ViewRange`, and with it every range measured as a fraction of it (locker slats, under
    the table);
  - hearing: `NoiseRangeScale` **and** `ListenRange` together. `ListenRange` alone is only the cap, so
    walking noise (10 m) would never change. The Director's senses loan (`RefreshLoan`) scales both
    too (fixed 28/09, plan D32);
  - search persistence: `SearchQuietWindow` and `SearchHardCap`, at 1 in every default tier (D31);
  - route variation: a floor under `RouteReverseChance` and `RouteSkipWaypointChance`, never lower
    than authored.
- **Defaults:** base from 0 puzzles; ×1.1 sight and a 0.25 route floor from 2; ×1.15 sight, ×1.1
  hearing and a 0.40 floor from 3. The first puzzle is the one that wakes the Nemesis, so the spec's
  "module 1" is 0–1 puzzles (D33).
- **Pure part:** `EscalationTier` and `EscalationRules` in `Scripts/Nemesis/Logic/`, tested by
  `EscalationRulesTests`.
- **Debug:**
  - F9 row `escalada`.
  - F10 section *ESCALATION*: *Tier -* / *Tier +* / *Auto*. The testbeds have no puzzles.
  - One console line per installed tier.
  - *Validate Navigation Setup* reports duplicate thresholds and sense multipliers under 1.

### Nemesis: chase and search

**Chasing runs `NemesisPursuit`, not `destination = belief`.** Seek aimed at where the player
already was means arriving after they have left the next place too, so against someone running in a
straight line the Nemesis holds station instead of closing.

- **Prediction.** `NemesisPursuit.PredictAhead` projects the belief forward by
  `ChaseTimePrediction` along the observed velocity, and **keeps the dot guard**: if the lead point
  lands on the far side of the Nemesis — which is what happens when the player runs *at* it — it
  aims at the target instead of turning around and sprinting away. Only the chase predicts: since
  plan Fase 2B the search works off the possibility map and extrapolates nothing.
- **The velocity is OBSERVED** (`FieldOfView.LastKnownVelocity`, measured between sightings) and
  never read off the player's movement code. That is the difference between predicting and
  cheating, and it is what keeps changing direction the instant you break line of sight a real
  counterplay.
- **Route choice.** With the player out of sight, it scores patrol waypoints by: clear line of
  sight to the predicted point (the factor that produces flanking for free), being within
  `ListenRange` of the belief (so a footstep re-acquires you), path proximity to the last known
  position decayed by `BeliefFreshness`, and its own arrival time. It is a **roll, not an argmax** —
  always taking the single best vantage point is indistinguishable from knowing where you are. A
  detour must fit inside `ChaseDetourTolerance` of going direct, unless there is no complete direct
  route at all, in which case anything reachable beats standing against the wall.
- **The route choice does its own path query, not through `NemesisPathOracle`.** It is affordable
  because the replan is already throttled by `ChaseRouteReplanInterval`. The one oracle read the
  pursuit does make — is the last point it SAW the player still reachable — is safe only because the
  oracle now keys its answers on the target (22/09, WIR-018): it used to hold ONE answer on a timer,
  so whichever asker came first in an interval got the query and the other read it as its own — the
  ladder's "is the belief unreachable" answered with the route to the last-seen point, or the
  reverse, flipping the unreachable rung on a borderline path. A target that drifts less than
  `TargetMatchRadius` (2.5 m) reuses the answer, which keeps a moving belief at one query per
  interval.

**Searching decides WHERE off the possibility map** (Plan-Busqueda Fase 2b, 03–07/10; it replaced the
disc sweep of plan §18.5 A, 27/09, which replaced the patrol-waypoint roll before it — decision D24).
`NemesisSearchPicker` asks the map for its zones (`CollectZones`) and rolls one by
`SearchPickRules.Worth` = share ÷ (1 + seconds to walk there): never an argmax, and what the map has
cleared or cannot reach is worth nothing. `NemesisSearchingState` walks to it and looks around
(`SearchPauseTime`); evidence that moves the value re-picks, and the place it is heading to is kept
while it keeps a fraction of the value it had (`SearchPickRules`, pure, EditMode-tested).

- **The first pick out of a chase or a lift ride, and the one fresh evidence moves, is a visit OWED**
  (`SearchPickRules.TakesPart`, WIR-058): a far place needs only its share of the value, and the walk
  weighs in the roll instead of vetoing it. Heard from a catwalk, the area below is a long way round
  by the stairs and used to fall under the worth threshold ("revisó todo" on the spot).
- **The first pick out of a chase leans towards where the player was going**
  (`SearchMapChaseHeadingBoost`, `SearchPickRules.HeadingWeight`).
- **It goes to the evidence point itself first** when the evidence is precise, and not for the player's
  noise from inside a hiding spot (`NemesisBelief.LastEvidenceFromHidingSpot`, D22): that point is the
  locker door.
- **Its own trail is covered** and what it hears or sees is measured walking (see the possibility
  map): it does not turn back on the way it came.
- **A crossing does not spread the map** (D7, 22/10): while the body is on a lift or a drop the value is
  held, so it lands with what it knew when it set off and the first pick is a visit owed to the noise.
- **Without a map or a belief** it scatters `SearchSweepRadius` around itself.
- **Hiding spots are zones of the map too** (plan §19.5, E2, D38/D41): see *the focus*, hiding spots in
  the choice.

`SearchPauseTime` makes it stop at each point and look around before choosing the next, and it is
armed on ARRIVAL (it used to be armed when setting off, which left the first point without a pause
and had `IsPausing` — what `NemesisLookAround` reads — true all the way to the next point). That is
what makes a search **legible**: without it the Nemesis chains destinations and, from inside a
hiding place, none of it says whether it is closing in or has already written the area off.

**A search cools down; it does not expire** (plan §18.5 B, Fase 2B part 3). **It lasts until the
evidence stops** — the designer's rule since 03/10: "hasta que sienta que no hay más evidencias
nuevas del player", no duration and no budget. The rung "la búsqueda sigue tibia" reads the
predicate `IsSearchWarm` (20, appended), which reads `NemesisSearchingState.IsWarm` (pure rule:
`SearchCooling`, in `WIRED.Nemesis.Logic`, EditMode-tested). It used to be a fixed
`TimeInStateUnder(SearchTimeOut)`. The rules, in order:

1. **Minimum.** Under `SearchMinTime` (6 s) in the state, always warm. Keep it under the player's
   `maxHoldSeconds` (8 s), or running out of breath in a hiding spot is always fatal (D21).
2. **Cap — off as shipped.** `SearchHardCap` is 0: no cap. With one set, at the cap it goes cold
   however much it still hears, and a player it hears sends it to investigate. It used to be 30 s,
   which cut a search short while the player was still audible and bounced it Searching ↔
   Investigating.
3. **Looked everywhere.** Cold once nothing the map still holds is worth the walk
   (`SearchPickRules.TakesPart`, `SearchMapWorthThreshold`).
4. **Silence.** Otherwise warm while the silence is under `SearchQuietWindow` (8 s) × the quality of
   the last evidence: ×1.25 for a sighting, ×0.75 for a noise through a wall, a floor or a hiding spot
   (`NemesisBelief.LastEvidenceMuffled`). The silence (`NemesisSearchingState.Silence`) counts from
   the later of the last evidence about the player and the moment it got to the point that evidence
   came from, and does not run at all while it is still walking there: counted from the evidence
   alone, the walk to a far footstep ate the window and the search gave up on arrival (§18.9).

Two cases change the numbers:
- **The Hub.** Evidence from inside the Hub never renews the search (C5): footsteps heard through
  its door would keep the Nemesis camping outside until the cap. Leads never renew it (they do not
  move `NemesisBelief.Sequence`).
- **The investigation lasts until the evidence stops, too** (03/10). `IsInvestigationWarm` (21,
  appended), read off `NemesisInvestigatingState.IsWarm`, is warm the WHOLE walk to what it sensed —
  only a destination with no path ends it — and, once there, while the silence since the later of the
  arrival and the last evidence (belief, or the glimpse it walked to on the muffled window) is under
  the window. It holds the walk ("sigue yendo hacia lo que sintió", which used to drop the walk
  `InvestigationTimeOut` after the last evidence wherever the Nemesis was) and, after the look-around
  (`InvestigationDwellTime`), turns the investigation into a search ("investigó lo que sintió y sigue
  tibio", D26) that runs on the same silence rule. A lead keeps the plain gate (belief younger than
  the window): a decoy found empty says nothing about the player. With a cap set, the escalated search
  gets a fraction of it (`SearchEscalatedCapScale`); Searching knows it was escalated from
  `StateManager.PreviousStateKey`.
- **What Investigating walks to.** A lead it is focused on, a glimpse, or — for the player — the
  BELIEF, never the raw noise (plan §17.3: "va a la posición de la creencia o del vistazo, no al
  último ruido"): the belief has already folded that noise in with what it saw, and the ear's point is
  only where the ear placed it (Fase 1). Newer evidence of the player re-aims it once the retarget
  interval allows. On ENTERING it first stops and turns until it faces what brought it there (max
  1.5 s), then walks: legible ("se frena y gira hacia el ruido"), and a presence felt behind it gets
  looked at with its eyes instead of being backed into.

The Director lends different window and cap values through its loan on `SO_NemesisData`
(persistence), so the state reads them fresh every frame. `SearchTimeOut` stays: it is still the
memory of a known hiding spot (`NemesisHidingAwareness`). F9's "búsqueda" row shows "tibia s/ventana",
"tope", and "se enfrió" or "revisó todo".

### Nemesis: node movement vs free roam

**Two ways of getting around, and which one a state uses is now explicit.**
`NemesisStateManager.MovementOf` is the table; `CurrentMovement` is on the debug HUD next to the
state name.

- **Node-bound** (`Patrolling`, `Traversing`) — the waypoints *are* the route, walked in the order
  the designer authored them.
- **Free roam** (`Chasing`, `Searching`, `Investigating`) — anywhere on the NavMesh, with the
  waypoints demoted to hints. `NemesisPursuit` already worked this way; `Searching` did not.

The distinction used to be implicit, readable only by opening each state to see what it assigned to
`NavAgent.destination`, and `Searching` had drifted onto the wrong side of it without anyone
deciding that: `PickSearchTarget` rolls over graph nodes and reaches the free NavMesh only down an
error path, so **a room with no waypoint inside it was a room the Nemesis could not look in**,
however plainly it had just watched you walk into it.

**Where the search goes is the possibility map's call** (see *Nemesis: the possibility map* and *chase and
search*). `NemesisFreeRoam`, the disc sweep that was the whole search from 27/09 to 03/10, is gone, and
so are its "entered room" priority and its swept-memory list: what it looked at is cleared on the map
itself, and "looked everywhere" is "nothing left is worth the walk". Two of its rules survived:

- **A noise from inside a hiding spot marks the area, not the door** (plan D22):
  `FieldOfListening.HeardNoise.FromHidingSpot` widens the belief radius by
  `BeliefNoiseHidingSpotFactor` (×2), so the area it seeds covers the room instead of the door.
- **It walks to the evidence point only when the point means something** (Plan-Busqueda Fase 1,
  WIR-057): a sighting, or a noise whose evidence radius is at most `SearchPreciseNoiseRadius`. Any
  vaguer noise is searched around without visiting the point, which for a run that ends in a locker is
  the locker door. `NemesisSearchingState.MayVisit` is the rule; F9's `creencia` row prints it as
  `ancla: vista / ruido preciso / zona`.

`SearchPauseTime` and the map tunables (`SearchMap*`) are the knobs; `NemesisGizmos` draws the map
(`drawPossibilityMap`), the pick (`drawSearchPick`), the belief's radius (`drawBelief`) and, over each
hiding spot, the share of the map inside it. F9's "búsqueda" and "mapa" rows show the same numbers.

**Level-design consequence worth knowing:** a room with no waypoints used to be one the Nemesis could
not search, an accidental difficulty valve. The map has no such limit, so rooms that played as safe need
re-testing.

### Nemesis: generated sweep points

**One waypoint can mark a room the Nemesis actually prowls.** Before this, a cúmulo's sweep was its
member waypoints and nothing else, so a room marked with a single waypoint produced a tour of one
stop: walk to it, tour exhausted, leave. Getting a room swept meant hand-placing four or five
markers that said nothing the first one did not.

`WaypointSatellites` (0 = off) generates that many points on the NavMesh within
`WaypointSatelliteRadius` of each waypoint, at **graph build time** — `NemesisRouteGraph.BuildSatellites`,
after `BuildClusters`. Build time and not per visit because each candidate costs a path query, and
because a point that moved every visit could not be drawn, tuned or compared between sweeps;
variation comes from the tour shuffle instead. Reachability is tested **from the waypoint**, whose
island is already known, so the answer does not depend on where the Nemesis happens to be standing.

**They are not graph nodes, and that is the whole design.** Promoting them would have pulled them
into the cluster centroid and weight (silently re-aiming the zone the director bias targets), the
per-waypoint patrol roll, the pursuit's detour candidates, the search's interception (removed on
27/09), and the sensed
trail — and multiplied `AssignComponents` (a path query per node) and `FindDensestUnassigned` (N²)
by the satellite count. One authored waypoint still means one node everywhere the Nemesis *reasons*
about the level; it means a small area only when it comes to *walking* it. `BuildSatellites` runs
after `BuildClusters` specifically so the centroid/weight independence is structural rather than a
rule someone has to remember.

The tour is now `TourStop { Node, Position, IsSatellite }`: the chain of waypoints is still a greedy
nearest-neighbour walk, then `ExpandTour` drops each waypoint's generated points in **immediately
after it** — interleaved, so the sweep stays local (arrive, look around, move on) instead of walking
the zone twice. `ClusterMinWaypoints`/`ClusterMaxWaypoints` now budget **stops**, not waypoints;
budgeting by waypoint would walk two of an eight-stop zone and call it swept, which is what the
feature exists to fix.

`NemesisController.CurrentWaypointPosition` is the destination now, not `CurrentWaypoint.position`
— the Transform stays the handle for "which authored waypoint is this" (warnings, validator, gizmos)
but cannot express a point with no marker. `currentStopPosition` is an offset cleared in `AdoptNode`,
so it can never outlive the sweep that produced it.

`NemesisSetupValidator` reports the multiplier as a note: the generated points are runtime positions,
not GameObjects, so they appear in no hierarchy and no search, and a designer watching the Nemesis
walk five points around their one marker otherwise has no way to find out where the other four came
from. Gizmos draw them as small spheres in the tour, distinct from the ringed authored waypoints.

**`WaypointSatellites` at 0 restores the previous behaviour exactly**, not approximately: a zone whose
waypoints have no generated points comes out of `ExpandTour` identical to the chain that went in.

### Nemesis: zone gravitation (director bias)

**`ZoneBiasUsesRealPlayer` reads the player's live transform.** It is the one place in the system
that decides where to go from something the Nemesis did not sense, and it is deliberate.

`RoutePlayerBiasStrength` could never do what it was asked to: it is gated on
`TryGetPlayerBeliefPosition`, which returns false until the player has been seen or heard **at least
once**, and is then scaled by `BeliefFreshness`, which decays to nothing over `BeliefMemoryTime`. On
a cold patrol the bias was exactly zero, so "make it tend towards the player" could not be fixed by
raising a number that was being multiplied by zero.

What keeps it from reading as omniscience is that it is coarse in three separate ways: it weights
**zones only** and never individual waypoints (the per-waypoint roll still runs on the belief), the
weight is a **roll and not an argmax**, and `ZonePlayerBiasFalloff` is wide enough to say "your side
of the level" rather than "your room". It is **not** scaled by `BeliefFreshness` — it descends from
no sighting, so there is nothing to go stale.

It also decides the `KeepClosest` prefilter's anchor in `PickCluster`, which is not cosmetic: the
prefilter drops candidates *before* any weight is computed, so keyed on the belief alone the
player's zone is discarded in exactly the case the bias exists for.

`RouteReplanInterval` was lowered 25 → 12 s. That replan is the one moment the player bias runs
without `ClusterNeighbourBias` competing against it (`BeginPatrolCycle` passes
`applyNeighbourBias: false`), so at 25 s the gravitation was barely perceptible.

**Off while it would cheat the most** (Plan-Busqueda D40): `TryGetZoneAnchor` ignores the real
position while the player is hidden, during a hunt (Chasing, Searching, Catch) and for
`HuntGraceSeconds` after it (`NemesisController.IsInHuntOrGrace`, fed by
`NemesisEvents.OnStateChanged`). That is exactly when the post-search patrol used to keep circling
the locker the player was in. F9's `presión` row says which of the two switched it off.

### Nemesis: the possibility map (Plan-Busqueda Fase 2)

**`NemesisPossibilityMap`** (a facade sibling, added by `ResolveSibling`, ticked after the belief and
the hiding awareness) keeps "how possible is it that the player is here" over a graph of the level —
Damián Isla's occupancy maps. The belief knows where it sensed the player; this says where they can be
now. The search, the hiding spots and the post-hunt patrol decide off it; the gizmo and F9 are how it is judged.

- **The graph** (`NemesisPossibilityGraphBuilder`, once per level load): the Nemesis agent's NavMesh
  triangles rasterised every `SearchMapNodeSpacing` m, one node per floor per column, linked to
  neighbours when a NavMesh raycast between them is clear — so value never crosses a wall. One node
  inside each hiding spot off its approach point; the freight elevator as one long edge behind a gate
  that follows `ElevatorPower` (the player cannot ride a dead lift); doorway nodes of a safe zone are
  drains — at the Hub's own floor (not a catwalk over a tall volume), with nothing but a
  `DoorInteractable` between them and its inside on the eyes' obstacle mask. Drops are not edges
  (D9). The build logs its node count and time to the Console. Measured 02/10 in batch mode: testbed
  517 nodes / 13 ms / 1 doorway; Zona1 1695 nodes / 25–31 ms / 2 doorways; a tick without clearing
  costs ~0.03 ms.
- **The rules** (`PossibilityMap`, pure, in `WIRED.Nemesis.Logic`, tested in `PossibilityMapTests`):
  a sighting seeds a point with the observed heading; a noise seeds the area of its (perceived)
  position ± evidence radius, half the map's prior inside it and half even — hearing the same thing
  twenty times never sharpens it. **Both are measured walking** (07/10, WIR-062): the nodes within
  reach along open edges of a start node, never a disc in plan view (`CollectAlongEdges`, a small
  Dijkstra). The facade picks that start node as the nearest one a `NavMesh.Raycast` from the evidence
  reaches, so a point against a thin wall does not start in the next room. The value spreads along
  edges at `SearchMapSpreadSpeed`, faster along the heading for `SearchMapHeadingDuration`
  (`SearchMapHeadingBias`). What it looks at it clears: floor nodes in its cone within the range the
  eyes are really using (`FieldOfView.EffectiveViewRange`, held/hunt included) ×
  `SearchMapClearRangeScale`, with line of sight to `SearchMapProbeHeight` (a crouching player) over
  the node, plus whatever is under it; skipped while it sees the player. A closed hiding spot is
  cleared only by `NemesisHidingAwareness.Open` (`SpotOpened`). Doorway drains move value into a sink
  ("went into the Hub", C5) that never leaks back. Then everything, sink included, renormalises.
- **The trail** (07/10, WIR-062, "la salida que él mismo estaba tapando"): while it chases, searches or
  investigates, the facade records where it walks for `SearchMapTrailMemory` s (4) and blocks the
  floor nodes within `SearchMapTrailRadius` (2 m) of it (`PossibilityMap.Block`). A blocked node takes
  no inflow and a noise's area does not reach through it; blocking clears nothing (what is there may
  leave). New evidence wipes the trail within its own doubt (at least one node) before seeding: a
  player heard behind the monster is behind it. Rebuilt every tick; 0 in either value switches it off.
- **Seen in** `NemesisGizmos` › `drawPossibilityMap` (off by default: heat tiles, the cleared cone at
  its live range, the trail and its blocked nodes as grey squares, a line to the likeliest place) and
  F9's `mapa` row (share on its floor, likeliest place and its share within 4 m, spread as m², Hub and
  hiding-spot shares, nodes cleared last tick and the clear range, nodes the trail blocks).
- **Read by** the search (value ÷ (1 + time to get there), cooling as "nothing left is worth the
  walk"), the hiding spots (value × habit, D38/D41) and, after a hunt, the cluster patrol
  (`PatrolMapValue`, plan §19.5 E3: a zone holding value is up to `PatrolMapValueStrength` times likelier,
  only while hunting or in its grace and never over a Director pressure). It is held still while the body
  is on a lift or a drop (D7).

### Editor tools

All under `Tools/`:

| Menu item | What it does |
|---|---|
| `Nemesis/Validate Navigation Setup` | Reports mismatched layer masks and geometry outside the bake |
| `Nemesis/Validate Ladder` | `NemesisLadderValidator`: compares `SO_NemesisPriorities.asset` rung by rung with `BuildDefaultLadder()`, and replays the real rungs over scripted predicates so a rung change that makes two states hand the Nemesis back and forth shows up without playing. The hysteresis and thresholds are `NemesisDecision`'s own (`IsInsideDwell`, `IsHeldBack`, `ResolveThreshold`). A scenario that fails on a bug the plan already lists carries a `KnownIssue` and reports as a note; it becomes a problem the day it passes, so the mark comes off with the fix. Also runs inside *Validate Navigation Setup* |
| `Items/Validate Interactable Highlights` | Finds interactables with no proximity highlight, and highlights whose material has no `_TintIntensity` / `_EmissionIntensity` — a silent no-op the inspector cannot show |
| `Player/Setup Capture Grab` | Rebuilds the player's `Grabbed` clip and state, measures the grab's distance off the Nemesis's arms into `SO_CaptureGrabConfig`, and wires the Player prefab. See *The grab* |

Custom inspectors live in `_Project/Scripts/Editor/`: `SO_MovementEditor` and `SO_CameraConfigEditor` draw
to-scale diagrams and live verdicts on top of `PlayerDiagramGUI`, a small shared IMGUI kit
(`Canvas`, `Bar`, `Verdict`, `Line`, `VMeasure`) with the project palette — green = healthy,
red = penalised, amber = warning. Reuse it for any new authoring inspector rather than starting a
new drawing helper.

**Id fields are dropdowns, not text boxes.** Three `PropertyAttribute`s in `_Project/Scripts/Attributes/` turn
a bare string into a list of the ids that actually exist, each with a drawer in `_Project/Scripts/Editor/`:

| Attribute | Drawer | Lists |
|---|---|---|
| `[PuzzleId]` | `PuzzleIdDrawer` | every `puzzleId` declared by the five puzzle SOs (collected by type NAME — they share no base class) |
| `[SoundId]` | `SoundIdDrawer` | every `SO_SoundData` id, grouped into submenus by `SoundCategory` |
| `[PressureZoneId]` | `PressureZoneIdDrawer` | every `NemesisPressureZone` id in the open scene(s) |

All three exist for the same reason: these ids are matched by **string** at runtime, and a typo does not
fail — it produces a gate that never opens or a sound that never plays, with nothing in the console.
All keep two escape hatches that are as load-bearing as the list: `(vacío)` to clear the field
(most of these are optional), and `(escribir a mano…)` for an id whose asset does not exist yet. A
value that matches nothing is shown with a `⚠ no existe` marker and **kept** — never silently
snapped to the first entry, which would rewrite wiring nobody asked to change.

`SoundIdDrawer` mirrors `SO_SoundData.Id`'s fallback to the **asset name** when the `id` field is
blank. Reading only the serialized field would omit exactly those sounds from the dropdown: present
at runtime, invisible in the inspector.

Add `[SoundId]` to any new string field that names a sound, and `[PuzzleId]` to any that names a
puzzle. The nine `[SoundId]` fields today are on `PickUpInteractable`, `SocketInteractable`,
`ElevatorCallPanel` (x2), `ElevatorRideButton` (x2), `SO_ItemCategoryConfig` and `SO_DoorData` (x2).
The `[PuzzleId]` ones are on `Checkpoint`, `NemesisRoute`, `NemesisController`, `SO_DoorData`,
`ModuleData`, `SO_ContainerData`, `SO_SocketData`, `SO_ValveData` and `ArchitectPuzzleTrigger`.

Two different jobs hide behind "names a puzzle", and only one of them takes the attribute. A field
that **declares** an id — `puzzleId` on the five `SO_*PuzzleData` assets — is the source the
dropdown reads, so it stays a plain string; those five type names are the list at the top of
`PuzzleIdDrawer`, and a sixth kind of puzzle asset has to be added there or its ids never appear in
anyone's dropdown. A field that **references** one gets `[PuzzleId]`. Getting that backwards gives
you a dropdown offering the value you are trying to define.

Scene gizmos worth knowing about: `NemesisGizmos` (every `SO_NemesisData` range, drawn to scale
with its metre value), `NemesisRoute` (waypoints and the route polyline), `InteractionRangeGizmo`
(the interaction SphereCast's real reach), `NemesisElevatorLink` and `ElevatorCallPanel`. All of
them use `OnDrawGizmos` rather than `OnDrawGizmosSelected` **on purpose** — a selected-only gizmo
is invisible in Prefab Mode, which is where tuning happens — and they read their values from the
ScriptableObject, never from a local copy that could drift from what the game actually uses.

### Layers

Four layers carry meaning. Everything else in the project is decoration.

| Layer | Holds | In the NavMesh bake | Blocks line of sight |
|---|---|---|---|
| `3 Ground` | floors, stairs, landings | yes, walkable | yes |
| `11 Wall` | walls, columns, door headers | yes | yes |
| `12 Props` | loose props, pipes, visual mass | yes, as **Not Walkable** | yes |
| `0 Default` | ceilings, everything unclassified | **no** | yes |

Two rules follow from that table, and both were learned the hard way:

**`Default` is deliberately outside the bake.** This project keeps ceilings there, and a ceiling
that goes into the bake comes out as a perfectly walkable roof. `Props` exists precisely so props
can be baked without dragging the ceilings in with them.

**Four separate systems ask "what is solid?" and they must all give the same answer** —
`FieldOfView.obstacleMask`, `FieldOfListening.obstacleMask`, the camera's
`CinemachineDeoccluder.CollideAgainst`, `SO_InteractionManager.blockingLayers`, and
`PlayerStateManager.obstacleMask`. They drifted apart once and every symptom looked like a
different bug: the Nemesis walked through props, the camera clipped through floors, the player
interacted through walls, and item highlights lit up across the level.

A mask that is wrong does not fail — it quietly does less. `Tools/Nemesis/Validate Navigation
Setup` turns that into a console message; the fix is done by hand. **It does not rebake the
NavMesh** — the mask decides what goes into a bake, it does not trigger
one. Navigation window ▸ Bake, by hand, afterwards.

### Freight elevator

`MovingPlatform` is the cabin, `NemesisElevatorLink` is the static root that owns the `NavMeshLink`
and measures the shaft, `NemesisElevatorUser` performs the crossing for the Nemesis, and
`ElevatorCallPanel` is the player's call button — one per landing, which is what stops a player who
rides up and steps off from being locked out of that floor.

**Power (WIR-063).** `ElevatorPower`, on the `MontacargasRoot` prefab next to the link, is one bool per
shaft — the `PoweredLightSwitch` pattern: set when `powerPuzzleId` completes (with the Start catch-up),
dropped again by a respawn whose rollback un-solves it, tickable by hand to test. Until then the call
panels go dark (`noPowerColor`) and the ride button refuses too, both showing `noPowerInfo`. The prefab
ships with the id **empty, which means always powered**, so the testbeds keep a working lift; Zona1's
instance sets `sp1_panel_electrico`, the puzzle the light switches wait for (F3 completes it in Play).
Only the player's controls read it: the Nemesis calls `MovingPlatform.RequestRide` directly.

The platform can be **claimed** (`TryClaim`/`ReleaseClaim`/`IsClaimed`). `NemesisElevatorUser`
holds the claim for the whole attempt, from before it starts waiting until its `finally`. That is
what stops a panel press from stealing a ride the monster has already committed to, and what stops
`autoReturnToBottom` from setting off under a Nemesis that is still walking aboard. A panel refuses
while the platform is claimed rather than queueing the call.

When the Nemesis gives up on a shaft it must call `ActivateCurrentOffMeshLink(false)` — **not**
`CompleteOffMeshLink()`, which reports the crossing as done and teleports it to the other floor for
free. It then shelves that elevator for `SO_NemesisData.ElevatorAbandonCooldown` seconds; without
that the agent is still standing on the link and restarts the same doomed wait on the next frame,
forever, with the stuck watchdog suppressed by the traversal.

**The agent is still ENABLED while it waits for the cabin**, and that window can run twenty seconds.
It is only switched off once boarding starts. Two bugs lived in that gap and both had the same
cause — nothing had told the agent to stop:

- `NemesisTraversingState` re-issued `destination` every frame at a point on the far side of the
  shaft. An agent asked to keep going while it sits on an off-mesh link it may not auto-traverse
  grinds along the link direction, which points straight through the shaft wall, because that is
  what the link is for. It is not that the Nemesis ignores the wall; nobody had told it to stop
  walking at it.
- The gait stayed `Running` from `Traversing.EnterState`, so it sprinted on the spot at the landing.

`NemesisElevatorUser.HoldStill(true)` now stops the agent, zeroes its velocity and drops the gait to
`Idle` before the wait, releasing on boarding and again in the `finally` so no early return strands a
frozen agent. `NemesisTraversingState` skips writing `destination` for the whole of
`IsUsingElevator`, not merely while `agent.isOnOffMeshLink` — `IsAgentReady` does **not** cover that
window, and the link is only one of the stages where something else owns the body. (The other one
cost a bug of its own: with boarding now agent-driven, a destination re-issued here every frame
walked the Nemesis back out of the lift it was boarding, one frame at a time.)

**The gait is now derived from the body, not just declared.** `SetGait` still says what the Nemesis
is *trying* to do; `NemesisStateManager.TickLocomotionAnimation` says what it is *actually* doing,
and drops the animator to Idle when a Walking/Running gait has produced no **flat** movement for
0.15 s. Flat because the lift ride is five metres of pure vertical travel with the body carried by
the platform, and counting that as movement plays a walk cycle for the whole ascent — the same bug
wearing the opposite sign. This retires "sprinting on the spot" as a class of bug rather than at one
call site: the cabin wait, a door being swept open and an agent stopped against geometry all used to
produce it independently. Teleports (a Warp, a spawn) are detected by step size and reset the sample
instead of registering as a sprint.

Two follow-ups from the 22/09 pass (WIR-024). The half second of benefit of the doubt after a new
gait order is granted only when **setting off** from Idle/Grabbing: every state runs at its own speed
(chase 3, search and patrol 2.75, investigate 2.5), so each transition used to count as a new order
and re-arm it, and a Nemesis traded between states while wedged was never judged at all. And the two
states that steer continuously (Chasing, Traversing) send their destination through
`NemesisStateManager.SteerTo`, which re-sends only when the target has really moved (0.5 m far away,
down to 0.15 m at arm's length, plus once a second as a safety net). Re-sending every frame restarted
the path request each time — pathPending blurred the arrival test, which flipped Chasing's gait
Idle/Running around every frame, and a long route across floors could stay on Unity's quick partial
path. `WarpTo` calls `ForgetSteering` so the first frame after a teleport always re-sends.

**Generated links are off-limits.** Anything that is not a lift is crossed by
`TraverseSimpleLinkAsync`, a straight-line lerp of the transform, and Zona1's surface still bakes
with *Generate Links* on: dozens of generated jump links ran straight through the box room's
pillars, so the Nemesis walked through them, and each crossing raised `IsTraversing` and parked it in
`Traversing` for up to `ElevatorCommitTime` with no chase feedback. `NemesisLifecycle.ApplyMovementTuning`
clears the built-in `Jump` area (where Unity puts every generated link) from the agent's mask before
publishing it to `NemesisNav.AreaMask`, so the oracle and the route graph stop counting those links
too. It is Plan-IA-Stalker D10 taken on the agent's side; turning *Generate Links* off and rebaking
is still the real fix, and authored links (the lift's Walkable/Forklift, the drops' own
`NemesisDrop`) are untouched.

### The cabin has a NavMesh of its own

`ElevatorCabinNavMesh` — built at runtime, auto-added by `NemesisElevatorLink`, no scene wiring.

Before it, boarding was a `Vector3.Lerp` from the landing to the ride point with the agent switched
off, and that line passes through the `ElevatorLandingBarrier` and the shaft wall. Nothing was
ignoring the wall; a lerp has no opinion about geometry. Two Unity facts do the work:

- **A `NavMeshSurface` follows its transform.** The package re-adds its data instance whenever the
  transform moves (`NavMesh.onPreUpdate` → `UpdateDataIfTransformChanged`), so a surface parented to
  the cabin travels with it for free.
- **Separate surfaces do not connect to each other.** Two NavMesh instances that merely touch are
  still two islands; the only bridge is a `NavMeshLink`. Hence one short landing↔cabin link per
  landing, live only while the cabin is parked there — the same rule `ElevatorLandingBarrier` uses,
  polled for the same reason (arriving is only one of the four ways the cabin's whereabouts change,
  and it is the only one that raises an event).

The surface is collected by **Volume** and not by Children, because the volume is the one collect
mode that ignores the transform's scale — and this project's cabin is scaled 4.57 x 1 x 4.45.
Collecting children off a scaled transform is how a cabin ends up with a floor several metres wider
than itself. Its layer mask defaults to the cabin collider's own layer (`Interactable` here), which
is deliberately outside the level bake: nothing should bake a floor that moves.

While the cabin travels, the surface **and** both links go off. That is not thrift: the package
moves navmesh data by removing and re-adding it, so an agent standing on a moving island loses
`isOnNavMesh` every frame and its path with it, and a live link whose far end is climbing the shaft
is an invitation to walk into thin air. The ride itself is unchanged — agent off, body carried by
`MovingPlatform`. What the cabin's mesh makes solid is the two ENDS, which is all boarding needs.

Boarding and stepping off are therefore ordinary paths now (`WalkAboardAsync` / `WalkAshoreAsync`).
`WalkAgentToAsync` borrows three agent settings and hands them back in a `finally`:
`stoppingDistance` (the pursuit value of 1.5 m stops the Nemesis on the landing, not inside a 4.5 m
cabin), `autoBraking` (off globally, for patrol flow), and `autoTraverseOffMeshLink` (off since
`Awake` so lifts can be driven by hand — but the boarding link is a step through an open doorway,
and `NemesisElevatorUser.Update` returns early while a traversal is in flight, so nobody else would
ever cross it). **A partial path counts as failure**: it means the agent stopped at the nearest
point it could reach — against the barrier, typically — where `remainingDistance` falls to zero and
reads exactly like having arrived.

The shaft link is **suspended** for the duration of a crossing
(`NemesisElevatorLink.SetShaftLinkActive`), and restored unconditionally in the `finally`. Getting
the agent off that link is what makes the walk possible at all; leaving it suspended would delete
the lift from every future route query and quietly cost the Nemesis the ability to change floors.

**Stepping off a link without crossing it is a warp** (`LeaveCurrentLink`): onto the near end
(`currentOffMeshLinkData.startPos`), and only then `ResetPath`. Never `ResetPath` or
`CompleteOffMeshLink` while the agent is ON a link: `CompleteOffMeshLink` crosses it by definition,
and `ResetPath` completes it too, per Unity's docs. Until 28/09 every step-off went through
`ResetPath` and landed the Nemesis on the other floor. The walk aboard then ran on the wrong floor for
the full 12 s, and the fallback lerp flew the body through the slab and the walls: 30+ s in
`Traversing`. The same helper serves abandoning a lift, the cooldown nets and `AbortDrop` (D30), so
all of them had the bug. `WalkAboardAsync` now also checks that it is still on the landing's floor
(`WrongFloorAfterStepOff`). A plain link crossed by hand (the cabin's doorway, on an ordinary
path) releases the `Traversing` commitment like a ride (`HasJustEndedRide`). Before that, the
commitment held it 12 s.

The hand-driven lerp is **kept as a fallback**, decided once per trip (`boardByWalking`) rather than
per leg — boarding on foot and stepping off by hand would leave the body somewhere the other half of
the traversal does not expect. A bake that produces nothing says so and boarding reverts to crossing
the wall: ugly, but it still crosses, and a Nemesis that cannot change floors at all is worse.

**A crossing is abandoned when the player is reachable without the lift.** `IsUsingElevator` is an
interrupt in the ladder and spans the whole attempt, cabin wait included — up to twenty seconds
during which nothing the senses report can change the Nemesis's mind. That is correct while it is
riding and absurd while it is standing at a landing with the player in front of it, and it is where
"I got on the elevator with it and it ignored me" came from. `ShouldAbandonForPlayer` cuts the
pre-boarding waits short when the player is visible **and**
`NemesisDecision.RouteToBeliefCrossesFloors` is false. Visibility alone is deliberately not enough:
a player one storey up, visible through the shaft opening, is the exact case the lift exists for.
The question is never asked once the body is aboard — stepping off mid-shaft is a fall, and the grab
rung already outranks the crossing, so a player who rides up with it can still be caught.

**Two ladder rungs exist purely to keep the FSM from re-deciding mid-trip.**
`RouteToBeliefCrossesFloors` is measured from wherever the Nemesis is standing *right now*, and
walking towards a landing changes that path continuously — near the doors it flips outright, because
a route computed from a point already on the link no longer counts as crossing it. Each flip is a
real transition, and a machine that transitions never runs `UpdateState`, so it bounced
`Traversing`/`Searching` several times a second and never finished the walk.

- `esta cruzando el montacargas` (`IsUsingElevator`, an **interrupt**) — while
  `NemesisElevatorUser` is driving the body, the FSM says `Traversing` whatever the route verdict
  thinks. It is not a sensor that can flicker; it is a fact about who owns the body.
- `ya se comprometio con el montacargas` (`InState(Traversing)` + `TimeInStateUnder` +
  `BeliefAgeUnder`, both on `ElevatorCommitTime`) — the rung below can only *enter* the state, not
  hold it. Once committed, the approach runs on its own clock instead of being re-justified every
  frame. **Trade-off:** it holds for up to `ElevatorCommitTime` even if the route stops crossing
  floors. Lower that number if it feels sticky; the capture rung is an interrupt above it, so a grab
  still works. A finished trip releases it on the spot, whether a ride or a drop (`HasJustEndedRide`
  / `HasJustEndedDrop`, through `HasGivenUpOnElevator`): the commitment is for the approach, not for
  after arriving.

### Drops between floors (plan §15, Fase 8)

> **Planned / not implemented (code not in the repo as of 2026-12-25).** None of the types and
> members this section names exist under `Assets/`: `NemesisDropLink`, `TraverseDropAsync`,
> `ApplyDropAreaCost`, `isDropping`, `NavRoute.CrossedDrop`, `HasJustEndedDrop`, `DropPath.cs`
> (`DropArc`, `DropPath`, `DropTuning`, `EDropKind`), `EDropPhase`, `PlayTraversal`, `PlayDropCue`,
> `SO_NemesisData.dropLinkCooldown`, `RestoreSuspendedDrops`. What follows is the design, kept for
> when it is built; do not read it as a description of the current code.

`NemesisDropLink` marks a one-way way down (a hole in the floor, a broken railing, a catwalk edge)
and owns its `NavMeshLink`, configured in `Awake` from two child transforms, `TopEdge` and
`BottomLanding`: one way, on the `NemesisDrop` area (index 5), and with **no cost override**. A
positive `costModifier` would replace the area cost, and the area cost is what
`NemesisStateManager.ApplyDropAreaCost` moves per state (2 while hunting, 20 on patrol; D11). It
mirrors `NemesisElevatorLink`, down to the static `Active` list `NemesisNav` needs to recognise a
drop among a path's corners.

The crossing is a third branch of `NemesisElevatorUser` (`TraverseDropAsync`), never a second
component watching `isOnOffMeshLink`. Its phases (plan §15.3) are align, look (the growl: the tell),
take off (Hop) or turn and hang (Hang), fall along a `DropArc`, land (impact) and recover. The agent
stays **on the link** throughout, and the landing closes it with `CompleteOffMeshLink`, like a plain
link. The only warp is the rescue for a drop cut short in the air (a respawn), through `WarpTo`.

- `isDropping`, from leaving the floor to the end of the recovery, stops a capture from cancelling
  the crossing (as `isRiding` does) and makes `CanReachPlayerNow` false. It never grabs in the air
  or on landing.
- `NavRoute.CrossedDrop` makes a route down a drop count as crossing floors, so `Traversing` holds
  the approach as it does for the lift. The two ends have to be consecutive corners, top then
  bottom: a drop's ends are a metre or two apart in plan, and a path past both by the stairs did not
  use it.
- **The commitment ends with the drop (D29).** A drop is crossed well inside `ElevatorCommitTime`,
  and `ya se comprometio con el montacargas` kept the Nemesis in `Traversing` after landing.
  `HasJustEndedDrop` is folded into the facade's `HasGivenUpOnElevator` for 0.5 s. That rung already
  asks it, so there is no new predicate and no ladder change. Since the 27/09 playtest a completed
  lift ride does the same (`HasJustEndedRide`). The ride eats most of the window but not all of it,
  and a noise from below the shaft sent the Nemesis straight back into the cabin.
- **It gives a drop up for a player up here (D30)**, while it looks or takes off. This is measured by
  height (is the belief closer to the top or to the landing?), not by the route verdict, which flips
  when measured from a point on a link.
- A drop used or given up is suspended for `SO_NemesisData.dropLinkCooldown` (8 s) through
  `activated`, and only `RestoreSuspendedDrops` or `OnDisable` brings it back: the same rule as an
  abandoned shaft.
- The geometry is pure and EditMode-tested in `WIRED.Nemesis.Logic` (`DropPath.cs`: `DropArc`,
  `DropPath`, `DropTuning`, `EDropKind`). The traversal, the gizmo and the validator all fly the same
  path.
- Animation goes through the one-shot channel, `NemesisStateManager.PlayTraversal(EDropPhase)`:
  CrossFade by state name, with `HasState` and a fallback, so a drop works with no clips (today's
  controller has none). Sound is `NemesisAudio.PlayDropCue`, played by code at each phase, not by
  animation events.

### The Director

`NemesisDirector` puts the monster where the tension is **without ever touching the FSM**. It
cannot force `Chasing`, hand over the player's position, or skip a detection range — not because
of layering hygiene, but because an AI the player can read is the product: a director that reaches
into the FSM produces behaviour with no explanation on screen, and once the player suspects the
game is deciding, every genuine piece of tracking reads as cheating too.

Four levers, in ascending order of how much the player notices:

1. **The patrol anchor.** `NemesisController.TryGetZoneAnchor` already biases the next zone towards
   an anchor (the player's own position, `ZoneBiasUsesRealPlayer`). The Director overrides that
   anchor with the pressure zone's centre. Coarse by construction — whole zones, a roll not an
   argmax, a falloff that says "this side of the level" — so it reads as the monster being around.
2. **Route weights.** `NemesisRoute.Weight` is now `authored × pressureMultiplier`. Scaled and not
   set: a route the designer weighted 0.2 stays the least frequent of its neighbours under maximum
   pressure, and one at 0 stays off. Only reaches the **waypoint** roll — the cluster roll reads
   `Cluster.Weight`, which is averaged once at graph build — so anchor and weights divide the work
   between the zone level and the waypoint level rather than doubling up.
3. **Synthetic noise.** `FieldOfListening` sweeps for colliders on its listen mask and reads
   loudness off the collider's radius; it does not care who made the sound. So a Director noise is
   the same object a thrown bottle would be, on the same channel, and pushes the Nemesis to
   `Investigating` exactly as a real one would. Sampled onto the NavMesh — a noise inside a wall
   sends it to investigate somewhere it cannot stand. The layer must be in the Nemesis's listen
   mask; `Start` reports it when it is not, because that failure is otherwise completely silent.
4. **Senses.** A runtime **copy** of `SO_NemesisData` with wider hearing and sight (hearing is
   `NoiseRangeScale` and `ListenRange` together, like the escalation: the cap alone never reaches a
   walking step — plan D32), installed via
   `NemesisStateManager.OverrideData` and thrown away after. A copy because ScriptableObject writes
   in Play mode persist into the asset in the Editor: mutating it directly would leave the boost in
   the project and a designer would find numbers nobody typed. Cloned fresh from the authored asset
   at install time, so edits between two requests are picked up. `OverrideData` pushes to
   `FieldOfView`, `FieldOfListening` and `NemesisPathOracle` too — each keeps its own reference, and
   assigning only the manager's leaves a Nemesis that decides with the new ranges and senses with
   the old.

`NemesisPressureZone` is the unit: an id, a centre, a radius, a gizmo that colours by live
intensity. Deliberately not `NemesisRoute` — a route is a path the Nemesis walks, a pressure zone
is an area a designer wants haunted, and the second should not have to be carved out of the first.

API: `NemesisDirector.RequestPressure(zoneId, intensity, duration)`, `ReleasePressure()`,
`RequestEntrance(zoneId)`. A new request **replaces** the one in flight rather than stacking:
pressure on two zones at once is pressure on none, since the patrol can only lean one way. Every
path out restores what it touched, `OnDisable` included — a Director torn down mid-request would
otherwise leave boosted weights and a cloned asset installed for the rest of the run. Evaluation
runs every `evaluationInterval` (3 s), which is not a cost decision: nothing it does is a reaction
to this frame.

**The staged entrance** (`StageEntranceAsync`) is the Mr. X beat, and the one place a teleport is
allowed. The rule worth keeping is not "never move the Nemesis" but "the player must never lose to
something they had no way to see coming", and two enforced properties buy that back: it arrives
**out of the player's sight** (`arriveOutOfSightOnly`, on by default) and never closer than
`entranceMinDistance` measured **over the NavMesh** — ten metres through a wall is not ten metres —
and then it **waits**, standing still and facing the player for `entranceStareSeconds`. Every other
system here can only make the Nemesis faster; this is the one that makes it slower, deliberately.
The player's short sight range is what makes it land: "out of sight" is a couple of rooms in this
level, so a fair arrival is still a close one.

The hold is `NemesisStateManager.SetExternalHold` — `isStopped` plus a zeroed velocity, the body
and not the decision. The FSM is free to already be in `Chasing`; it just does not get to move yet,
which is the difference between a beat and a lie. The stuck watchdog is suppressed for the window
(a body deliberately standing still with a path is exactly what it fires on) and the animation needs
no help, since `TickLocomotionAnimation` reads the body and finds it still.

It never enters the Hub, and that costs nothing to maintain: the warp goes through
`NemesisStateManager.WarpTo`, which refuses any point not on walkable NavMesh, and the Hub is a
Not Walkable volume. There is no path from the Director to a safe zone and none can be added by
accident.

**Nor does it park the Nemesis at the Hub's door (cheese C5).** Keeping it out of the Hub was never
enough: a zone centred on the Hub pulled the patrol to the entrance, a noise sampled by the door sent
it to investigate the threshold. `NemesisSafeZones` reads back as footprints the Not Walkable volumes
that carry a `SafeZoneMarker` and that a `NavMeshSurface` actually bakes (read-only — they still gate
nothing). The marker is not optional ceremony: Not Walkable also fills solid props — every
`Bridges_support_2` has a `NavMesh Blocker` inside — and counted as refuges those rejected half the
zones in Zona1. With no marker the Director warns on Start and the validator flags it. Every lever
stays `NemesisSafeZones.Clearance` (6 m) away:
`ApplyPressure` refuses a zone whose centre is closer (plan-view), and the noise and entrance
samplers skip points closer on the same floor. `NemesisController.TryGetZoneAnchor` also drops the
real-player bias while the player is **inside** the Hub — otherwise the gravitation itself kept the
monster circling the door for as long as they sheltered. What the Nemesis sensed still counts.

**Pacing (plan §6, phase 5).** With an `SO_DirectorPacing` assigned, `NemesisTension` (same
GameObject, added by the Director if missing) keeps a 0..1 meter — NavMesh proximity, chase, the
player seeing the Nemesis (head → chest raycast through `FieldOfListening.IsOccludedByWall`, never
the camera), hiding with a search nearby; a capture fills it — and a state:
`BuildUp → SustainPeak → PeakFade → Relax`. It never decays in `Chasing`/`Catch`, starts on
`NemesisEvents.OnActivated`, and pauses while the Nemesis is dormant, a cinematic plays
(`CinematicState`) or the escape runs (`Decision.ChaseFloor`). The peak only fires from BuildUp:
Relax begins with the meter still high, and peaking from there looped.

The Director turns the state into levers and still never touches the FSM. Each request carries a
source (`Scripted` = puzzle trigger / API, `RisingSensitivity`, `Retreat`) and a lever set. PeakFade
clears the rhythm's own pressure; Relax presses the zone farthest from the player by NavMesh with
**anchor and route weights only** (no noise, no widened senses: if you walk into it, it chases you
on its normal senses); BuildUp after `quietTimeout` without contact ramps pressure on the player's
zone (Mr. X's anti-stall), paused while the player is in the Hub. Scripted requests outrank the
rhythm: while one is live, pacing waits, and it only ever replaces or clears its own.

**Seeing it.** F9 has `ritmo` and `presión` rows; F10 has *Pico de tensión* / *Saltar silencio*,
which change inputs rather than states. Each `NemesisPressureZone` draws as a cylinder — one disc
per floor it has waypoints on — labelled with id, radius, waypoint count and live pressure, magenta
when it is too close to the Hub or covers no waypoint; selected, it draws a line to each waypoint it
covers. Selecting the Director shows coverage: waypoints outside every zone, and the Hub with its
6 m band. `PuzzleTrigger.zoneId` is a `[PressureZoneId]` dropdown.

### Stuck detection escalates

`NemesisStuckEscape` had one response to everything — teleport — which is the strongest move
available and the one that reads worst. Most of what it fired on was a corrupt path rather than a
wedged body: a destination issued mid-warp, a path computed against geometry a door has since
carved, a partial path being walked dutifully to its end. All of those are fixed by asking the
navigation system again.

So the first no-progress window buys a `ResetPath` + `SetDestination` to the same target and a
shorter second window (`SO_NemesisData.StuckRepathGrace`, 1.5 s — it has already spent a full
interval going nowhere); only the second buys the warp. Off the NavMesh entirely skips straight to
the warp, since there is no path to repair. The stage resets on any progress, so an episode has to
be continuous to escalate.

One subtlety worth not undoing: `ResetSample()` (public, for teleports) clears the stage, while the
private `ResetProgressSample()` used by `Tick`'s own early-outs does not. The frame after a repath
reports `pathPending`, which reads as "not trying to move" — clearing the stage there would forget
the repath had happened and the watchdog would repath forever, never escalating.

`RepathCount` / `WarpCount` are surfaced through the state manager onto the debug HUD ("trabas").
The split is the point: repaths are the cheap fix working, warps are the body genuinely wedged.
Warps climbing in one corner is a NavMesh bake or a misplaced waypoint, and no tuning in
`SO_NemesisData` will fix it.

**Where the warp lands** (22/09, WIR-028 / WIR-050). It used to be the nearest hidden waypoint in a
straight line, which is the `Vector3.Distance` mistake this project bans in a level with floors: the
nearest marker through the air could be on the other floor, on an island cut off from everything
(the floor of the freight elevator's shaft, where it landed, could not path out and warped to the
same marker again), or 1.4 m from the trap it was escaping (the top of Zona1's stairs, straight back
into the funnel it wedged in). The pick is now tiered — hidden from the player first, then able to
reach where it was going (the agent's destination, else the belief; a filter, never a pull towards
the player), then at least 3 m from where it wedged — with walking distance breaking ties, and a
50 m penalty for a candidate it cannot walk to from where it stands, so another island is only taken
when it is the way off a stranded one. Each requirement relaxes in order when nothing meets it, so a
level with few waypoints degrades to the old pick instead of leaving the Nemesis wedged.

### Safe zones (the Hub)

Handled purely on the NavMesh: a `NavMeshModifierVolume` over the Hub with its area set to
**Not Walkable** (not merely high-cost — a cost penalty only makes the Nemesis prefer another
route, it does not stop it entering if that route is the only one, or if pathfinding decides the
detour is worth it). Not Walkable means the NavMeshAgent physically cannot path there, full stop.

**The volume must sit on a layer the surface collects.** `NavMeshSurface` filters modifier volumes
through the same `Include Layers` mask as geometry, so a volume on `Default` — which this project
excludes on purpose, for the ceilings — is dropped from the bake **without a word**. That is exactly
how all three volumes in `WIRED_Zona1_Blockout` ended up doing nothing while looking correct in the
inspector, and the Nemesis walked into the Hub. They live on `Props` now: a volume has no renderer
and no collider, so nothing else that layer means can touch it. `Tools/Nemesis/Validate Navigation
Setup` reports this case, and the one where a volume's `Affected Agents` excludes every agent type
baked in the scene.

**Area 3 is `NemesisAvoid` (cost 99), and it blocks nothing.** It was called `NemesisBlocked`, which
is what the name problem was: a cost only makes a route expensive, so a "safe zone" built on it is
not safe, merely unpopular. Nothing in the project uses it — the safe zones are `Not Walkable`. It is
kept rather than deleted because NavMesh areas serialise by index, so removing index 3 would silently
renumber `Forklift` into it. The validator warns when a volume uses a high-cost area, in case someone
reaches for it expecting a wall.

There is no C# side to this rule. An earlier version gated it in code (suppressing the Nemesis's
sensors while the player stood in a trigger volume), which needed careful handling in
`NemesisStateManager`/`NemesisChasingState`/`NemesisInvestigatingState` to avoid the FSM
oscillating between Chasing and Patrolling every other frame. The NavMesh-only approach sidesteps
all of that: if the Nemesis can never reach the space, there is nothing to gate.

`NemesisSafeZones` does not change that. It only reads the same volumes back ("is this point in the
Hub?", "how far from it?") so the Director can stay away from the door — see *The Director*.

Two readers outside the Nemesis use the same answer: `SocketEmissionShift.dimOutsideSafeZone` caps the
pressure regulator's glow while the player is out of the Hub, and `SafeZoneAlert` raises the
`|| Safe Zone ||` HUD alert (`HUDMessageEvents.ShowAlert`) every time the player walks in. The alert is
a level object (in Zona1, `Safe Zone Alert` under `---- SISTEMA ----`): in at the volume's edge,
re-armed only `rearmDistance` (1.5 m) out so the doorway does not repeat it, and the position is only
read while the player has control, so arriving behind a black screen is announced when control comes
back. It replaced the one-off alert on ARC_CTX_01, which now has none.

One consequence worth knowing: this only blocks *movement*. The Nemesis can still **see or hear**
the player inside the Hub if line of sight allows it (e.g. through a doorway) — it just cannot walk
in. If that turns out to read as a bug in playtest ("it grabbed me through the door" is different
from "it followed me in"; the Not Walkable area only prevents the second), the fix is back on the
sensor side: either extend the Not Walkable volume to cover the doorway approach, or block sight at
the door with a physical barrier the vision/hearing raycasts already respect.

### Visual Systems

**Vision Fog**: Fullscreen Shader Graph pass (`VisionFog.mat`) driven by `VisionRangeController.cs`. Sets `_PlayerPos`, `_VisionStart`, `_VisionEnd` as shader globals. Range lerps between `visionEndDark` (6m) and `visionEndLit` (25m) based on `RenderSettings.ambientLight` luminance. Guard: if `visionEnd <= visionStart`, the shader passes through unchanged — prevents a black screen when the controller is inactive.

**Item Highlight**: `ItemProximityHighlight.cs` sits on the interactable's root in the Father prefab (so variants inherit it) and lights every renderer under that interactable while the crosshair is on it, per material slot via `MaterialPropertyBlock`: `_TintIntensity`/`_EmissionIntensity` on ItemPSX/PSXIndustrial, added `_EmissionColor` on URP/Lit (Emission must be on). Values and colours come from a shared `SO_HighlightProfile` (`ScriptableObjects/Highlight/`): `SO_Highlight_Items` (tint 0.15→0.4, emission 0→0.2, colour from the item's category) and `SO_Highlight_Interactables` (emission only, one colour for all props). `Tools > Interactables > Set Up Highlights` wires it; `Tools > Items > Validate Interactable Highlights` checks it. See `docs/Materials-System.md` §5.3.

**Color spec rules** (`color_visual_language_spec.docx` in Downloads): `#CC1A1A` red is exclusive to danger/emergency lights. `#FFC850` amber is exclusive to the player device. No outlines or waypoints — items are distinguished only by tint and emission.

**Renderer Feature order** (`PC_Renderer.asset`): SSAO, then Vision Fog (BeforeRenderingPostProcessing, 550), then at AfterRenderingPostProcessing (600, where list order decides) SecurityCameraFeed, PlayerCameraFeed and PS1Effect last. Fog must precede PS1 so world-space coherence is preserved before the pixelation pass; the two camera feeds must precede it so their burnt-in overlay is pixelated with the picture.

**Camera feeds**: `SecurityCameraFeed` (security shots) and `PlayerCameraFeed` (the player's FreeLook rig) each drive a fullscreen pass that is only enqueued while their Cinemachine camera is live on the brain — see `docs/Materials-System.md` §7.3. The player feed also draws the camera's boots — the wake-up's (`WakeUpCinematicView`, `OpeningStyle.CameraBoot`) and its own reboot after a capture — through the shared static state in `PlayerCameraBoot`, and opens the lens for their fisheye through `PlayerCameraFeed.LensFovOffset`, which `CameraSprintEffect` — still the only writer of the lens FOV — adds on top. While a security feed is on the air the taskbar's FEED button shows its `SecurityCameraFeed.taskbarName` (`FeedTaskButton`, via `SecurityCameraFeed.OnAir`; empty = `FEED_03`): `FEED_1_12` / `FEED_1_8` on the escape's ending shots, `FEED_2_1` on Zona 2's Nemesis entrance.

### Living darkness barrier (`DarknessGaze`)

A membrane of near-black smoke stretched across an opening so the player cannot go back the way
they came. Calm, it curls slowly; while the player looks at it, it churns faster, bows toward them
and reaches for them where their gaze lands, then settles once they look away. Two pieces, one job
each, plus the collider:

- **`WIRED/Environment/Living Darkness`** (`Art/Materials/Environment/Darkness/LivingDarkness.shader`)
  — all the look: unlit, transparent queue, alpha-blended **and depth-writing**, no shadow pass.
  The material has to be created by hand (right-click the shader ▸ Create ▸ Material; suggested
  `mat_living_darkness.mat` next to it) — no `.mat` ships with it.
- **`DarknessGaze`** (`Scripts/Environment/`) — measures the look and writes `_Agitation` (0..1,
  eased), `_LookTarget` (the player's chest, `w` = 1 once set) and `_GazePoint` (where the reach grows
  from, `w` = 1 once set) per renderer through a `MaterialPropertyBlock`. Look = angle from
  `Camera.main`'s forward to the view ray snapped onto the gaze volume, fading between
  `fullGazeAngle` (12°) and `noGazeAngle` (40°); distance from the player's chest to the nearest part
  of the volume, fading between `fullReactionDistance` (4 m) and `maxDistance` (9 m); one occlusion
  ray against `obstacleMask` (the four solid layers) in which the barrier's own collider never
  counts. `riseSeconds` 0.6 / `settleSeconds` 2.5 / `gazeFollowSeconds` 0.35 shape the response;
  `reachHeight` 1.3 m is where on the player it reaches. `Agitation` is public for a future audio hook.
- **Blocking is a plain non-trigger `BoxCollider`** on the same object. The reach is vertex
  displacement only: the collider never moves, and the component does not require it.

**Placing one.** GameObject ▸ 3D Object ▸ **Plane** (10×10 quads — the reach needs the vertices; a
Quad has four and cannot bend). Rotate X 90 so it stands up, scale X = width / 10 and Z = height / 10,
keep Y = 1, and make it ~0.5 m larger than the opening on every side: the frayed and pinned border
(`_EdgeWidth`, `_EdgePin`, in UV) then sits inside the walls. Delete the Plane's MeshCollider (thin,
non-convex — `Collider.ClosestPoint` does not support it) and add a `BoxCollider` of size
(10, 0.5, 10): local Y is the thickness in metres while the Y scale stays 1. Layer **`Wall`**, so the
player's `obstacleMask`, the camera's deoccluder, the Nemesis's sight and the interaction raycast all
treat it as solid (see *Layers*). Renderer: the darkness material, Cast Shadows Off, Light Probes Off.
Add `DarknessGaze`; its fields fill themselves from the object. On `Wall` it **goes into the next
NavMesh bake**, closing the corridor to the Nemesis too; if the Nemesis must keep crossing, give it a
`NavMeshModifier` with Ignore From Build. A barrier that appears at runtime (switched on behind the
player) is not in any bake: add a carving `NavMeshObstacle` if the Nemesis must not cross, as in
*Environmental obstacles*.

**Material knobs** (shader defaults): `_NoiseScale` 1.1 cells/m, `_CalmSpeed` 0.12 / `_AgitatedSpeed`
0.9 (two layers at fixed speeds mixed by agitation — scaling one clock by the agitation would make
the pattern jump), `_FlowDirection` (0, 1, 0) upward drift; `_CalmWrithe` 0.04 m /
`_AgitatedWrithe` 0.22 m along the normal; `_Swell` 0.35 m (the whole membrane bows toward the
player), `_ReachDistance` 1.1 m over a gaussian `_ReachRadius` 1.2 m around the gaze point, never
closer than `_ReachStopDistance` 0.9 m to the target; `_SoftContact` 0.3 m (fades into walls and
floor through the depth texture) and `_CameraFade` 0.3 m. Colour: `_BaseColor` near-black, plus a faint
`_SwirlColor` in the ridged tendrils and `_SheenColor` on the folds (faceted normals from screen
derivatives), both × (1 + `_AgitatedGlow` × agitation). With `_LookTarget.w` = 0 (the material
default) the swell and reach are off, so `_Agitation` can be previewed on the material in edit mode.

**What it does not hide.** URP copies `_CameraDepthTexture` right after the GBuffer here (deferred,
and SSAO reads depth early), so the membrane never reaches it. Vision Fog therefore fogs each
darkness pixel by the depth of what is *behind* it — black stays black, but the tendrils and sheen
fade where the space behind is past the fog's clear radius; the reliable read is the silhouette
eating the lit floor and walls. `FogBeacon`s (the Nemesis's eyes) are composited in that same pass
and show through it. Later transparents (`ItemGlint` at Transparent+50, particles) are hidden, because
it writes the depth buffer. Culling uses the flat Plane's bounds, so a reach still out while the Plane
itself leaves the frustum can pop. Not placed in any scene: the one that closed Zona 2's way back (`Pared Zona 2`) was replaced on 22/10/2026 by `Porton Zona 2`, a shut `V_Puzzle1Gate` (empty `puzzleId`, never opens) with its `Door` on `Wall`.

### Footsteps and breathing (`FootstepEmitter`, `HiddenBreathing`)

Both walkers step through **one** component. `FootstepEmitter` fires a footstep every time its
transform has covered one stride, and `SO_FootstepBank` says which clips that maps to.

**Two cadence sources, and today both walkers use the same one.**

`Distance` fires a step every `strideLength` metres. It is the model the component was written
around — a `NavMeshAgent` has no footfall events, its steps would speed up in Chasing without this
ever reading the FSM or `SO_NemesisMovement`, and they stop on their own when it is blocked by a
wall or a `NavMeshObstacle`. **Nothing in the project uses it.** The Nemesis was moved off it in
`26f750d` to fix step saturation, and its `strideLength` (1.6) and `crouchStrideScale` have been
inert ever since: in `AnimationEvent` mode both are ignored.

The consequence is worth knowing before retuning anything. `NemesisController.controller` plays the
`TLLStalker` clips — `E_Walk` for both `Patrol` and `Chase`, the only clip carrying `Step` events (two
per cycle, imported in `TLLStalker.fbx`) — at the *Speed* of each state (×4 and ×4.5), so the
monster's cadence is that playback speed, switched by the `Walking`/`Running` bools out of
`ApplyGaitToAnimator`. It does not track `SO_NemesisMovement` speeds at all. Going back to `Distance` for the Nemesis is a legitimate change and would restore
that link; it means re-deriving `strideLength` against the chase speed, not guessing it.

`AnimationEvent` fires on an event in the clip, and it is what the **player** uses. The distance
model assumes the animation's cadence follows the speed, and this project's Mixamo clips do not:
`Walking` and `CrouchedWalking` are both 32 frames at 30 fps and play at a fixed rate, so the feet
land at the same 1.94 steps/s whether the character is moving at 2.5 m/s or crouched at 1.25 m/s.
Under `Distance` crouching therefore gets half the steps of walking, which is wrong — crouching
should be the same cadence, only quieter. The events settle it by construction.

The footfall frames are authored in the FBX importers: **Walking 10 and 24, Running 7 and 17**,
CrouchedWalking copying Walking. Imported clips are read-only as assets but the importer stores
events in the `.meta`, so no clip had to be duplicated. Unity delivers an AnimationEvent to the
GameObject owning the Animator, which here is the rig child rather than the root the emitter sits
on — hence `FootstepAnimationRelay`, whose `Step` is what the clips actually call.

`strideLength` still matters as the Distance fallback and is derived, not guessed: speed divided by
the clip's real footfall rate. 2.5 / 1.94 = 1.29 m. The first pass shipped 0.85 m, which is 2.94
steps/s at that speed — a jog cadence under a walk animation, and the first thing playtesting
caught.

**The teleport guard is load-bearing.** The Nemesis is warped — `NemesisStuckEscape`, the spawn
placement, `NemesisElevatorLink`. A warp is displacement with no walking in it, so any single-frame
move over `teleportThreshold` drops the accumulator instead of spending it. Without it a 30 m warp
fires thirty footsteps in one frame.

**Surface resolution**, in order: a `FootstepSurface` marker on the collider or any parent, then the
first bank entry whose `layers` mask claims that layer, then the bank's fallback. The marker is the
intended authoring path — this project has one Unity tag in total and one PhysicMaterial, so there
is nothing else to read. Only the Water entry claims a layer; giving Ground or Default to an entry
makes it swallow every floor and no marker is ever reached.

**Clip choice is a shuffle bag, not a random draw.** Independent draws over four clips repeat back
to back about a quarter of the time, and a repeated footstep is the loudest tell that a sound is
canned. The bag plays each clip once per cycle and refuses to open a new cycle on the clip the last
one ended with.

**Playback goes through the pool**, via `AudioManager.PlayClip` — 3D at the world point where the
foot landed, exactly like `DoorInteractable`. That is more correct than a source parented to the
walker, not just less code: a parented source keeps panning and dopplering as the walker runs past
the listener, and a footstep belongs where it happened.

**Occlusion lives here and not in the pool.** One `Physics.Linecast` per step from the foot to the
AudioListener against the Wall layer; a hit drops the step to `occludedVolume`. The pool has no
occlusion of its own, and without this the Nemesis's steps came through at full rolloff volume from
anywhere in the level — which is the difference between "the monster is somewhere" and "the monster
is over there". Wall only, never Ground: occluding on floors is technically true and makes a
storey's worth of vertical proximity inaudible.

**Overlap is the enemy, and clip length is how it is controlled.** Steps that outlast the gap
between them stack, and stacked copies of a moving source both clip and smear the localisation.
The Nemesis at chase speed 3 m/s with a 1.6 m stride steps every 0.53 s, so its clips are trimmed
to 0.34 s. The first pass had a 1.1 m stride against clips averaging 0.64 s — two voices overlapping
at all times, reported from playtest as "saturated and not coming from anywhere".

**Neither component generates noise.** Noise here is a sphere the movement states own per gait; a
second writer to its radius is how a player ends up permanently loud. See *Noise is a sphere, not
an event*.

`HiddenBreathing` plays a loop **only while `PlayerStateManager.IsHidden`**, which today is toggled
only by the `R` debug key — it needs no changes when the hiding system lands. It owns a source
because it fades (the shared pool returns no handle), and it reuses the previously-unused
`AudioSource` already sitting on the player prefab root rather than adding a second one. It swaps to
the ragged M2 clip when `ChestPenaltyActive`, chosen per episode so the swap never restarts a breath
mid-loop. Fully 3D at 3–15 m linear: this is a third-person camera, the listener rides it a few
metres back, and the breath is meant to come from the body on screen.

**The breath follows the Nemesis** (17/10). `HiddenBreathing` listens to `NemesisEvents.OnProximityChanged` (the red vignette's value, 1 − path distance / 12 m) and climbs four steps: nothing near → `breathing_idle`, inside the radius (≥ 0.05) → `breathing_hidden`, close (≥ 0.35, about 8 m) → `breathing_indanger`, on top of the spot (≥ 0.7, about 3.5 m) → `breathing_critical`. Rising is immediate; stepping down waits `calmDownSeconds` (3) and a `tierHysteresis` margin, one step at a time. A step with no clip falls back to the calmer one. A step change dips the volume, swaps the clip at the bottom and fades back up. The M2 chest penalty clip stands in for the two calm steps only. With the Nemesis asleep (all of Zona 1 until the escape) nothing reports proximity, so a hidden player in Zona 1 hears `idle`, not `hidden` as before. The gasp on letting go of a held breath, forced or not, is now `sfx_player_exhale_involuntario` (0.7 s); it used to borrow the first second of `indanger`. All the clips are fields on the prefab's `HiddenBreathing`; the thresholds are fields too.

The banks live in `_Project/ScriptableObjects/Audio/Footsteps/` — 45 player clips across six
surfaces, 48 references for the Nemesis.

**The Nemesis has no per-surface recordings**, so its bank synthesises them instead of faking a
default. Its nine real recordings are the **Metal** surface — the audio spec describes its steps as
"pesados y metalicos", so that is what they are, not a generic fallback — and the other five
surfaces **reference the player's clips with a pitchRange centred near 0.82**. Three semitones down
is about 20% longer and much deeper: the same material under a far heavier body. No extra audio
files exist for this; the emitter already applies pitch per shot, so the whole thing is a tunable
number in the asset. `fallbackSurface` is Metal, so an unmarked floor still sounds like the monster
rather than like a heavy player.

**The clips were cut from the source recordings, not sourced as one-shots.** The originals were
long takes — concrete was 45 s — and playing one as a "footstep" left overlapping copies piling up.
The cutter finds onsets with an RMS envelope and a Schmitt trigger, keeps the first five steps of
each take, and writes them capped at 1 s with short fades so nothing clicks. Two things worth
knowing before re-running anything like it: `water_01.mp3` was the **same take** as
`water_03.wav` (onsets identical to the millisecond) and was dropped rather than split into
duplicate pairs; and outputs land in the same folder as the sources, so every source has to be
decoded before any output is written or a source gets overwritten before it is read.

**Pitch is varied twice, deliberately.** Each clip carries a baked varispeed from an even ladder
across +/-5%, so the clips have distinct identities; `FootstepEmitter` then draws a fresh pitch per
step out of the bank's `pitchRange`, which is kept narrow (+/-3%) precisely because the two
multiply. Metal is the exception — two clips, no baked ladder — so its runtime range is wide
(+/-8%) and does all the work. If steps ever start reading as different shoes, `pitchRange` is the
knob to reach for; the baked half needs a re-export.

### ScriptableObjects

Data lives in `Assets/_Project/ScriptableObjects/`. Key types in `_Project/Scripts/ScriptableScripts/`:
- `SO_InventoryItem` — item data (ItemID, ItemName, Category, IsConsumable, IsMetallic, parameters).
- `SO_SceneList` / `ScreenEventChannel` — scene navigation.
- `SO_NemesisData` / `SO_NemesisMovement` — Nemesis tuning. `SO_NemesisData` has a custom inspector
  (`SO_NemesisDataEditor`) with a to-scale range diagram, a distance/angle case tester and a set of
  checks; add a detection value there too or it exists only as a float nobody can picture.
- `SO_NemesisPriorities` — the Nemesis's priority ladder as a reorderable asset. See
  *Nemesis: the decision layer*, especially the two rules about enum ordering and editing both the
  asset and `BuildDefaultLadder()`.
- `SO_Movement` / `SO_CameraConfig` — player tuning.
- `SO_CaptureGrabConfig` — the capture's grab: the pair's distance and facing (written by the setup
  tool, not typed in), the shot's length, framing and fog. See *The grab*.
- `SO_FootstepBank` — footstep clips per surface, plus the M1 limp drags. Content only; the stride
  lives on the `FootstepEmitter`, because stride belongs to the body and not to the floor.
- `SO_AmbienceProfile` — one per area character. All six the ambience doc specifies now exist in
  `ScriptableObjects/Audio/Ambience/` (moved there from `Audio/Music/`, GUIDs intact), plus
  `Amb_Pink` for debug. Only three bed loops exist in the project, so Corridor/Machine/Vertical
  share a pairing and are separated by mix rather than by material — see `docs/Ambience-System.md`.
- `SO_SaveSlotData` / `SO_SaveSlotDatabase` — what the Save Slots cards show; in Play they are built from the save files (`Scripts/SaveSystem/`).
- Puzzle data: `SO_SequencePuzzleData`, `SO_ContainerPuzzleData`, `SO_ValvePuzzleData`, `SO_HubPuzzleData`.

### Async

Async operations (scene load/unload, UI transitions) use **UniTask** (`Cysharp.Threading.Tasks`). Use `UniTask.WhenAll` for parallel loads. Use `.Forget()` on fire-and-forget calls. For timers that run during pause, use `UniTask.Delay(ms, DelayType.UnscaledDeltaTime)`.

## Key Conventions

**Implementing a system from a GDD spec**: read *Design specs* before writing anything. Three of the four specs name APIs this project does not have (`OnNoiseGenerated`, `SetHidden`, `SetTrapped`, `SetSpeedMultiplier`, `CharacterController`), and following them literally either fails to compile or, worse, grows a second implementation beside the real one. A spec's **design** is the requirement; its implementation notes are suggestions written from outside this codebase. When the two collide, keep the design and use the mechanism that already exists here — and if the spec's mechanism really is better, replace the old one rather than running both.

**Adding a modal UI**: implement `IModalUI`, call `UIStateManager.Instance.Push(this)` on open and `Pop(this)` on close. Do not touch `Time.timeScale` or `Cursor` — the `UIStateManager` owns those.

**Adding a pushable screen**: create Model/View/Controller inheriting the base classes, create a scene, add it to `SO_SceneList` under a group label, add it to Build Settings. Invoke via `screenChannel.RaisePushScreen("label")`.

**GameResultManager**: call `GameResultManager.ResetSession()` at the start of each gameplay session, otherwise a second Win/Lose cannot be reported (static `_resultReported` guard).

**Enums that a ScriptableObject serialises are append-only.** Unity stores an enum field as its
integer, so an asset holds `predicate: 6`, not `predicate: IsInState`. Inserting a member anywhere
above the end renumbers everything below it and silently rewrites the authored data into something
else — nothing errors, the behaviour just changes. This applies to `ENemesisPredicate`,
`ENemesisState`, `ENemesisThreshold` and any enum a designer's asset references. Add at the end,
always.

**Reach for the shared helpers before writing the maths again.** `RouletteSelection` (weighted
random) and `LineOfSight` (range / cone / occlusion) in `_Project/Scripts/Utils/` both exist because the same
few lines had been re-derived in four to six places, and copies drift: two of them had already
stopped agreeing on what happens when every candidate weighs zero. `NemesisNav` plays the same role
for distance and reachability — measure over the NavMesh, never with `Vector3.Distance`, in a level
with floors.

**Anything a designer has to tune needs somewhere to see it.** A detection or navigation value that
exists only as a float on `SO_NemesisData` is untunable in practice. The three places that make it
visible are `SO_NemesisDataEditor` (the asset's diagram, case tester and checks), `NemesisGizmos`
(the same ranges drawn to scale against real level geometry) and `NemesisDebugHUD` (live state,
winning rung, belief age, suspicion). A decision with no visible tell — an interception, a flanking
detour — is one nobody can confirm ever happened.

**Settings appliers**: `SettingsModel` persists every field to PlayerPrefs and raises `OnSettingsApplied`. The appliers that consume those keys already exist and are wired:

| Keys | Applier |
|---|---|
| `Settings_Sensitivity`, `Settings_InvertYAxis` | `CameraSensitivityApplier` (on the camera rig) |
| `Settings_Brightness`, `Settings_Contrast`, `Settings_Gamma` | `PostProcessSettingsApplier` (on the URP global Volume) |
| `Settings_CRTScanlines`, `Settings_PSXDithering` | `PS1EffectApplier` (holds `PS1Effect.mat`) |
| `Settings_ResolutionWidth` / `Settings_ResolutionHeight`, `Settings_WindowMode`, `Settings_FPSLimit`, `Settings_VSync` | `ScreenSettingsApplier` (persistent GameObject). The resolution list is built once per session from `Screen.resolutions` (unique sizes, none above native, native always present, largest first) and the dropdown is filled from it. The old `Settings_ResolutionIndex` is read once to migrate, then deleted. |
| `Settings_GraphicsQuality` | `GraphicsQualityApplier`: Low also sets URP render scale 0.75 (restored when Play ends in the editor), skips the vision fog's 12-tap blur and sends only the 8 nearest fog light volumes |
| `Settings_AudioInBackground` | `AudioBackgroundApplier` (persistent GameObject) |
| `Settings_LowFreqAmbience` | `AmbienceComfortApplier` (persistent GameObject) — no UI yet, see below |
| `Settings_MasterVolume`, `Settings_MusicVolume`, `Settings_SFXVolume` | `AudioManager` (applied live by the setters, not on Apply) |

Still unconnected: keybind rebinding (`SettingsPanelControlsView` shows static labels), `Settings_VHSGlitch` (read by `UISignalStaticBurst` but not exposed in the Options UI yet; the old `GlitchController` was removed, it was in no scene), and `Settings_LowFreqAmbience` (persisted by `SettingsModel` and applied by `AmbienceComfortApplier`, but with no toggle in the Options panel — use the `Toggle Low-Freq Ambience` context menu on `AmbienceDriftLayer` meanwhile).

### Ambience (`_Project/Scripts/Ambience/`)

Four constant layers plus randomised 3D one-shots, driven by `AmbienceController` in the **gameplay** scene (not `Data` — same choice as `VisionRangeController`).

- **`AmbienceController`** — owns a push/pop stack of `SO_AmbienceProfile`, resolves the mixer routing once and pushes it into each layer (the layers do nothing in their own `Start`). `AmbienceZone` trigger volumes push and pop profiles; innermost wins, exactly like `LightZone` + `VisionRangeController`.
- **`AmbienceBedLayer`** — Layer 1, the factory bed. N crossfade slots so a profile can run **two loops of coprime length** (37 s + 53 s gives a composite period of ~33 min, which is what actually defeats loop detection).
- **`AmbienceDriftLayer`** — Layers 3 and 4 collapsed into one data-driven component: pink noise plus the 17 Hz and 32 Hz drones, each slowly wandering to a new volume target. Never restarted on a zone change; profiles only retarget scales.
- **`AmbienceEventScheduler` / `AmbienceEventPool` / `AmbiencePlacementResolver` / `AmbienceEmitter`** — Layer 2. Weighted tiers, a soft repetition penalty, and hybrid placement: LD-placed anchors preferred, validated random as fallback (`CheckSphere` + `NavMesh.SamplePosition` + `Linecast`, with occluded points snapped to the blocking surface).

**Two rules this system depends on.** Never call `mixer.SetFloat` for anything under Ambience — `AudioManager.SetGameplaySfxBundle` rewrites `AmbienceVolume` whenever the player touches the SFX slider, so per-layer balance lives in the fixed faders of the `Ambience/{Bed,Events,Texture,Sub}` sub-groups and in `AudioSource.volume`. And **never put a limiter or compressor on `Master`**: the inaudible 17 Hz drone is still a large peak signal and would duck the entire mix at its LFO rate.

Volume envelopes use `Time.unscaledDeltaTime` (a fade frozen mid-way by a modal is audible); the event timer uses scaled `Time.deltaTime` plus an `IsPaused` guard (a frozen timer is not). The noise, drones and placeholders are already baked in `Audio/Ambience/Generated/` — Layers 3 and 4 need no sourced audio at all.

## Current state — what is and is not wired

The systems below are **implemented but not connected to anything**. Read this before assuming a feature works end to end. Verified against the code — if you fix one of these, delete the line.

**Still not wired:**

- **Both zones end on a "to be continued".** Zona 1's `WinTrigger` (past the gate) hands over to Zona 2 through `SO_EscapeEndingConfig` (see *Zona 1 → Zona 2*); `WinTrigger Zona 2`, at the top of exit A, is the one that shows the screen. There is no Zona 3: when there is, swap it for a `LevelTransition` (`Prefabs/Levels/LevelTransition.prefab`).
- **Zona 2's switch puzzle (SP2): the arrows are spread over the SUB_01 (2026-11-15).** `SwitchPanel` (SP5_SWITCHES) and `---- PUZZLES ---- / ArrowWall` (`LightRevealWall`), both driven by `SO_Switches_SP2`. The arrows are `ArrowWall`'s children in hierarchy order (Arrow1 = switch 1), turned up or down from the asset, and invisible until the player's module light reaches them (`RevealMode` Module Light: about 2.6 m with the fallback range, less with the asset's degradation, and only with a clear line from the light to a point 15 cm in front of the paint). **They are matched to the switches by colour, not by position**: each arrow's material is the colour of its switch's plate. So they no longer sit in a row on the panel; they are transform overrides on the instance (the prefab still has the row):
  - Arrow1 red: ALMACEN_S1, east wall `Wall_V60_S1_27` (208.96, −13.48, z 50.22), clear of the locker against that wall.
  - Arrow2 green: SP5_SWITCHES, north wall `Wall_H51_S1_18` (192.38, −13.48, z 59.45).
  - Arrow3 blue: SALIDA_ZONA3, north wall (189.9, z 43.45), between the metal cabinet and the roadblock. It left the west wall on 15/11 because exit A's door now opens there; `ArrowWall/Wall`, the prefab's panel buried behind that wall, is switched off on the instance because it stood inside the stairwell.
  - Arrow4 yellow: inside the VENTS duct, on the inner face of the truss `Bridges_1 (19)` (212.76, −14.17, z 63.54), next to SALA_BOMBAS_S1's mouth.
  - Arrow5 dark grey: SALA_BOMBAS_S1, on the east face (the SALA_BOMBAS side) of `Wall_V60_S1_27` (209.30, −13.51, z 53.42), the same wall as Arrow1 seen from the other room.
  The ones in rooms sit about 1.6 m above the SUB_01 floor; Arrow4 0.75 m above the duct floor, halfway up its 1.5 m. **The paint faces the quad's −forward, and `LightRevealWall.IsLit` only lights it from that side**: an arrow whose −forward points into its wall never shows. That is what hid three of them until 2026-11-29. Since 15/11 the scene had Arrow2 and Arrow4 on the far side of their wall or truss (5 mm and 1 mm behind its back face, painting into it), and Arrow5 in the middle of its 20 cm wall. The 15/11 bullets above had other positions (Arrow4/5 at `Bridges_1 (14)` / `(16)`) that never reached the scene. They were moved onto the room-side face, 8 mm out, keeping their yaw. Before moving one, raycast from the room back to the wall and put it on the face that the hit returns. Lines of sight were checked in the editor with `IsLit`'s own test (light = feet + Light Height, because no `FogLightSource` is placed): every arrow lights from 116–235 floor points within reach. Not checked in Play.
  **The VENTS duct** (`ZONE VENTS`, x 197.6–215.2, z 58.4–65.3) is a crouch-height ventilation duct joining SP5_SWITCHES (mouth at x 197.7–199.3 in its north wall) and SALA_BOMBAS_S1 (mouth at x 212.7–214.3 in its north wall, under `Wall_H50_S1_20`). Its walls are the `Bridges_1 (10…32)` trusses standing on edge, and floor and roof are the `Fence` / `Fence (n)` box pairs, 1.48 m apart, on the Default layer (so they block the reveal light). The trusses' mesh colliders are one-sided: a ray from above passes through, so measure the duct from below or by its `Fence` boxes. Nothing on the room walls just above either mouth: the wall over it starts at about −13.6 and an arrow centred at 1.6 m hangs over the hole (the yellow arrow did, on SALA_BOMBAS's north wall, before it moved into the duct). Moving one: keep it a direct child of `ArrowWall`, its local yaw facing out of the wall, roll 0 (the script sets it), and check props in front: a locker or a crate between the player and the paint hides it for good. The `RevealZone` child only matters in Trigger Zone mode, which this asset does not use. Not checked in Play.
- **The hierarchy was tidied on 15/11.** 175 objects had piled up at the root since the 04/11 Restore (Gian's Zona 2 dressing from `Dress` and his 46 cameras). Props went to `---- PROPS SUELTOS LV1/LV2 ---- / PIPES | STRUCTURE | PROPS` by zone and kind, and the cameras to `---- GAMEPLAY ---- / SECURITY CAMERAS / Zona 1 | Zona 2`; world positions untouched. The root is the eight `----` folders again. `SO_SceneHierarchyLayout_Zona1` lists the new folders (`SECURITY CAMERAS`, its `Zona 1` / `Zona 2`, and `SALIDA_A`), so Flatten empties them too. The scene is in its organised layout: press Flatten in that asset before a build and save.
- **The hierarchy was tidied again on 15/11 (evening).** 59 objects had piled up at the root after the merge with `Dress` (Gian's 'Deco faltante' and 'Magia', all Zona 2) and Iñaki's new lockers. Decoration went to `---- PROPS SUELTOS LV2 ---- / STRUCTURE | PIPES | LIGHTS | PROPS` by kind, still prefab instances, and flagged static (every flag, like the rest of LV2's dressing; 74 objects with their children) so the next occlusion bake takes them. The three reward boxes are `---- PUZZLES ---- / ZONE 2 / BoxSupport P2_SP1 | P2_SP2 | P2_SP3` (named like Zona 1's `BoxSupport P1_SPn`; `RewardBoxSetup` only looks for the P1 names), and the three `HidingSpot_Locker` are `---- GAMEPLAY ---- / Escondites Zona 2 / Locker Z2 Almacen S1 (1)`, `Locker Z2 Bombas S1` and `Locker Z2 Salida S1`. World positions untouched; the root is the eight `----` folders again.
- **F1 and F12, the short way to Zona 2's exit (15/11).** F1 (`DevLevelKeys`) drops the player on `Respawn Hub Zona 2`, in the hub room, through `Zone2EntryTeleport.TeleportPlayer` (the F6 path, same refusals); nothing is solved. F12 (`Puzzle2FinishTestKey`) completes the hub's three installs and then `puzzle_central_piso2`, so the exit gate opens; the sub-puzzles' "solved" ids stay pending (no Nemesis wake from them) and no reward is handed over. Editor and development builds only.
- **Zona 2's sub-puzzles hand out a component that is installed in the hub (2026-11-15)**, the Zona 1 loop (sub-puzzle, reward box, hub socket) and nothing more of it:
  - SP1 (levers) gives the **Boiler Valve** (`Items/SO_Item_ValvulaCalderas`, `valvula_calderas`) from `BoxSupport P2_SP1` in SALA_BOMBAS; SP2 (switches) the **Relay Board** (`SO_Item_PlacaReles`, `placa_reles`) from `BoxSupport P2_SP2` in SP5_SWITCHES; the keypad (SP3) the **Centrifugal Pump** from `BoxSupport P2_SP3` inside the pump room, with the pump model in the box (the loose pump pickup on the floor there is gone). Valve and board are **temporary names**, with the pump's icon and no world model; the three boxes are the ones Gian placed, now linked by `puzzleId` / `puzzleSource`.
  - `SO_LeverSequencePuzzleData` and `SO_SwitchPuzzleData` got a `rewardItem` (they implement `IPuzzleRewardSource`), and `LeverPanelController` / `SwitchPanelController` call `PuzzleRewardDelivery.Deliver` after completing, as `ValvePuzzleController` does.
  - Installed in the hub: `Socket Valvula Calderas (SP1)` and `Socket Placa Reles (SP2)` (`SocketFather/Socket` instances) are **on the `VentilationHubPanel` itself** (Iñaki, 15/11: the panel is what receives the components, and installing one lights its indicator): two 30 × 10 × 30 cm slots on the generator's top (x 193.3, top of the panel −19.87), each in line with its light (`Indicator1` z 28.74, `Indicator2` z 28.24; `Indicator3` is the pump, installed in `PumpStationSocket` beside the panel). On these two instances the Rigidbody is kinematic without gravity (the generic socket falls otherwise) and the material is `M_Generator_Rubber`; their colliders sit above the panel's own, so an eye ray from in front hits the slot first. They complete `p2_sp1_mechanism` / `p2_sp2_mechanism` through `Hub SP1 Valvula Calderas` / `Hub SP2 Placa Reles` (`HubPuzzleController` instances, `Hub/SO_Hub_SP1_*` / `SO_Hub_SP2_*`); the pump still goes into `PumpStationSocket` (`p2_sp3_mechanism`).
  - `SO_Stabilization_VentilationHub.requiredPuzzleIds` is now those three *installed* ids, so the monitor's lights turn green on installing, not on solving, and the stabilization waits for all three installs. The `Checkpoint Zona 2 SP1/SP2` still key on solving (`p2_sp1_calderas`, `p2_sp2_switches`); `Checkpoint Zona 2 SP3` on installing the pump. `NemesisZoneWake` keys on taking the first reward out of a box since 26/11 (see *The Nemesis's entrance in Zona 2*).
  - Not played. The boxes' shot cameras are framed as Gian left them.
- **Zona 2's exit A (2026-11-15), a grey-box blockout.** Chosen over the drained passage (C) and the hub's west wall (B, dropped). It is in SALIDA_ZONA3's west wall (`Wall_V38_S1_22`, x 187.19), centred between the two `Bridges_support_1` pillars (z 38.2 and 42.2), and the stair climbs straight west from the door, out of the level box (moved there on 15/11 by Iñaki; the first version used a sealed strip south of the room, now closed again: `Wall_H25_S1_21` is back to its full 14 m and `Header_SALIDA_A` is gone):
  - `Compuerta Salida Zona 3` (`---- PUZZLES ----`, a copy of `AccessDoor`: the garage-door `PuzzleGate`, yaw 90) in a 2.2 × 2.7 m opening at (187.19, −15.08, 40.2). It opens on `puzzle_central_piso2`, the hub's stabilization. The wall is three pieces: `Wall_V38_S1_22_S` (z 33.56–39.1), `Header_SALIDA_Z3` over the door, and `Wall_V38_S1_22` (z 41.3–59.56). `SALIDA_ZONA3_Ceil` stops at the wall's west face (x 187.09) so it does not poke into the stairwell.
  - `---- NIVEL ---- / WIRED_ZONA_02 / SALIDA_A`: `SALIDA_A_Stairs`, the `Bridges_stairs_2` mesh (unpacked, Ground layer, yaw 270, scale 1), from x 186.09 down to 180.25: it climbs 3.23 m (−15.08 → −11.85), with the model's own short flat top; then `SALIDA_A_Landing` (x 177.75–180.35, top −11.85). `SALIDA_A_Floor` (floor level, the whole stairwell), `SALIDA_A_Wall_S` / `_N` (z 38.85 / 41.55, inner width 2.5), `SALIDA_A_Wall_W` (end, x 177.65), `SALIDA_A_Wall_E_Upper` (over `Wall_V38`, up to the ceiling) and `SALIDA_A_Ceil` (bottom −8.85, 3 m over the landing). They are copies of Gian's cubes, so they keep his material, layer and static flag.
  - `Manometro Salida Zona 3`, the pressure gauge beside the door on the room side (z 41.55, between the opening and the north pillar): `Prefabs/Puzzle2/PuzzleStatusLamp` (`PuzzleStatusLamp`: one renderer and one light, red `M_StatusLamp_Locked` until its puzzle completes, then green `M_StatusLamp_Completed`; URP Unlit so the fog does not wash them out).
  - `WinTrigger Zona 2` (`---- GAMEPLAY ----`) fills the landing, with `requiredPuzzleId` = `puzzle_central_piso2`.
  - Checked with physics queries in the editor: the stair profile and landing height, a player-sized box clear along the whole route, the opening clear but for the gate's leaf, nothing else inside the stairwell; and with renders from the room and from the landing. Not played. Not in the NavMesh or the occlusion bake yet: re-bake both (the Nemesis cannot follow up the stair until then). The lore it stands for (a pressure bulkhead that only opens once the system is stable) is in the *Recorrido Zona 2* artifact.
- **M1 is the fatal module and it ends on Lose.** `SO_GameOverRules`: `fatalModule` = `M1_Legs`, `explosionResult` = Lose (Retry, the save is kept; only GameOver deletes it). `SO_ModuleExplosionConfig` § Run-ending explosion: every module's blast goes off on its own LED, one after the other, and the body disappears. Only what is seen: the other modules keep their real status. Nothing brings the body back, because Retry reloads the level. The same frame the body goes, `MeatChunkBurst` throws the pieces of meat left on the floor (`Prefabs/VFX/MeatChunks`, rigidbodies on the Ignore Raycast layer, count and speed in the same section of the config). They only come from the explosion, not from a capture. They live in the level's scene, so its unload removes them.
- **In `WIRED_Zona1_Blockout` only pure decoration is unpacked (2026-10-30), and the scene is saved flat.** A prefab instance was unpacked only if it sits under `PROPS SUELTOS LV1/LV2`, `NIVEL` or the tutorial's `PROPS` / `PIPES` / `STRUCTURE` **and** has no script on it or under it. Puzzles, doors, the player, the Nemesis and anything with a script are still prefabs, so editing the prefab reaches the scene. The hierarchy has two layouts, switched from the inspector of `ScriptableObjects/Levels/SO_SceneHierarchyLayout_Zona1`: **Flatten** empties the organiser folders into the root, **Restore** puts the organised tree back, exact. `---- PUZZLES ----` is not in the asset's folder list, so the puzzles stay under it in both layouts. To edit the level comfortably: Restore, work, Flatten. Flatten records the tree as it finds it and saves the scene first. A new folder is added by hand to the asset's list.
- **`WIRED_Zona1_Blockout` has baked occlusion culling (2026-10-30, re-baked 2026-11-12 with Zona 2).** The data is `WIRED_Zona1_Blockout/OcclusionCullingData.asset`, baked with a smallest occluder of 2 m. View cells exist only inside the two view volumes under `---- SISTEMA ----`: `Occlusion Area Zona 1` and `Occlusion Area Zona 2` (58.5 x 23.7 x 49.25 m around (205.6, -15.7, 42.0): the entry at -9 down to SUB_03, sized from the floor the player can actually reach plus 3 m). The 12/11 bake also made the Zona 2 dressing added on the `Dress` branch static (142 renderers with no script, Rigidbody or Animator on them; prefab instances carry it as an `m_StaticEditorFlags` override), so new dressing has to be flagged static before the next bake or it is neither occluder nor baked occludee. Not checked in Play or in the Occlusion window's Visualization yet. Static level geometry that moves, or a new wall, needs a re-bake (Window > Rendering > Occlusion Culling > Bake). Objects without the static flags are never occluders, so doors do not hide what is behind them.
- **Security cameras (2026-11-15): Gian's 46 `SecurityCamera_TrackOnly (n)` from the `Dress` branch, at the scene root**: 24 in Zona 1 (x −30…34) and 22 in Zona 2 (x 185…232). They replaced the 20 named `SecCam_*` under `---- GAMEPLAY ---- / SECURITY CAMERAS` (14/11), which were removed in the merge with `Dress` because both sets covered the same Zona 1 rooms; they are in commit `78193ed5` if any is wanted back. They are there so the player feels watched: they sweep and turn to follow the player, and **none scans**. Iñaki turned the scan off; do not swap in the base `SecurityCamera` without asking. Gian's cameras use the prefab's default sweep (no per-camera `sweepCenterOffset` / `sweepStartPhase` / `sweepTilt`). The escape's feed shots `Cam_Slam` and `Cam_4_Gate` had `SecCam_Corridor (CAM 02)` / `SecCam_Gate (CAM 04)` mounted behind them as their physical cameras; those went with the rest, and nothing referenced them. `SecurityCameraEvents` still has no listener, so a sighting changes nothing. `SecurityCamera` is in the GizmoManager's `cameras` family. Not tested in Play yet.
- **Zona 2's service key (2026-11-15).** `InventoryItemKeyService` (the `InventoryItemLlaveIngenieria` prefab, kinematic, under `ZONE 2`) hangs from Gian's `KeyHook (1)` in SERV_01 at the SUB_01 level (218.3, −13.3, 40.3), placed like the Zona 1 valve key. Its item is `ScriptableObjects/Puzzle2/Items/SO_LlaveServicio` (`llave_servicio_p2`, metallic, consumable). It opens `DoorMetalWire (2)` (stair A) and `DoorMetalWire (1)` (SERV_01), both on the SUB_02 side, through `ScriptableObjects/Puzzle2/Doors/SO_Door_P2_Servicio` (`puerta_p2_servicio`; the key is spent on the second door). So the SUB_01 is only reached by climbing the SERV_03 from the SUB_03, and the key opens two short ways back to the hub. Both doors have `nemesisCanForceLocked` off: the Nemesis treats them as walls until the player unlocks them. No pump shaft (Iñaki, 15/11): the pump has no timer, so the long carry from the SUB_03 is fine, and items can no longer be discarded (`InventoryManager.DiscardItem` has no callers), so the key cannot be lost before use. The notes A/B/C, the pump, the arrow and the keypad were already where the *Recorrido Zona 2* plan puts them. Not tested in Play.
- **Zona 1 after the 04/11 playday (08–09/11).** Re-applied by **Tools > Levels > Zona 1 > Apply
  Playday Layout** (`Scripts/Editor/Levels/Zona1PlaydayLayout.cs`), safe to re-run: it finds each
  object by name and puts it back, so after a merge that took the scene from the other side, run it,
  check, save. It holds the poses Iñaki adjusted by hand on 09/11; change them there, not only in
  the scene, or the next run puts them back.
  - The Stairs Key and its `TrashCan` sit beside the fuse box (`CajaFusible`) in ELECTRICITY.
  - `Note (2)` (the left valve note) is in the knocked-over toilet of the upstairs bathroom.
  - The Valve Key hangs from `KeyHook_Bathroom` (`Prefabs/Environment/KeyHook.prefab`, unpacked:
    decoration) on the west face of `Concrete_miniwall_short (5)`, in the bathroom's anteroom. Its
    Rigidbody is set kinematic on that instance, or it falls off the hook.
  - The hallway door into the box room (`DoorMetalRed (6)`, x ≈ 0 on the wall at z 17) was walled up
    on 09/11 (Iñaki), so BOXES is entered from the sides. `UVWarningSign_Boxes`
    (`Prefabs/Environment/UVWarningSign.prefab`: a quad with `M_Cartel_UVReveal` /
    `T_Warning_UVReveal`, the fuse box's warning triangle with a pictogram: a box in the dark, its
    lid a black disc; an arrow into the light; the same box under the violet UV lamp, its lid
    showing the white skull of `wired_calavera_BLANCA`. The material is **URP Unlit** (cutout,
    `_BaseColor` 0.85) so it reads like a painted decal: lit with `PSXIndustrial`, the player's own
    amber light half a metre away flattened the black into the yellow. 0.85 keeps the yellow under the
    vision fog's light-preservation threshold, so it does not glow through the fog. Texture at 1024,
    no mipmaps, point filtered) hangs where the door was, facing the
    hallway. `EscapeCorridorLock.doors` kept an empty slot where that door was; the lock skips nulls.
  - Keys glint harder: `ScriptableObjects/Highlight/SO_Glint_Keys` on `InventoryItemLlaveIngenieria`
    (bigger, every ~1.2 s, seen from 18 m). The freight elevator's `RideButton` glints white
    (`SO_Glint_White`, no category tint; on `MontacargasRoot.prefab`); `ItemGlint` only draws while its
    interactable `CanInteract`, so it starts with SP1's power and while the player is aboard.
  - The box room's Architect line (ARC_CTX_06) waits until the player has been inside 6 s:
    `ArchitectZoneTrigger.delaySeconds` (0 = on entry, as before; leaving cancels the wait and the
    next entry restarts it).
  - **Push boxes refuse to move in the dark.** `SO_PushableBoxConfig.requireLightsOn` (on): while
    `PoweredLightSwitch.LevelLightsOn` is false the prompt shows *Too dark to see it* and E makes the
    player think *"I can't see a thing. I need light before moving this."* Releasing a held box is
    never blocked. In Zona 1 that means no box moves until SP1 powers the levers and they are on.
- **The player's inner monologue (09/11).** `PlayerThoughtEvents.Show(text, seconds)` →
  `PlayerThoughtView` (`HUDCanvas`, object `PlayerThought`, above the Architect's subtitles): yellow,
  italic Share Tech Mono with the outline material, faded in and out, a new thought replaces the one
  on screen. Its own `CanvasGroup`, so it never fights the HUD's `ModalVisibilityGate`. Only the dark
  push box raises one today. Player-facing text stays in English.
- **The grab gesture (09/11; the arm goes to the object since 17/11).** `PlayerGrabGesture` (on the
  Player prefab, `SO_GrabGestureConfig` in `ScriptableObjects/Player/`) reaches out on
  `InteractionEvents.OnInteractedAt` for a `PickupInteractable`, a `DoorInteractable` or a
  `PuzzleRewardBox`; never for a push box, which has its own animation.
  **17/11 (playtest: "the character is left-handed" and "I took a key on my right and the hand went
  to the air").** The gesture was one fixed left-arm clip that knew nothing of where the object was.
  Now:
  - `InteractionManager` keeps the `RaycastHit.point` the crosshair's probe hit this frame and sends
    it with the press (`InteractionEvents.Interacted(target, point)`, read BEFORE `Interact()` — a
    pickup disables itself there). `OnInteracted` is unchanged for its other listeners. The point is
    null for a forced or zone target; the gesture then uses the object's collider centre.
  - The **nearest arm** takes it: distance from each shoulder to the point, with
    `rightArmBias` (0.12 m) so the right hand wins ties — straight ahead is the right hand, and
    something clearly to the left is the left. A door out of the arm's reach is reached toward with
    the arm stretched (`maxReachFraction`, 0.88), which is what Iñaki asked for with doors.
  - `ArmReachIK` (static two-bone solver, law of cosines, shortest-arc turns) bends `<prefix>Arm` and
    `<prefix>ForeArm` toward the point in `LateUpdate`, over the pose the Animator left, with a weight
    that follows `reachProfile` (an `AnimationCurve` over `reachSeconds`, 0.76 s). It blends from the
    animated arm, so there is no bind pose in between. **The profile and the elbow are the old clip's
    own, measured** (17/11, "make it move like the animation"): forward kinematics of the three bones
    on the prefab's rest pose, sampled every 0.054 s, with the weight being how far the arm had
    turned toward its peak. That gives a small lift and dip first, the main reach from 0.24 to 0.54 s
    (the peak, at 67 % of the clip), a short hold and a quick return by 0.70 s; the clip's last 0.05 s
    is the arm standing still, so it is left out. At the peak the clip's hand sat 0.36 m ahead of and
    0.17 m below the shoulder with the arm at **0.85 of its length and the elbow bent ~64°**, and its
    elbow was 11 cm below and 6 cm behind the shoulder-hand line; `elbowDown` 2 / `elbowOut` 0.5
    reproduces that elbow within 1 mm (the first guess, 1 / 0.5, was 3 cm off). A second grab with
    the same arm while it is still out continues the profile from the same weight instead of
    snapping back. The rig is Generic and the Animation Rigging
    package is not installed, so Unity's IK is not an option. Bones are found by name under the
    Animator (`bonePrefix` = `mixamorig:`); the prefab has no new references. The arm never turns more
    than `maxAngleFromBody` (100°) from where the body faces, and the elbow drops and flares outward
    (`elbowDown` / `elbowOut`). Each arm has its own weight and task, so two grabs with different
    hands do not snap the first.
  - **Fallback:** with the bones missing or `reachToObject` off, the old clip below plays.
  **17/11, second round (playtest: "the arm is too fixed, copy my animation", "passing through a door
  mid-gesture the arm goes behind the character", "lockers: no gesture, no outline").**
  - **The arm follows the clip's own arc, not a straight line.** `Tools > Player > Bake Grab Reach From
    Clip` (`GrabReachBaker`, re-runnable) poses the Player prefab with `reachSourceClip` and writes into
    `SO_GrabGestureConfig` the hand's path and the elbow's bend (29 samples over 0.76 s, in the body's
    level frame, as a share of the arm's length, LEFT arm) plus the profile. `ArmReach.Apply` (static,
    called by `PlayerGrabGesture` every LateUpdate) puts the hand on that path (x mirrored for the right
    arm) plus the way from the path's peak to the object, scaled by the profile: on the object at the
    peak, on the clip's arc everywhere else. Re-run the bake after editing or re-timing the clip. The
    bake read 0.36 m ahead / 0.17 m below the shoulder at the peak (0.54 s), same as the outside check.
    Hand rotation (wrist) and fingers are not copied: the clip's wrist is not mirrorable without
    knowing the rig's axes.
  - **Constraints, so the arm never goes behind the body:** the direction to the object is clamped to
    `maxAngleFromBody` (70°, was 100° and unclamped in effect) either side of the body's facing, so there
    is no place for the hand to go but in front; past that angle the reach fades out over `letGoDegrees`
    (25°) and the arm goes back to the walking pose. Checked by numbers on the rig: walking past a door
    at 1.6 m/s the weight goes 1.0 → 0.33 (85°) → 0 (108°), and the hand stayed ≥ 2 cm in front of the
    shoulder in every frame of every case.
  - **Lockers** (`HidingSpot`, only on the way in; E from inside to get out raises no gesture) now play
    the gesture. Their outline never showed: the highlight component was already on the prefab, but
    the body and door use `M_Industrial2`, embedded in `industrial.fbx` with Emission off (URP compiles
    it out; Set Up Highlights does not touch FBX-embedded materials). `HidingSpot_Locker` now uses
    its own copy, `Art/Materials/Props/M_Locker.mat`, with Emission on (black), and the father is in
    Set Up Highlights' `PropRoots`. The interior (`M_LockerInteriorBlack`, Unlit) stays dark on purpose.
    Their own profile, `SO_Highlight_Lockers` (`litEmissionScale` 1.2; the shared props profile's 6 was
    far too strong on a big flat locker, like the doors' 2), set on the father.
  - **A door in the reward box's shot:** `PuzzleRewardBox.doorsToCloseForShot`. Any of them that is open
    is shut by itself (`CloseDoor`, or `Slam` if mid-swing) when the box starts to open, and the shot
    begins once they have landed (3 s at most). They stay shut; the player can open them again.
    Wired on `BoxSupport P2_SP1/Caja Panel` (puzzle `p2_sp1_calderas`) → `DoorMetalWire (6)`, the
    door 1.24 m in front of it. Other boxes: add their doors the same way.

  **Not seen in Play at the time of writing.** Checked in batchmode on the real Player rig (Idle
  pose sampled, IK applied, rendered from behind, the side and above): the hand aims at the target
  with 0° error, a target out of reach leaves the arm stretched to its `maxReachFraction` of its
  0.48 m (so almost every object, and every door, is "reached toward"), weight 0 leaves the pose
  untouched, and the right and left arms both bend naturally. That render was made with the first
  guesses (97 % stretch, elbow 1 / 0.5); the clip-matched values above came after it and were
  checked by numbers, not by a new render. Tune them with the SO.
  **Known artifact:** with the RIGHT arm reaching straight ahead, a small white triangle shows on the
  vest's upper right back (seen from behind, not with the left arm or at rest). It is the same
  skin-weight problem as the left shoulder's (see the clip notes below): vest vertices weighted to the
  arm are pulled through the sleeve. Fixing the weights in Blender is the real fix.

  The old clip. It plays on the **Grab Arm** layer of `PlayerController` (override, default
  weight 0, **no avatar mask**) and fades that layer's weight in and out itself (smoothstep), so
  walking carries on under it. What limits it to the arm is the clip, not a mask: it animates only
  LeftArm, LeftForeArm and LeftHand, and both states of the layer have Write Defaults off, so every
  other bone keeps the base layer's pose. Do not add a mask without testing it in Play: a transform
  mask built from the prefab's hierarchy (`Armature_New/...` or with the root's name in front) matched
  nothing on this generic rig and silently froze the gesture (09/11). The clip is
  `Grabbing (Player Rig).anim`, built from `grab.fbx`'s *Grabbing* take with three changes, and the
  raw take must not go into the controller:
  - only the rotations of those three bones; every other bone in the take is a static bind pose that
    would freeze the body;
  - **no `LeftShoulder`**: rotating it pulls vest vertices weighted to the arm through the sleeve (a
    white triangle on the back). That is a skin-weight problem in the model; dropping the shoulder
    hides it, and fixing the weights in Blender would allow putting it back;
  - retimed to 0.81 s (the first 35 % stretched for a softer start, the rest squeezed for a quicker
    return), first and last keys flat. The take starts and ends in the bind pose, not the idle one;
    the weight fades are what hide that. Speed is `SO_GrabGestureConfig.speed` (through the
    `grabSpeed` parameter), shipping at 1 (1.6 was tried on 09/11 and reverted).
    `PlayerGrabGesture` times the fades off the clip's length over the state's speed, so changing
    the speed never leaves the arm held in the clip's last (bind) frame.
  A refused interaction (a locked door) raises no `OnInteracted`, so it plays no gesture.

  **29/11 (Iñaki: "the hand movement feels unnatural"; "behind the door it opens with no hand").**
  Two faults read off the code and the baked asset: the use ran on the press while the hand got
  there 0.54 s later (a pickup was gone half a second before it was "taken"), and the baked profile
  starts with a wind-up (up to 0.18 at 0.16 s, back to 0.15 at 0.22 s) before the real reach.
  - **The use waits for the hand.** `IInteractionReach` + the static slot `InteractionReach`
    (`Scripts/Interactables/InteractionReach.cs`): `PlayerGrabGesture` registers in Awake, and
    `InteractionManager.Interact` asks it **before** `Interact()`. When it answers seconds > 0 the
    manager drops the prompt, stops targeting, and runs `Interact()` + `InteractionEvents.Interacted`
    after that delay (UniTask, scaled time: a pause holds both; a modal that opened meanwhile holds
    it too). On arrival it re-checks: target alive, `CanInteract()`, player not disabled / standing
    up, no cinematic; otherwise it drops the use silently and `CancelReach()` sends the arm back. A
    capture during the wait, a cinematic or a stand-up cancel it. The 0.2 s cooldown counts from the
    use. `PlayerGrabGesture` no longer listens to `OnInteractedAt` (the event is still raised, at
    the use). What waits is per kind in `SO_GrabGestureConfig` › *Use on contact*: pickups, doors and
    reward boxes yes, **lockers no** (escape timing), and **nothing waits while
    `NemesisEvents.IsChasing`**. An object past the arm's angle with no turn planned does not wait
    either (no hand would be seen arriving).
  - **New clock, same arc.** The baked path is still the shape; the time is not the clip's. OUT runs
    the path from `ArmReach.MainReachStart` (the profile's last dip before the peak, 0.28 on the
    baked curve) to the peak in `reachOutSecondsNear`–`Far` (0.18–0.28 s, by distance in arm
    lengths 0.5–1.3), a mix of minimum-jerk and ease-out (`reachOutSnap`); HOLD 0.08 s; RETURN the
    rest of the path in 0.32 s. The end of OUT is the contact the manager waits for. `reachSeconds`
    now only describes the baked samples. `ArmReach.Apply` takes `(pathProgress, pull, weight)`
    instead of indexing everything by one progress; `ArmReach.HeldByAngle` is the angle let-go,
    shared with the body turn.
  - **Hand** (`HandPose`, static): the palm is **measured off the bones** each frame (wrist → middle
    knuckle, pinky → index knuckle, sign by side), never assumed from local axes. It turns toward the
    object by `palmToSurface` (0.7) capped at `maxPalmTurnDegrees` (50): **down for pickups**
    (taken from above, whatever face the crosshair hit), toward the leaf for doors, against the hit
    face otherwise. Fingers (index–pinky, three joints, thumb untouched) close `fingerCurlDegrees`
    (26) as the hand arrives and open in the first 35 % of the return.
  - **Body** (`ReachBodyTurn`, static, before the arm IK so it reaches from the turned shoulder):
    `Spine`/`Spine1`/`Spine2` share `torsoFollow` (0.3) of the yaw/pitch to the object, capped at
    18° / 16° down / 5° up; neck (40 %) and head (60 %) take the rest of `headFollow` (0.65), capped
    40° / 30°. The head leads the hand a little.
  - **Doors are touched on the leaf**: `DoorInteractable.LeafCollider` (the first solid BoxCollider
    under the hinge), `ClosestPoint` from 0.35 m under the shoulders, palm toward it. The crosshair
    hits the interaction volume, which does not swing and spans the doorway, so from beside or
    behind the door its point was past the 70° + 25° let-go and the door opened with no hand.
  - **Turning to face**: standing still (no `InputDir`, not hidden, not frozen) with the object more
    than `turnToFaceAbove` (40°) from the body's facing, `PlayerBody` (the model; the camera follows
    `Placeholder forward direction`, a child of the root, so it does not swing) turns toward it,
    `turnLeaveDegrees` (15°) short, minimum-jerk, peak `turnDegreesPerSecond` (540). OUT gets 60 %
    of the turn's time added. Any movement input stops the turn for good (the movement state owns
    the heading).
  Checked on the real rig in the editor (Idle sampled, `LoadPrefabContents`, nothing saved): palms
  at rest face the thighs (left +0.99 on the body's right axis, right −0.91), the curl moves the
  middle fingertip 2.7 cm toward the palm, the torso turns to the object's side, the head drops for
  a low object and rises for a high one, the palm turn takes palm·down from 0.17 to 0.70 for a floor
  key with the wrist bent 17°. A key on the floor stays ~1 m from the hand: the 0.48 m arm cannot
  reach the floor standing (leaning 16° helps little). **Not seen in Play at the time of writing.**

  **29/11, second round (Iñaki: "at the edge of the grab range the hand does not move but it
  interacts, mostly doors"; "running, the animation seems to go early").** The crosshair reaches
  `interactionDistance` (3 m in the asset) from the chest and the stretched arm 0.42 m, so at the edge
  the object was seven arms away. Iñaki chose to **shorten the range** (not an auto-walk to the
  object, not a bigger lean).
  - **Rule 5 of `InteractionProbe`**: what is taken by hand (`InteractionProbe.IsTakenByHand`:
    pickups — notes included —, doors, reward boxes, lockers not occupied; `PlayerGrabGesture` uses
    the same set) is only targeted within `SO_InteractionManager.handReachDistance` (**0.7 m**) of the
    player's axis, **level** (height does not count). A door measures to `LeafCollider.ClosestPoint`.
    A candidate beyond it counts as nothing found ahead, so the close-range fallback still runs (and
    is filtered the same way). Panels, levers, valves, sockets keep the 3 m. `InteractionRangeGizmo`
    draws the hand circle (orange, at the feet and at 1 m) and labels "beyond the hand: X m".
  - **The arm makes up what it can**: the wrist stops `wristStandoff` (8 cm) short so the fingers
    touch; beyond the relaxed `maxReachFraction` (0.88) the arm straightens to `fullStretchFraction`
    (0.97) over `fullStretchOver` (12 cm); the torso leans `reachLeanPerMetre` (120°/m) of what is
    still short, up to `reachLeanMaxDegrees` (28°), on top of the bend toward the object.
  - **Measured on the rig** (Idle, right arm, object 15 cm to the right, fingertip to target): at a
    handle (1 m high) 8 / 6 / 8 / 14 / 23 cm at 0.4 / 0.5 / 0.6 / 0.7 / 0.8 m; a table top (0.75 m)
    11 / 15 / 21 / 28 cm at 0.4–0.7 m; the floor 75–85 cm at any distance. The capsule's radius is
    0.3 m, so 0.7 leaves 0.4 m between the body and the limit. **The floor is not solvable with
    IK standing**: it needs a pick-up clip (crouch and reach), which the project does not have.
  - The "goes early while running" report is read as the same cause (E at 3 m while running: the
    hand went out with the door still metres away); to confirm in Play.
  - **Turned off the same day (Iñaki: "go back to the previous grab range").** `handReachDistance`
    ships at **0** (no hand limit): everything is targeted within the 3 m again. Rule 5, the gizmo
    circle, the wrist standoff, the full stretch and the reach lean all stay in the code; setting
    the value above 0 brings the short range back.
- **`PuzzleController.CompletePuzzle()` and `PuzzleReward.GiveReward()` have zero callers.** The per-type controllers and `SequencePanelInteractable` write straight to `PuzzleStateManager` and bypass the generic wrapper entirely. Decide whether `PuzzleController` is the intended layer or dead code before building on it.
- **`HubPuzzleController.CheckHubCompletion()` sets a flag and stops** — the cinematic / Floor 3 unlock is a TODO comment.
- **Audio is still thin, but pickups and doors now speak.** `PickupInteractable` falls back to a
  per-category `pickupSoundId` on `SO_ItemCategoryConfig` when its own field is empty — which it is
  on every prefab, so before that every pickup in the game was silent. `DoorInteractable` emits from
  `AnimateOpen`/`AnimateClose`, the single point both the player's `OpenDoor` and the Nemesis's
  `TryOpenForNemesis` pass through, so **hearing the monster open a door is a real tell**; hung off
  `OpenDoor` it would have stayed silent for the one case it exists for. `SO_SoundData` now carries
  `minDistance` / `maxDistance` / `rolloff`, applied by `PlayInternal` for positioned sounds — pooled
  sources are created in code and otherwise inherit Unity's `maxDistance` of 500, which is audible
  across the level and makes distance useless as information. Defaults match Unity's, so no existing
  clip changed. Still missing: content for `NemesisAudio.stateLoops` (UI audio, the capture stinger
  and the activation cue are in since this was written); the **ambience system** (`_Project/Scripts/Ambience/`) is built but
  ships with placeholder clips. `NemesisChaseMusic` is **done** — clip assigned, sitting in
  `WIRED_Zona1_Blockout`, correctly on the Music bus (it was on the Nemesis bus once, which made it
  ride the SFX slider) with the `AmbienceController` wired for the duck.
- **Most of the audio that exists on disk still cannot be played.** `_Project/Audio/` holds ~255
  clips and the project has **53 `SO_SoundData` assets**. Footsteps and hidden breathing now reach
  the game through `SO_FootstepBank` and direct clip references instead — see *Footsteps and
  breathing*. Every module sound, the Nemesis voice lines, the light and generator audio, the
  save-point set and the UI set are still unreachable. For a fixed one-sound-per-event case the
  blocking step is authoring the SO and dragging it into `AudioManager.sounds`; for anything with
  variations, use a bank and the `PlayClip` overloads rather than minting twenty dead SOs.
- **The module system is almost silent.** Only the countdown speaks: `ModuleTimerBeeper` plays the
  tick clips from the start of the module, getting faster up to the last 10 s. `ModuleManager` still runs activations, explosions, penalties and
  resolutions without a single audio call, and the rest of `MOD_01`–`MOD_09` have clips waiting.
- **There is no music system.** One chase track played by `NemesisChaseMusic`. No `MusicManager`, no
  zone/exploration music, no stinger source, no ending piece — `AudioManager.PlayMusic` has zero
  callers (the menu has its own `MusicCrossfadePlaylist`). See *Spec deltas — Music*.
- **Light is not an input to detection.** No `lightLevel`, no `playerVisibilityFactor`, no visual
  adaptation and no generator; `FieldOfView` has no light term. The vision fog changes what the
  player sees, not what the Nemesis sees. See *Spec deltas — Light*.
- **Audio does not respond to pause.** `MasterMixer.mixer` has the eight buses but only the default snapshot, and `NemesisChaseMusic.Update()` runs on `Time.unscaledDeltaTime` without an `IsPaused` guard — so chase music keeps playing over the pause menu. Needs a `Paused` snapshot driven from `PauseManager.OnPauseStateChanged`.
- **Save/load is per level, not a stub any more** (2026-11-13). `SaveGame` / `SaveFileStore` write one JSON per slot when the player reaches Zona 2, losing deletes it, winning marks it RESOLVED (not loadable, free for a new game), and the Save Slots screen loads, deletes (with confirmation), asks which slot to overwrite when New Game finds them all taken, closes with ESC and marks the last played slot. The rules live in `SaveGame` and `SaveSlotsController`. Since stage C of the HUD plan the save also holds the inventory and ledger (restored through `RestoreFromIDs`). Since 2026-12-25 it also restores a module that was **running** with its time left (`ModuleManager.RestoreActiveModule`, no event raised) and the run's `RunSeed` (`hasRunSeed` + `runSeed`, additive fields, still version 2; files without them draw a fresh seed). A slot whose file exists but can't be read is **Unreadable** (`SaveFileStore.Read` → `SaveSlotRules`, unit-tested): its card shows "— unreadable save —", it is never picked or overwritten for a new game, and it can only be deleted. Writes are flushed to disk before the `.tmp` replaces the file, and a `.tmp` left alone by an interrupted save is read as the slot. Session time no longer counts while the pause menu is open.
- **`EPlayerState.InDanger` was removed**, along with its `isInDanger` field and the `T` debug key — it was never registered in the state dictionary, so transitioning to it only ever logged an error. The `R` (hidden) and `Y` (disabled) debug keys are gone; `HidingSpot` is the way into `Hidden`.
- **The two parallel grab/push implementations are resolved.** The physical-box version stayed (`GrabbableBall` + `PushBoxTriggerLogic` + `BallPuzzleItem` + `BasketTrigger`); `ContainerInteractable`, `ContainerSlot` and the dead `PushableBall` were deleted, so nothing competes for the `SetContainerSlot` keys any more. That key is a **BallId** — `SO_ContainerPuzzleData.ContainerRequirement.containerId` keeps the old field name but is authored with a ball id. `GrabbableBall` now carries its `PauseManager.IsGameplayInputBlocked` guard, and `BasketTrigger` caches the controller lookup instead of running two `FindObjectsByType` scans per trigger crossing.
- **Three Editor tools were deleted as stale**: `Door/Setup Door Visual` (reflected on `leftPanel`/`rightPanel`, fields the hinged door no longer has — running it disabled the root MeshRenderer and added two stray cubes), `Puzzle UI/Setup Sequence Panel UI` (drove the View through `SetPrivateField`, so every View refactor broke it; the panel prefab is maintained by hand now) and `Scenes/Build Testing Blockout`. `WinLoseTest.cs` and `TestSceneBuilder.cs` went with them.
- *(Stale since 19/09: the asset ships at 0.6, plan Phase 0.)* **`SO_NemesisData.patrolWaitVariance` ships at 0**, so the wait at every patrol waypoint is still
  the same length every time and a player who has timed one round has timed them all. It defaults
  off on purpose — the variance is expressed as +/- seconds around the authored wait, and no code
  default can know what that authored value is without retuning existing assets. Set it to about
  `0.6` to switch the feature on.
- **No hiding spot in Zona 1.** The system is built (*Hiding spots*); `WIRED_Zona1_Blockout` has
  none placed, only decorative lockers.
- **The obstacle system does not exist.** No `ClimbableObstacle`, no `SO_ObstacleData`, no vault
  animation, no push/clear interactable. Crouch-only passages already work through the real capsule
  and `HasHeadroomToStand()`; everything else in the spec is unbuilt. See *Environmental obstacles*.
- **The magnetic door does not exist.** `InventoryManager.HasMetallicItem()` has no callers, so
  `SO_InventoryItem.IsMetallic` is authored data nothing reads yet.
- **The inventory audio player is switched off.** `ItemDetailView.enableAudioFeatures` is `false`
  and `CloseInventory`'s `StopAudio()` is commented out — turn both on together, or a recording
  keeps playing over the gameplay scene.
- **`SO_InventoryItem.TargetID` has no reader.** Doors and sockets reference the item asset
  directly; the id-based wiring the spec describes was never built.
- **The escalation is visible only where the Nemesis hunts.** `NemesisEscalation` raises sight,
  hearing and route variation with the completed puzzles (plan Fase 7), but in Zona1 the Nemesis
  sleeps until the escape (plan D25), so there it only ever shows at the top tier. Zona 2 is where it
  will be felt; its thresholds (0 / 2 / 3 puzzles) will need a look then.

**Wired since this section was last written** — kept here because the old text said otherwise and people still quote it:

- **Module timers do run.** `ZoneTrigger` → `ModuleManager.ActivateModule`, and `PuzzleStateManager.OnPuzzleCompleted` → `HandlePuzzleCompleted` → `ResolveModule` closes the loop. Explosion and penalty fire. `BlindnessOverlayView` (the M3 penalty) is placed in no scene or prefab; it matters once M3 has a trigger and a puzzle, which today it does not.
- **Retry does reset run state**, through `GameSession.BeginNewSession()` and `ISessionResettable`.
- **`SO_NemesisMovement` is fully consumed.** `NemesisLifecycle.ApplyMovementTuning` applies `AngularSpeed`, `Acceleration` and `StoppingDistance`; the four state speeds are all assigned. `InvestigationTimeOut` and `NoiseUpdateCooldown` are both read.
- **Nemesis trigger overrides no longer throw** — they are empty, which is correct: the FSM is driven by the sensors, not by triggers.
- **Transitions no longer live inside the states.** `NemesisDecision` decides, the states only act. Anything in this file describing a state as "transitioning to" another is out of date; look at `SO_NemesisPriorities` instead.
- **Vision is gradual in the peripheral band**, chasing predicts and can route through a waypoint to open an angle, and searching rolls its target from the last known position rather than sweeping outward from its own feet. All three are on by default.
- **`DoorInteractable` no longer has a blocking-collider path at all.** Whether the Nemesis can pass is decided by `nemesisCanOpen` plus the NavMesh (a `NavMeshObstacle` with Carve), not by toggling colliders.
