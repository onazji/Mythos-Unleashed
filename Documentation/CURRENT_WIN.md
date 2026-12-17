# Current Win

## Milestone

- **Win:** 08C-2 — runtime-generated WindWard maze entered from the Museum portal
- **State:** Creator Play Mode accepted; Win 08 complete and pending authorized Git closure.
- **Branch inspected:** `main`
- **Checkpoint date:** 2026-12-17

## Authority and constraints

- The creator approved the safer generation sequence on 2026-12-01 and personally performed the Unity Play Mode validation.
- Use one project-owned expedition initializer from the existing Museum portal: fresh seed per request, duplicate-request guard, existing `SceneTransit`/`SceneLoader`, and one-time seed consumption in WindWard.
- Only for a pending expedition, synchronously build with the installed Dungeon Architect before `LevelManager.Start`; validate layout/tilemap, exactly one active `MazeSpawnpoint` with a valid checkpoint, and one valid boss encounter; assign the generated entrance as the runtime checkpoint before player placement.
- Clear the boss-side fallback. On generation failure, recover once to the Museum through the existing loading flow without overlapping transitions; stop if safe recovery cannot be kept within scope.
- Preserve all pre-existing local work, the accepted Oasis/Museum gateway, Bootstrap, LivingTheme, existing boss/reward/return-portal behavior, and separate Seer art. Keep `START AT MUSEUM` enabled and `NEW MAZE EXPEDITION` disabled.
- Do not edit vendor, Dungeon Architect flow, or theme content; add fragments, replicas, pedestal, or a reward-gated portal; enter Unity Play Mode; stage; commit; push; start Win 09; or select another milestone.

## Verified checkpoint

- The Museum portal is already configured for scene `WindWard` and requested spawn point `MazeSpawnpoint`; both Museum and WindWard scenes are in Editor Build Settings.
- `WindWard.unity` already contains a Dungeon Architect Grid Flow dungeon configured with project-owned `WindWard_Minimalflow.asset` and `LivingTheme.asset`.
- The current maze is serialized as generated scene content with fixed seed `1903588591` and `isLayoutBuilt: 1`.
- Dungeon Architect provides native `Dungeon.Build()` and `Dungeon.RandomizeSeed()` capabilities, but no project-owned runtime code calls them and no serialized `Build` callback was found. Portal entry therefore loads the existing baked maze rather than generating a fresh runtime maze.
- The flow/theme chain points its `SpawnPoint` marker to the project-owned `EntryMarker.prefab`, whose `SpawnPoint` component is named `MazeSpawnpoint`. The current baked EntryMarker instance explicitly removes that component, however, so the requested named arrival is not statically valid in the loaded scene and placement can only fall back to the LevelManager checkpoint. The existing `EntryPlacer` is editor tooling (`UnityEditor`, `EditorApplication.delayCall`, and `DestroyImmediate`), not a runtime solution.
- The untracked root `Assets/DungeonGridFlow.asset` is an empty, unwired Grid Flow graph and was left untouched.
- The prior checkpoint's incorrect Main Menu interpretation was corrected: `START AT MUSEUM` is interactable and `NEW MAZE EXPEDITION` remains non-interactable. All other menu changes, Seer art, and pre-existing local work remain untouched.
- TopDown Engine's `LevelManager` performs only singleton/collider setup in `Awake` and starts character initialization and placement from its default-order `Start`. The WindWard initializer runs in `Start` at execution order `-100`, after Dungeon Architect initializes its private builder/model/provider references in `Awake` and before `LevelManager.Start`. Persistent-player scene placement also waits one frame after `sceneLoaded`.
- The accepted flow emits `SpawnPoint` and `BOSS MARKER`; the unchanged `LivingTheme.asset` maps them to `EntryMarker.prefab` and `WindWardBossEncounter.prefab`. The entry prefab has `MazeSpawnpoint` plus an active TopDown Engine checkpoint, and the boss prefab retains its assigned Health, relic reward, and return portal.

## What changed in this checkpoint

- Added the reusable “Continue current win” rule to `AGENTS.md`.
- Created this progress file because none existed.
- Restored only the prior checkpoint's `START AT MUSEUM` interactable flag to `1`; its existing code and event wiring remain intact, and `NEW MAZE EXPEDITION` remains disabled.
- Added one project-owned `WindWardExpeditionInitializer` to the existing Museum portal and the existing WindWard Dungeon Architect root. A portal request creates a fresh seed, rejects duplicates, and leaves seed ownership pending until WindWard consumes it once.
- Extended the project-owned portal/loader path with an approval hook, synchronous overlapping-load rejection, and one queued recovery destination. A failed pending build disables `LevelManager`, clears the pending spawn, and queues Museum once through the same loader instead of starting a competing transition.
- For a pending expedition only, WindWard clears the serialized boss-side test checkpoint, removes only non-external scene objects tagged as belonging to that Dungeon Architect dungeon, builds synchronously, validates layout/tilemap, exactly one active `MazeSpawnpoint` with its checkpoint, and exactly one configured active boss encounter, then assigns the entrance to both runtime LevelManager checkpoint fields.
- Added a read-only boss configuration validity property; boss, reward, and return-portal behavior was not changed.
- Corrected the generation hook from `Awake` to execution-order `-100` `Start`. The recorded creator test proved the earlier `Awake` ordering was too early for Dungeon Architect's own default-order `Awake` initialization.
- Recorded the creator's accepted Play Mode retest and prior successful expedition evidence on 2026-12-17; no gameplay files were changed for this documentation checkpoint.

## Validation

- Passed static reference checks for the Museum → `WindWard` portal, both initializer scene components, Dungeon/LevelManager assignments, synchronous `asyncBuild: 0`, unchanged flow/theme references, generated-entry prefab configuration, and boss prefab configuration.
- Passed lifecycle inspection for execution order `-100` versus `LevelManager.Start` and the one-frame persistent-player placement path.
- Passed source inspection for fresh seeds, duplicate request rejection, one-time consumption, generated-content replacement, boss-side fallback clearing, success validation, and single queued Museum recovery with overlapping loads rejected.
- Passed targeted `git diff --check`; only line-ending notices remain. No vendor, package, Bootstrap, Dungeon Architect flow/theme, Seer art, or other creator work was changed by this checkpoint.
- Creator Play Mode retest passed on 2026-12-17 with another successful gameplay loop through the Museum and WindWard maze.
- Creator testing confirms successful runtime maze generation, validated expedition seeds, different seeds and generated layouts between expeditions, correct Seer placement at `MazeSpawnpoint`, and successful complete expedition traversal.
- The prior recorded recovery and `Dungeon.Build()` initialization failure are superseded by the corrected lifecycle and accepted creator Play Mode results.
- Source inspection confirms `Dungeon.Awake()` calls its private `Initialize()`, while both Dungeon Architect and TopDown Engine otherwise use default execution order. Moving generation to initializer `Start` at `-100` preserves the required ordering: all Dungeon Architect `Awake` initialization first, generation/validation second, `LevelManager.Start` third.

## Exact next step

Await creator authorization to stage the accepted 13-file Win 08 closure set.
