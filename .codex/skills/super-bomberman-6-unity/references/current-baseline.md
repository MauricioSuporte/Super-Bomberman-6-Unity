# Current baseline

Snapshot updated 2026-10-12. Verify the active tree rather than treating this
date as a release marker. The default workspace is the original repository at
`C:/Users/mauri/source/repos/Super-Bomberman-6-Unity`, branch `v0.5.0`.
The user requested working only in this checkout; do not create a worktree
unless explicitly requested. `codex/online-battle-flow` and `mirror-pr7` are
historical integration worktrees, now retired.

## Rendering and engine

The inspected checkout uses Unity 6000.7.1f1; repository instructions/old plans
may mention earlier versions. Resolve the live version from ProjectVersion.
The game uses URP with the 2D renderer, not Built-in. Graphics/Quality point to
`Assets/Settings/SuperBombermanURP.asset`; the renderer is
`Assets/Settings/SuperBombermanRenderer2D.asset`.

Preserve `Assets/Scripts/Camera/UrpPixelPerfectCameraFallback.cs`. The legacy
PixelPerfectCamera Built-in path does not provide the intended URP viewport.
The game baseline is PPU 16, 256x224 reference and integer scaling.
Safe-frame UI uses `PixelPerfectViewport` and `UICameraViewportFitter`, not
Camera.rect alone. New/migrated shaders use URP-compatible HLSL. New raster
assets use Default compression None with platform overrides disabled.

Deprecated Unity APIs and their replacements (GetInstanceID, FindObjectsSortMode,
DEVELOPMENT_BUILD, Assembly.Location/CodeBase, non-[Serializable] fields) are
tracked in the "Deprecated Unity APIs" table of AGENTS.md; keep compiler
warnings at zero and add new rows there when an upgrade deprecates more.
Do not rewrite unrelated assets merely to address these warnings.

## Online and offline coexist

Title Battle Mode offers Offline first, then Online. Offline opens the existing
BattleModeMenu; Online opens the shared OnlineLobby before native configuration.
The current directory/runtime has Battle Mode, Normal Game and Boss Rush room
modes and cooperative Stage_* flows. Verify the touched mode in current code;
old Battle-only/future-work descriptions are not an offline-only exemption.
Use the permanent parity contract and dated checklist evidence rather than
assuming every combination has universal manual acceptance.

The server owns room ids, configuration, gameplay decisions and scene changes;
human movement/normal player animation currently use owner simulation and
ClientToServer replication. COM simulate on the server. Client menu panels
observe the host, except each participant's sequential character-selection turn.
Pause is controlled by the host and presented on every peer.

Results reuse local celebration, scoreboard and Win Match presentation. A
completed online match returns to Stage Select retaining room settings;
ordinary round reloads retain wins. Death checks during spawn grace remain
pending until readiness. Read the online companion for exact owners and known
failure paths, rather than restoring obsolete shortcut behavior from old plans.

## Save, selection and audio boundaries

Public SaveSystem configuration setters often save internally. For offline
direct Data changes/non-saving setters, inspect whether an explicit Save is
needed. Online Battle uses temporary BattleData/BattleConfigurationData and a
snapshot whitelist; those setters intentionally do not persist room settings.
Do not mix room settings with campaign slots, local controls or unlocks.
Audio/voice settings intentionally use GameAudioSettings/PlayerPrefs.

Per-slot online character/skin choices populate base and runtime player state
before spawn and initial SyncVars. Render remote skins using the generated
catalog, without the observer's unlock clamp. Preserve local choice validation
and ordinary offline persistence.

## Verification and remaining scope

Run checks required by AGENTS for runtime/content edits and report blocked
Unity checks explicitly. C# compilation does not prove scene wiring or a
two-peer session. New tests are not automatically executed coverage. A connected
MCP instance must be checked against the intended checkout before use.

The user has tested the initial online and repeated-round fixes successfully;
this does not certify all arenas, mounts, abilities, network latency or input
platforms. Existing multiplayer plans contain historical audits and future
goals; current source and `Docs/multiplayer/online-battle-flow.md` take precedence.
