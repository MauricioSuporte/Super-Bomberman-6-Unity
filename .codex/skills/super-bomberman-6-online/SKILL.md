---
name: super-bomberman-6-online
description: Implement, debug, or polish Mirror multiplayer in Super Bomberman 6 Unity, including room slots, Battle Mode configuration, character selection, network gameplay, pause, round results, and coordinated scene transitions. Use for online changes or shared gameplay changes that affect network authority or presentation.
---

# Super Bomberman 6 Online

Extend the existing scene-driven game and `BombermanNetworkManager` partials.
Follow the active checkout's `AGENTS.md` and
[the mandatory offline/online regression contract](../../../Docs/multiplayer/contrato-validacao-offline-online.md).
The prediction checklist is complete in its documented scope; every new feature
still needs authority/replication/presentation integration and full validation.
Do not use old Battle-only descriptions to exempt cooperative content.

## Find the live implementation

Use the original repository `C:/Users/mauri/source/repos/Super-Bomberman-6-Unity`
on `v0.5.0` by default. The user requested retiring the `.codex` worktrees;
do not create another worktree unless explicitly requested.

Confirm checkout, branch, dirty files, Unity version, package manifest and
enabled scenes. A fork PR, an open Editor and the shell can refer to different
checkouts. Verify the Editor project root before using Unity MCP. Do not assume
the PR's original feature branch is the current integration branch or that
session changes have been committed.

Read `Docs/multiplayer/online-battle-flow.md` and the touched runtime owners.
`plano-multiplayer.md`, `netcode-architecture.md`, `mirror-battlemode-poc.md`
and `lobby-plan.md` record useful PR history and future goals. Some assertions
(no lobby, IMGUI UI, fully server-simulated movement, lobby return after a
completed match, old engine versions and line numbers) are obsolete. Resolve
conflicts against current code and the latest user requirements.

## Load the relevant reference

- [Architecture](references/architecture.md): room/configuration flow,
  actual authority, persistence, spawn, skins and pause owners.
- [Failure patterns](references/failure-patterns.md): PR integration, client
  UI remnants, audiovisual transitions, celebrations and repeated rounds.
- [Validation](references/validation.md): multiplayer reproduction, available
  tests, compilation limits and areas still needing polish.

For input latency, rollback, bomb motion or tile-to-tile bounce presentation, use
[the prediction companion](../super-bomberman-6-online-prediction/SKILL.md).

## Offline, host and client parity

Every change to shared gameplay or presentation must preserve the same game
rules and visible results in Offline (including local 2P), host, owner client
and observing clients. Authority and replication paths differ; that must not
change skins, pickup effects, HUD values, mounts, death or round outcomes.

- Shared prefabs contain NetworkBehaviours even during offline play. Guard
  network update/apply paths with an active online session and an initialized
  network identity that is actually a server or client. `!isServer` alone does
  not identify a client: it is also true on offline prefab instances. Never
  apply default SyncVars to local persistent/runtime state or disable local
  animation drivers before a network player has started.
- Preserve the existing ownership model: the server decides gameplay, owner
  clients drive authorized movement/animation, and observers display replicated
  results. Do not fix one role by making another role skip required behavior or
  by running an authoritative effect twice on the host.
- For touched behavior, check Offline with distinct P1/P2 selections, host,
  owner client and observer client. Trace selection, spawn, pickups, HUD,
  mount transitions and repeated scene/round entry where relevant. Include a
  regression check that unspawned network components cannot overwrite local
  character/skin or collected items. Report untested roles explicitly;
  compilation and unspawned-component tests do not prove two-peer gameplay.

## Invariants

- The server owns P1-P6 slot assignments, rules, damage, gameplay RNG, gameplay
  spawns, scores and scene transitions. Connection id, player id and local
  hardware input slot are different identities.
- Human movement and normal player animation currently use owner simulation
  and ClientToServer replication. COM movement/player animation are simulated
  on the server. Inspect `PredictLocally`, `isOwned` and `syncDirection` before
  adding a gate; `ShouldSimulateLocally` alone does not describe this model.
- Only the room owner edits configuration or navigates the online pause menu. Participants may pause or resume gameplay with Start. Each participant controls
  only their character-selection turn using local P1 controls.
- Room configuration is a temporary `SaveSystem` copy. Do not write it into
  a client's offline save or clamp a remote skin against the observer's unlocks.
- Presentation accompanies authority: cursor/frame, sound, confirmation, blink,
  fade, victory, scoreboard and Win Match. Scene/step replication is insufficient.
- Reuse local victory/draw choreography. A completed online match returns all
  peers to Battle Mode Stage Select with room settings retained. Lobby return
  serves the existing disconnection/reconfiguration path.
- Deaths during spawn protection or Revenge swaps remain pending. Reevaluate
  when ready, reset readiness each round and retain cumulative match wins.
- The OnlineLobby UI (`OnlineLobbyMenu` partials) is built in code on the
  256x224 frame with PressStart2P at 6px (~36 chars per line). Its screens
  share fixed regions: info bar/header at the top, content, primary action,
  secondary row and a controls hint bar at y=-85. Focus is one gold treatment;
  navigation is spatial (`Neighbour`), so new controls only need a position and
  `AddNavigationButton`. Room name/privacy in the waiting room are a client-side
  cache from the listing (`RememberJoinedRoom`), not wire state. New strings go
  in `OnlineRoomText` for all four languages; check them in the
  `LobbyScreensKeepRegionsHintsAndSpatialNavigation` captures
  (`Captures/OnlineLobby/redesign-*.png`). PressStart2P squashes accented
  capitals (Ú, Ê, Í); that is the font, not a fallback bug.

Trace changes through sender, authority validation, receiver, runtime cache,
presenter and scene/prefab wiring. Extend current owners instead of adding a
parallel lobby or match flow. Preserve Offline. Run the checks required by
`AGENTS.md`; distinguish tests added, tests run, user-reported success and
unvalidated polish. Use the general project skill when broader gameplay or
rendering conventions are relevant and that skill is available.
