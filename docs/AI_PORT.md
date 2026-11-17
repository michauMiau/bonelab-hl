# Half-Life 1 AI -> BONELAB: feasibility

Measured against the Il2Cpp assemblies generated for this build, not against
memory of either game. Every claim names the type it came from.

## Verdict

**The behaviour is portable. The characters are not.**

Half-Life's AI is a state machine plus a scripted-sequence system plus a node
graph. Bonelab's `Marrow.AI` / `Marrow.PuppetMasta` has an equivalent state
machine, an equivalent scripted-sequence system and a waypoint system. Mapping
the logic is realistic.

What does not map is the body. A Bonelab NPC is a `PuppetMaster` ragdoll with
muscles, an `Animator` and `HumanBodyBones` contact points
(`Marrow.PuppetMasta.BehaviourBase`); a Half-Life NPC is a sprite-based MDL with
a list of animation sequences. There is no rigged HL1 character in the build and
no way to author one here, because that needs the Unity editor and an import
pipeline. So "port the AI" can mean the *logic*, but not "put a scientist in the
map that moves like the HL1 scientist" without new art.

## What HL1 actually asks for

From `c1a0.bsp` (252 entities, 32 classnames):

- 47 `scripted_sequence`, 11 `multi_manager`, 14 `scripted_sentence`,
  15 `ambient_generic`
- 32 `info_node` (the navigation graph)
- 9 `monster_scientist` + 4 `monster_sitting_scientist` + 2 `monster_barney` +
  1 `monster_gman`
- 11 `multi_manager` driving the intro logic

The monster entities carry `health`, `sequence`, `hint`, `squadname` and a
`model`. Their behaviour is: idle, alert, chase, melee or ranged attack, pain,
dead - plus `scripted_sequence` to walk a node path and play a sequence.

## The mapping

| HL1 | BONELAB | Notes |
| --- | --- | --- |
| monster idle / roam | `BaseEnemyConfig` `roamWanders`, `roamSpeed`, `roamRange` | `restingUsage` / `roamUsage` |
| monster alert / investigate | `investigateRange`, `investigateTimeout` | `investigateUsage` |
| monster chase / attack | `activeRange`, `agroedSpeed`, `breakAgroTargetDistance` | `agroedUsage`, `engagedUsage` |
| melee attack | `meleeAttackMask`, `enableThrowAttack` | `BehaviourBase.OnMuscleHit` |
| gun attack | `gunRange`, `gunCooldown`, `burstSize`, `clipSize`, `accuracy` | `agroedUsage` |
| pain / death | `OnDeath()`, `OnResurrection()`, `healthSettings` | `AIBrain.isDead` |
| `scripted_sequence` | `Encounter` + `EncounterProfile` + `SpawnGroup` | `spawnOrder`, `StartEncounter`, `WarmupEncounter`, `OnComplete` |
| `multi_manager` | `SpawnGroup` delays + our own dispatcher | `initialGroupDelay`, `spawnInterval`, `despawnInterval` |
| `info_node` graph | `SpawnAISettings.orderedWaypointList`, `GetClosestWaypoint` | `RoamMode`, `WaypointEvalMode`, `SplineContainer` |
| wander bounds | `RoamArea` | `GetRoamTarget()` |
| `scripted_sentence` / `ambient_generic` | `Marrow.Audio.ManagedAudioPlayer` | needs the `.wav` as an `AudioClip` |
| monster `hint` nodes | no equivalent | HL1 hint types (ladder, duck, corner) are baked into the AI, not the map |

`AIBrain.MentalState` plus the per-state `UsageSettings` on `BaseEnemyConfig`
(`restingUsage`, `roamUsage`, `investigateUsage`, `engagedUsage`, `agroedUsage`)
are the direct counterpart of HL1's per-state animation selection: HL1 picks a
sequence by state, Bonelab picks a `UsageSettings` set by state.

## Cost drivers

1. **Art, and it dominates.** A rigged, humanoid, humanoid-bone-compatible
   character with HL1's sequences as clips. Nothing else on this list is close.
2. **Animation.** `BehaviourBase.FindClipByName` / `contactAnimName` select
   clips by name; the HL1 sequences would have to exist as clips with those
   names.
3. **Node graph conversion.** 32 `info_node` in c1a0 -> waypoint list; the
   `info_node` `hint` field has no Bonelab meaning and would be dropped.
4. **No headless verification.** Every one of these paths needs a running game
   to confirm, and this build dies on a page fault before the player rig exists.

## What is actually worth doing

The cheapest useful increment is not a monster - it is `scripted_sequence`:
`Encounter` already is a scripted sequence runner, so HL1's intro (the scientist
walking, the sitting NPCs talking, the gman) is expressible with the framework
that ships. It still needs characters, but it needs no new AI code.

Below that, the state-machine mapping is mechanical once a character exists:
`BaseEnemyConfig` is a data asset, so an HL1 monster becomes a config plus a
couple of `UsageSettings`.

## Source

Type and member names above were read out of the generated
`MelonLoader/Il2CppAssemblies` for this build (`Il2CppSLZ.Marrow.dll`,
`Assembly-CSharp.dll`).
