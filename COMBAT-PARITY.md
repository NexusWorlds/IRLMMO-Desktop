# Combat parity audit - desktop Alpha 0.0.34

Android source root: `IRLMMO.Android/app/src/main/java/com/nexusworlds/irlmmo/` (read-only). Preserve the shared editor layout and real server rules. Desktop-specific key labels are a platform overlay, not an alteration of the authored layout.

| Android source | Desktop port / verification |
|---|---|
| `CombatEncounterActivity.kt` (`applySnapshot`, `updateServerClock`, `refreshTimersAndButtons`, `submitAbility`, `registerCombatHandlers`) | Server-clock anchored timing, 100 ms display refresh, distinct ability/global recovery gates, queue and stun gates; SignalR `SubmitCombatAction`, REST fallback with same action identifier. |
| `CombatPresentationPolicy.kt` `globalCooldown`, `CombatBattleViews.kt` `CooldownOverlayView`, `CombatAbilityButtonView.updateState` | Longer remaining cooldown wins, with its own duration as denominator. Dim unavailable icon and show countdown; menu exemption. |
| `CombatReactionTiming.kt`, `AngelPresentation.kt` `stunUntil` | Recovery/global/individual cooldown deadline, commitment speed, snare and Hunter ranged reductions; ordinary selected-enemy interrupt timing and explicit interruptibility; timed stun effects. |
| `HunterCombatPresentation.kt`, `HunterCompanionPresentation.kt`, `CombatCompanionPresentation.kt` | Opening impact windows and competition for stacks, USE/KEEP/RENEW/weak marks, cast delay/interrupt, pet ward opportunity and command availability. |
| `CombatTacticalPresentation.kt`, `WarriorCombatPresentation.kt`, `CombatPresentationPolicy.kt` | Selected Paladin Oath marks and bonus windows, Warrior Edge/strike window, weapon/shield prerequisites and interrupt cue. |
| `CombatEncounterActivity.kt`, `AuthApiClient.kt`, `CombatModels.kt` | Independently fetch combat loadout and active abilities including phrasebook; compose the class-matched loadout for presentation without changing server revisions. |
| `BardCombatPresentation.kt`, `BardCombatPresentationTest.kt` | Server-projected valid next notes, phrase prefix/expiry, current harmony, waiting state, next-note and role cues, phrasebook and cooldowns, SHIFT and Strum. Test uses Android's deliberately non-production Song A/B fixture. |
| `MageCombatPresentation.kt` | Threads, Knot outcome, Combust condition, empty-thread gates and ward targeting. |
| `PriestCombatPresentation.kt`, `CombatAllyTargetingController.kt` | Grace, healing/offensive cues, Purify filtering, downed-human revival with actual party-roster verification and avatar highlighting. |
| `ChloromancerCombatPresentation.kt` | Lifeweave remainder, support/damage marks, healing and line cues, verified downed ally targeting. |
| `DarkKnightCombatPresentation.kt` | Corruption bands and projection, shield prerequisites, ward and relief cues. |
| `NecromancerCombatPresentation.kt`, `CombatClassPetCommandController.kt` | Owned skeleton, reanimate/mend/focus/recall/frenzy/wrath, talent gating, Wither/Soul Spear and execute cues. |
| `WarlockCombatPresentation.kt`, `CombatClassPetCommandController.kt` | Doctrine, owned demon, downed-only Rebind, utility-slot Lifepledge, HP-price projection and committed channel progress. |
| `CombatConsumableController.kt`, `ConsumableUseModels.kt` | Slot seven is the Android Bag popup, actual eligible inventory items, shared family cooldowns, row-versioned server use. Retreat remains click-only. |

## Presentation and recovery in 0.0.27

| Android references | Desktop implementation and local checks |
|---|---|
| CombatCastPresentation, CombatCastViews, CombatBattleViews, CombatInspection | Cast deadlines, target and incoming threat order, interruptibility, cast icons, enrage clock, two rotating recommendation arcs and inspection by hold or right click. The action bar compares remaining global and individual cooldowns using server milliseconds. A monotonic clock includes time spent loading definitions and guards against old timestamps. |
| CombatVfx, CombatEffectPresentationController, CombatFeedbackPresentationController, CombatEventPresentationController | The import extracts 34 sheets and 164 mappings for commitments, damage, healing and revival. CombatFeedback, CombatEvents and CombatMechanicVisuals handle looping and one-shot effects, shields, aura bands, siphons, cast and impact animation, floating text and announcements. Tests decode every sheet, cover one impact per class, and check history and duplicate suppression. The 24 MiB decoded sheet cache shares shield artwork with bubble crops. Active clips keep their own references until playback finishes. The 34 packaged WebP files match their Android sources byte for byte. |
| GameplayAudioController, GameEffectPlayer, GameAudioChannel, GameSoundtrack | CombatSound and GameAudio handle overlapping sounds, Bard notes, battle and result music. Tests decode all 53 short samples and mix simultaneous notes. The separate muted Windows test checks all 12 music files and the output device. |
| CombatProgressMonitor, CombatSessionRecovery, CombatEncounterActivity | Simulation ticks drive the 8 s silence check, 5 s stall retry and 2 s follow-up after REST progress. Tests include queued commands, a fresh session, local withdrawal, retreat while the party continues, and pending defeat with an exact release deadline. The disconnected Windows client also keeps a REST fallback. |
| CombatConsumableController, ConsumableUseModels, InventoryModal, WorldActionPresentationController | Combat and inventory share the four consumable profiles. Health and mana wait for the corresponding animation after an accepted use. Elixir tints use the Android item families. |
| WorldCharacterStateController, LevelUpCelebration, SpineWorldAvatarView | Return from combat refreshes character data and removes the defeated encounter spawn. Class and skinning level notices use server rewards. Periodic world vitals reject stale or mismatched updates. Spine one-shot poses use a separate playback clock. |

## Defeat and input in 0.0.28

Combat slots preserve accessibility names while suppressing the native hover text, including disabled Bard notes. Right-click and hold retain the ability detail card. Returning to the world requests authoritative revival state. The ghost HUD and Veilkeeper interaction tests use local states and mock HTTP requests. See PORT-PARITY.md for remaining group support and live verification.

## Desktop audio in 0.0.29

Android GameEffectPlayer, GameplayAudioController, IRLMMOApplication, GameAudioChannel, SoundSettingsPanel, GameMusicController and CombatAudioPolicyTest inform the channel curves, critical pitch, priorities, duplicate suppression and stream limits. The desktop mixer uses four UI and ten combat voices, an independent world effects channel, six 10 ms Windows output blocks and sample-based delays. It fades voice changes, interpolates pitched cues and limits the combined stereo signal before converting to 16-bit PCM. Windows effects and music output are intentionally quieter at the same slider values. Audio device tests use digital silence. Listener comfort and speaker-specific distortion require listening on the target hardware.

## Map deaths in 0.0.30

Returning from victory removes the live encounter target, its plate and radar marker immediately. A separate visual at its last location plays the original dead animation once. Local tests cover the imported slime sheet, final frame, repeated snapshots, stale versions, same-species neighbours and a new life with the same spawn ID. Live server playback still needs confirmation.

## Multiplayer changes in 0.0.31

CombatRaidPresentation scopes the Android roster before layout. The desktop equivalent in CombatApi retains enemies, group members and their pets. Cross-group focus targets stay outside selectable participants. CombatView uses the shared focus frame and falls back to highest attention when the enemy has no explicit target. Party changes invalidate pending downed selections and request an authoritative combat snapshot. Closed encounter errors return to the world. Temporary failures keep the session available for recovery.

Local fixtures cover scoped participants, remote boss focus, attention fallback and closure classification. Reconnect timing and cross-client synchronization still require a live party.

## Remaining before combat is declared Android-equivalent

- Not all branches and exact presentation strings of the Android class-specific policies have been translated and tested. Detailed per-class situation text, every tactical recommendation/bonus and talent combination, all encounter protection and managed/scripted reinforcement combinations, and precise effect/audio timing remain open. The current pass tests at least one scenario per class, not every ability's live acceptance or balance.
- Remaining work includes pet command layout, exhaustive ability details and recommendation branches, scripted boss encounters, live raid transitions, group recovery, rolls, honours and result screens. WPF currently approximates Android additive glow with two drawing passes. Effect blend, audio latency, animation timing and editor states still need matched device captures.
- Compare identical live fights on Android and desktop for all classes and parties (including network response, command queue/interrupt, group synchronization, and visual states). Automated tests use local fixtures only; no live account mutation was performed.

See `PORT-PARITY.md` for the broader source review and explicit gaps. Every future desktop port must follow the Android-first audit recorded in `AGENTS.md`.
