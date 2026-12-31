# AGENTS.md

This file gives repository-specific guidance for AI coding agents working on
`Super-Bomberman-6-Unity`.

## Scope

- Follow this file for any work in this repository.
- Prefer repository conventions over generic Unity habits when they conflict.
- If available in your environment, the local skill at
  `.codex/skills/super-bomberman-6-unity/` is the best companion reference for
  deeper workflows.

## Project baseline

- Engine: Unity `6000.7.1f1` (resolve the live version from `ProjectSettings/ProjectVersion.txt`)
- Language: C#
- Game type: 2D Bomberman-style action game
- Important packages already present:
  `com.unity.inputsystem`, `com.unity.2d.tilemap`,
  `com.unity.2d.pixel-perfect`, `com.unity.ugui`,
  `com.unity.test-framework`, `com.unity.render-pipelines.universal`

## Rendering pipeline and pixel-perfect output

- This project uses URP with the 2D renderer. Do not restore, assign, or add
  Built-in Render Pipeline assets/settings; Unity Hub reports that pipeline as
  deprecated and it is not compatible with the project baseline.
- The active pipeline assets are
  `Assets/Settings/SuperBombermanURP.asset` and
  `Assets/Settings/SuperBombermanRenderer2D.asset`. Keep Graphics and Quality
  settings pointing to the URP pipeline asset.
- New or migrated shaders must be URP-compatible HLSL shaders. Do not add
  Built-in-only `CGPROGRAM`/`UnityCG.cginc` shaders without an explicit,
  reviewed compatibility plan.
- The installed legacy `PixelPerfectCamera` package does not render its
  Built-in pipeline path correctly under URP. Preserve
  `Assets/Scripts/Camera/UrpPixelPerfectCameraFallback.cs`; it applies the
  SNES pixel-perfect viewport to gameplay cameras and draws the black bars.
- Safe-frame UI must use `PixelPerfectViewport` and the
  `UICameraViewportFitter` components. Do not use `Camera.rect` alone to infer
  the final output rectangle. The current scene baseline is PPU 16 with a
  256x224 reference resolution and integer scaling.

## Visual effects (VFX) art style

- User rule: always create VFX in the style of Super Bomberman 1 (SNES), as
  pixel-perfect pixel art at PPU 16 for the 256x224 reference resolution. This
  covers every new or changed effect: explosions, hits, auras, shields,
  portals, revivals, warnings and particles.
- Draw the effect as ready sprite frames, with a small palette, dark outlines
  and hard edges. Alpha is only 0 or 255: no gradients, blur, glow or
  anti-aliasing.
- Animate by swapping frames. Do not scale, rotate, fade or tint a sprite at
  runtime, and place it on the 1/16 unit grid, or its pixels stop matching
  those of the game.
- Do not use smooth particles, soft shaders, line renderers or vector-looking
  shapes for an effect.
- Import with PPU 16, Point filter, no mipmaps and Compression `None`.
- Reference: `Tools/Roguelike/make_effects.py` draws the sheet
  `Assets/Resources/Roguelike/RogueEffects.png`, and `RogueArt.Effect` with
  `RogueArt.Snap` plays it. Check the result in Play Mode images at an integer
  scale of 256x224, such as 1024x896.

## PS5 homebrew

- Recipe, console findings and pending checks: `Tools/PS5/README.md`. Read it before
  any PS5 work. Binaries and game builds stay out of Git.

## Closing the user's Unity Editor

- Do not leave a task waiting for the user to close Unity. If a gate, test or
  build needs the Editor closed (this PC has no memory for two instances, and
  the pipeline uses the same Unity) and the user is not using the PC, close it
  and go on.
- "Not using the PC" means no keyboard or mouse input for at least 10 minutes
  (Windows `GetLastInputInfo`). If the user is active, ask and meanwhile do the
  work that does not need Unity.
- Only close the Editor that has this project open. Ask it to close normally
  first, so it can finish its work. If it stops at the "save changes?" window,
  save the open scene to a separate copy when possible, never discard edits
  silently, and keep the edits out of the commit unless the user asked.
- Tell the user in the next message that Unity was closed, and what was open or
  unsaved.

## Source of truth

- Treat `Assets/`, `Packages/`, and `ProjectSettings/` as the main project
  source.
- Do not treat `Library/`, `Temp/`, `Logs/`, `UserSettings/`, or `.vs/` as
  hand-edited source unless the task explicitly targets generated outputs.
- Be careful with `Assets/_Recovery/`. It may contain user recovery scenes and
  should not be deleted or cleaned up unless the user asks.

## Entry points and scene flow

- The primary local run flow starts from `Assets/Scenes/TitleScreen.unity`.
- Other important scenes include:
  `Achievements`, `SaveFileMenu`, `SkinSelect`, `ControlsMenu`, `WorldMap`,
  `BossRush`, `BattleModeMenu`, `BattleMode_1` through `BattleMode_15`, and the
  `Stage_*` scenes. Read `ProjectSettings/EditorBuildSettings.asset` for the
  live enabled list and ordering.
- Scene routing and mode transitions are important parts of gameplay changes.
  Do not assume a code-only change is enough if a feature depends on scene or
  prefab wiring.

## Architecture map

- `Assets/Scripts/GameManager.cs`
  Stage orchestration, hidden objects, tilemap resolution, portal and round
  flow, enemy tracking
- `Assets/Scripts/GameSession.cs`
  Cross-scene state for active player ids 1-6, Battle Mode wins, and shared
  life/elimination sessions
- `Assets/Scripts/PlayerPersistentStats.cs`
  Session bootstrap, runtime loadouts, selected character/skin, and stage
  commit/rollback state
- `Assets/Scripts/PlayersSpawner.cs`
  Player spawning, skin application, player-count-aware setup, and Battle Mode
  Man/COM/Off configuration
- `Assets/Scripts/Controls/PlayerInputManager.cs`
  Shared keyboard, controller, mobile, and synthetic input path

### Domain placement

- `Assets/Scripts/Abilities/`
  Player and mount ability components and the ability registry
- `Assets/Scripts/Itens/`
  Item ids and pickup behavior; the root-level `AutoItemDatabase.cs` loads item
  prefabs from `Resources/Items`
- `Assets/Scripts/Bomb/` and `Assets/Scripts/Explosions/`
  Bomb placement, fuse timing, active bomb state, explosion behavior
- `Assets/Scripts/Enemies/`
  Enemy movement and enemy-specific reactions
- `Assets/Scripts/Bosses/`, `Bombers/`, `StageIntro/`, `EndStage/`,
  `EndScreen/`
  Boss/Bomber behavior, projectiles, intros, outros, Game Over, and ending flow
- `Assets/Scripts/Mounts/`
  Louies, Mole/Tank mounts, world pickups, egg queue, dismount, and animation
  helpers
- `Assets/Scripts/Destructible/`, `Ground/`, `Indestructible/`,
  `StageAssets/`, `Interface/`
  Tile interactions, stage gimmicks, and extension contracts
- `Assets/Scripts/BattleMode/`, `BattleModeMenu/`, `BattleRevenge/`,
  `SuddenDeath/`
  Battle rules, arenas, COM AI, pre-match configuration, Revenge Bomber, and
  Sudden Death
- `Assets/Scripts/SaveSystem/`, `Unlock/`, `BossRush/`, `WorldMap/`
  Persistence, unlocks, progression, boss rush flow, and world progression
- `Assets/Scripts/Skin/`, `Editor/`, `Hud/`
  Character/skin selection, generated sprite sheets, runtime animation, and
  HUD portraits
- `Assets/Scripts/Localization/`, `Sound/`, `Achievements/`, `Pause/`,
  `Discord/`
  Localized UI, global audio settings, achievements, pause, and Rich Presence
- `Assets/Scripts/TitleScreen/`, `SaveFileMenu/`, `Controls/`, `Mobile/`
  Menus, screen bootstraps, shared input, and mobile-specific flow

## Working rules

- Extend existing systems before introducing new managers, registries, or
  persistence layers.
- Put code in the closest matching domain folder under `Assets/Scripts/`.
- Use the root of `Assets/Scripts/` only for truly cross-cutting runtime
  coordinators.
- Match the naming style already used in the repo, such as:
  `*Controller`, `*Bootstrap`, `*Resolver`, `*Presenter`, `*Ability`,
  `*MovementController`, `*Sequence`
- Keep changes small and compatible with current scene-driven architecture.

## Integration rules

- When adding an ability, check both `AbilitySystem.cs` and
  `AbilityRegistry.cs`.
- When adding or changing an item, check `ItemType.cs`, `ItemPickup.cs`, and
  the root-level `AutoItemDatabase.cs`. Item prefabs are loaded from
  `Resources/Items`. Also check `PlayerPersistentStats` and Battle Mode
  positional item arrays when the effect persists or is configurable.
- When changing bomb or explosion behavior, verify interactions with water,
  holes, destructible tiles, ground effects, indestructible effects, and chain
  reactions.
- When changing mounts or Louies, verify egg queue flow, mount ownership,
  world pickup/dismount, animation helpers, COM behavior, and interactions with
  bombs, enemies, and stage tiles.
- When changing save or unlock behavior, route persistence through
  `SaveSystem`; use `StageUnlockProgress` for campaign stages and
  `UnlockProgress` for global/player-facing unlocks. Inspect each public
  `SaveSystem` setter's persistence contract; many configuration setters save
  internally, but direct `SaveSystem.Data` changes and non-saving setters
  require an explicit `SaveSystem.Save()`. Audio volume and voices are the
  intentional exception and use `GameAudioSettings`/`PlayerPrefs`.
- When changing menus or game flow, check return paths across `TitleScreen`,
  `SaveFileMenu`, `SkinSelect`, `WorldMap`, `BossRush`, `BattleModeMenu`,
  `Achievements`, Game Over, and Ending.
- When changing Battle Mode, inspect `BattleModeRules`, `BattleModeMenu`, the
  shared `BattleModeSystems.prefab`, `GameManager`, save/unlocks, HUD overlays,
  arena COM integration, and pause/return behavior.
- When changing characters or skins, keep resource catalogs, Editor generators,
  selection, P1-P6 persistence, runtime animation, Boss Rush/Battle Mode, and
  HUD portraits aligned.
- When adding UI copy, update all four languages in `GameTextDatabase` and
  apply Japanese font fallback where needed.
- Before adding a persistent singleton, search existing
  `RuntimeInitializeOnLoadMethod`, `DontDestroyOnLoad`, `*AutoLoader`, and
  `*Bootstrap` flows.
- If a change is player-facing, consider whether it also needs updates to scene
  references, prefabs, `Resources.Load(...)` paths, audio hooks, animations,
  or serialized defaults.


## Mandatory offline/online regression contract

- User policy established 2026-11-11: every new or changed game feature must work offline and online in the modes where it applies. Offline-only completion is not acceptable. Assess network impact for every game task, including enemies, bosses, items, abilities, scenes/prefabs, presentation, audio, cameras, UI and persistence.
- Read `Docs/multiplayer/contrato-validacao-offline-online.md` and route through the Unity/Online/Prediction skills. The original plan/checkpoint/matrix and maintained implementation notes remain canonical; a closed checklist is a regression baseline, not automatic support for a new feature.
- For game code, Unity content, tools or pipeline changes, run available Unity/C# compilation, the full EditMode baseline (`OnlineRoomEditModeTests;BattleModeComEditorTests;OnlineChatEditModeTests;OnlineLobbyInputEditModeTests`) and both Python suites (`Tools/RoomDirectory` and `Tools/Ci`, unittest discovery). Verify positive test counts and resolve introduced errors/warnings. A quick CI build alone does not satisfy the task's full Unity gate.
- Validate touched gameplay/presentation offline and with a dedicated server plus two real clients (owner and observer), including relevant pause, interruption, death, ownership and scene/round/teardown paths. Check host/COM paths when different and affected. Add meaningful regressions to existing owners. Explain genuinely inapplicable roles; do not silently exempt a feature because its implementation is outside Netcode.
- Keep authority for gameplay outcomes and use bounded prediction/reconciliation or approved presentation as appropriate. Do not enable client RNG/damage/native world coroutines or duplicate host effects. Shared offline NetworkBehaviours are not pure clients merely because !isServer.
- Preserve wire compatibility: game ProtocolVersion, RoomDirectory supervisor.PROTOCOL, manifests and published client/server must agree. Run the real repository protocol regression before push; never bypass the mismatch gate to deploy.
- Preserve build/source/DLL identities, isolated saves and complete evidence. Automated tests are not universal perceptual/platform acceptance. If checks cannot run, report the precise missing coverage/blocker and keep the validation pending; never call an untested role passed.
- Keep learned behavior in the maintained notes/skills. Archive final evidence and a cleanup manifest before removing temporary outputs; never remove production prediction code, regression tests, documentation, user saves/recovery or active runner caches as test cleanup.

## Token-efficient validation

- During iteration, prefer targeted checks. Run the full required validation once
  on the final revision. On resuming a task, reuse completed results for that
  revision and reattach to any active run.
- Start each validation batch once. Have a local runner wait for completion and
  collect the summary once, including positive test counts, failures and the
  report path. For Unity, verify that the final XML belongs to this run using
  a dedicated output path or the prior report timestamp and run start time.
- While the runner is active, use a blocking completion wait where available.
  Avoid alternating progress queries across the Unity plugin, Editor log and XML.
  Read targeted log excerpts only for a failure, timeout or missing report.
  Preserve the offline/online validation requirements above.

## Validation expectations

- Always fix warnings introduced by your implementation before finalizing the
  task. Correct their cause instead of suppressing them, and review changed
  code for potential warnings even when compilation is not requested.
- Before finalizing any C# or Unity-content change, run the available C# and
  Unity compilation checks, resolve every error introduced by the change, and
  report any check that cannot run (for example, because the project is open
  in another Unity instance).
- Prefer targeted manual validation in the touched scene or mode.
- For shared gameplay changes, validation of offline and online behavior is
  mandatory under the regression contract above.
- If input flow changes, consider keyboard, controller, and mobile code paths.
- If persistence changes, consider both fresh saves and existing saves.
- Existing first-party Edit Mode coverage lives in
  `Assets/Tests/EditMode/BattleModeComEditModeTests.cs`. Inspect or extend it
  for covered COM/input helpers, but do not claim automated coverage unless the
  relevant tests were actually run.

## Safe defaults for agents

- When editing text files, always specify UTF-8 explicitly for both reads and
  writes; never rely on the shell or Python locale default. In Python, read
  with `encoding="utf-8-sig"` and write with `encoding="utf-8"`; preserve the
  existing newline style. A valid UTF-8 BOM is allowed, but must never be
  decoded as ANSI/Windows-1252 and written back as literal text.
- Before finalizing C# edits, inspect the first bytes of every changed `.cs`
  file and verify strict UTF-8 decoding. Reject a literal corrupted BOM
  (`\u00EF\u00BB\u00BF`, UTF-8 bytes `C3 AF C2 BB C2 BF`), duplicate BOMs,
  or replacement characters (`U+FFFD`). Remove only a confirmed corrupted
  prefix; do not globally strip non-ASCII characters or rewrite unrelated
  files. This byte-level check does not require Unity compilation.
- For every newly imported raster image, set the Unity Texture Importer's
  **Default** platform Compression setting to `None`, with platform overrides
  disabled, before finalizing the asset. Match this setting to existing enemy
  sprite sheets; do not force per-platform compression overrides.
- Avoid editing generated files under `Library/` or `Temp/`.
- Avoid moving or renaming assets casually, because Unity `.meta` pairing
  matters.
- Never reintroduce an API listed in "Deprecated Unity APIs" below.
- Before finalizing C# changes, check that every added or retained private
  field is read by runtime code. Remove obsolete serialized fields from their
  scene or prefab YAML at the same time, so CS0414 warnings do not conceal
  genuinely unused configuration.
- Do not clean unrelated untracked files or recovery scenes unless asked.
- If a task touches both code and Unity content, mention any scene or prefab
  follow-up that could not be validated from the terminal alone.

## Deprecated Unity APIs

Compiler warnings must stay at zero after every change. Use the replacement
column instead of the deprecated form, including in new code and in edits of
the embedded Mirror package.

| Since | Deprecated (warning) | Use instead |
| --- | --- | --- |
| 6000.5 | `UnityEngine.Object.GetInstanceID()` | `GetEntityId()`; for an `int` key, `GetEntityId().GetHashCode()` (project convention) |
| 6000.5 | `FindObjectsSortMode`, `FindObjectsByType<T>(FindObjectsSortMode)` | `FindObjectsByType<T>()`, or `FindObjectsByType<T>(FindObjectsInactive)` only when inactive objects are intentionally required |
| 6000.7 | `DEVELOPMENT_BUILD` symbol, e.g. `[Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]` (UAC0009) | `[System.Diagnostics.Conditional("DEBUG")]` (Unity defines `DEBUG` exactly for Editor or Development players); `Debug.isDebugBuild` for runtime checks |
| 6000.7 | `Assembly.Location` / `Assembly.CodeBase` (UAC0007, empty because Unity loads assemblies from streams) | `UnityEngine.AssemblyExtension.GetLoadedAssemblyPath(assembly)` |
| 6000.7 | `Material.SetInt`/`GetInt` on HLSL `int` uniforms, and any `Material.Get*` of a uniform that exists only in the `CBUFFER` (logs "doesn't have a float/int property"; the read fails) | Declare every uniform C# reads or writes in the shader `Properties` block (`[HideInInspector] _Count ("Count", Integer) = 0`; `Float`/`Vector` for others) and use `SetInteger`/`GetInteger` for `int`. `BlackoutShaderPropertiesRoundTripWithoutErrors` guards the blackout shaders |
| 6000.7 (URP 17.7) | `SetUpSpriteInstanceProperties()` in custom sprite shaders (removed; "undeclared identifier" only when a player build compiles the shader, not in `-nographics` EditMode tests) | Remove the call: `Core2D.hlsl` now maps `unity_SpriteProps`/`unity_SpriteColor` for instancing, as in URP's `Sprite-Unlit-Default.shader` |
| 6000.7 | `[SerializeField]` or public field whose type lacks `[Serializable]` (UAC1001/UAC1010) | Add `[System.Serializable]` to the type when it should be serialized, or `[System.NonSerialized]` to a runtime-only field |
| 6000.7 (Android) | `lib/arm64-v8a/libmain.so` loader (no longer in the APK; players load `libunity.so` directly) | Nothing in game code. `ua_host64` still starts through libmain, so `Tools/PortMaster/package_release.py` adds the hash-pinned 6000.6 loader `Tools/PortMaster/runtime/libmain.so` when the APK lacks it. Validate with `Tools/PortMaster/sandbox.py` after any engine or runtime change |

## Player status in commits

The starting values in `PlayerPersistentStats.PlayerState` are often raised for a
play session. No commit may carry them: `Tools/Git/pre-commit` takes life, bombs,
fire, speed, powers and mount back to the usual start, in the commit and in the file.
Git runs it through `.git/hooks/pre-commit`, which is not part of a clone. In a new
clone create that file, executable, with `#!/bin/sh` and `exec sh Tools/Git/pre-commit`.
Never commit with `--no-verify`.

## Private HML changelog

For player-facing releases, write one complete English sentence per change in
the commit body, prefixed with `HML-EN: `. Describe the specific behavior players
will notice. Avoid bare category labels and unverified performance claims.
For commits already created, reviewed lines in the same format can be supplied
in `Tools/Ci/hml_notes/<full-commit-sha>.txt` before publication.
