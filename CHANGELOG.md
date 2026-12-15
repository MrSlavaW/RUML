# Changelog

## [2.6.1] - 2026-12-15

### Fixed
- Removed a leftover diagnostic startup log line (AffinityVariantDef DawnCloud label dump) added during troubleshooting; it fired on every launch.

## [2.6.0] - 2026-12-15

### Added
- Hardcoded-string patching extended: sink prefixes on `Widgets.Label`/`LabelMultiline`/`ButtonText` and `TooltipHandler.TipRegion` (catches draw calls from methods the transpiler can't patch), transpiler over `ForgeWindow` (Combo Forge / Martial Schools window) and `StyleArts` (technique names), and a postfix on ManaOdyssey `Affinities.Label` that returns the pack injection for the variant directly (grimoire names/effects are drawn from a catalog built before language injection). Dictionary grew from 65 to ~1265 literals (ForgeWindow UI, technique names, ManaOdyssey variant labels/effects aligned from defs↔pack).

### Fixed
- MANA_ODYSSEY pack grammar: `MO_Grimoire_Of` template no longer produces case errors («из ОБЛАКО» -> bare parent name in apposition); «щитит» wording in Grimoire lines for Earth/Light replaced with «защищает».

## [2.5.1] - 2026-12-15

### Fixed
- IsekaiOverkill string patcher (2.5.0) missed the actual draw methods: `Assembly.GetTypes()` returns only top-level types (the draw code lives on `BodyTab` and its nested patch classes; nested `Artwork` only holds textures). The patcher now walks `BodyTab` and all its nested types.

## [2.5.0] - 2026-12-15

### Added
- Runtime translation of hardcoded UI strings in MANA ODYSSEY: MARTIAL ARTS UNLIMITED (IsekaiOverkill): its weapon/body card draws labels as C# string literals, bypassing the language system (invisible to packs and the auditor). When Harmony and IsekaiOverkill are both loaded, RUML applies a transpiler that swaps those literals for Russian at draw time (BodyTab.Artwork methods, ArtsBook.Label/Requirement), gated on the Russian target language; without Harmony or the addon, RUML behaves exactly as before.

## [2.4.5] - 2026-12-15

### Fixed
- Auditor backing-field skip (2.4.4) widened: any suggested injection path containing `<` or `>` is skipped, not only the current `k__BackingField` compiler convention — such paths can never be DefInjected XML element names regardless of compiler/language-version naming.

## [2.4.4] - 2026-12-15

### Fixed
- Auditor no longer counts backing-field injection paths (`<...>k__BackingField...gizmoLabel`) as missing translations: they cannot be expressed as DefInjected XML element names (angle brackets are illegal in tag names), their visible text is the referenced def's own label (translated separately), and they previously produced malformed template files on export.

## [2.4.3] - 2026-12-15

### Fixed
- Custom-def-type registration (2.4.2) stopped at the first pack sharing a def type: once one LFS mod filled the `ModThemeDef` package, every other LFS pack (and every `ProcessDef` pack) was skipped, so their defs still showed as missing in the auditor. Registration now skips only types vanilla itself resolves by short folder name and merges injections from all packs of a custom type.

## [2.4.2] - 2026-12-15

### Fixed
- DefInjected folders for custom def types (folder named by short type name, e.g. `ModThemeDef`, `CardBlockDef`) were skipped by vanilla entirely: `LoadedLanguage` resolves the folder to a type via `GenTypes.GetTypeInAnyAssembly`, which only matches full type names (plus Verse/RimWorld ignored namespaces). RUML now registers those packs' injections itself (short-name type resolution over Def subclasses, mirroring vanilla path/translation processing) at language load/reload, so custom-typed defs get translated and the auditor no longer reports them as missing. Standard-typed packs already loaded by vanilla are untouched.

## [2.4.1] - 2026-12-15

### Fixed
- Cloud packs whose files share a relative path under `Languages/Russian/...` (e.g. `lurw_Keyed.xml` in two LFS mods, `alpha__*.xml` in Alpha Books/Crafts) were silently dropped by vanilla `LoadedLanguage`, which deduplicates files by relative path per ModContentPack — all downloaded author folders belong to RUML's single pack, so only the first pack won and the auditor reported 0% for the losers despite the pack being installed. RUML now renames colliding pack files with a per-mod slug suffix on startup, after single installs, and after batch downloads, making every relative path unique so all packs load. The template pipeline applies the same unique naming to newly built packs.

## [2.4.0] - 2026-12-15

### Added
- Cloud tab: "Download by Filter" button downloads all missing and outdated translations matching the current filters (author / search / language / status). One version per mod is picked (selected author in settings wins, then the installed version, then the first catalog version); installed up-to-date packs are skipped and counted in the final message. Freshly downloaded packs are enabled and their author selected, like single installs. The batch installer was generalized (shared by update flows and bulk download) with per-flow status/message keys.

## [2.3.1] - 2026-12-15

### Fixed
- Auditor tab now shows progress: while an audit runs, the status line switches to "Running translation audit..." and the Run/Repeat buttons are disabled (previously the audit tab gave no feedback at all — the status ribbon is only drawn on the Installed/Cloud tabs).
- Audit completion and failure are now surfaced with in-game messages (a failed audit previously failed silently).
- Keyed-string audit is now a single pass over all keyed replacements routed by longest folder-prefix match. Previously every key was scanned once per targeted mod (with `Path.GetFullPath` per pair), so audits with hundreds of selected mods ran silently in the background for minutes.

## [2.3.0] - 2026-12-15

Internal refactoring, phases 7-8 (pipeline + state):
- Phase 7 measured and completed: the disk-rescan fallback in `ApplyDirectInjections` (re-reading external pack XML on every startup/reload) was removed. A sentinel-def spike on the isolated test profile proved the vanilla pipeline applies external-pack translations on its own (with direct injection fully disabled, the sentinel label still became Russian), consistent with the decompiled 1.7 `LoadedLanguage` (dynamic `AllDirectories`, `LoadData` rescan). The in-memory direct apply remains for stage/custom fields vanilla may not resolve (documented deviation). Hot-reload was not click-tested; it uses the same dynamic rescan mechanism.
- Phase 8: cloud shared state (`Items`, `IsBusy`, `StatusMessage`, `DownloadPercent`, `CurrentActionItem`) is now lock-guarded properties instead of bare public fields written from ThreadPool threads; readers take list snapshots. Cloud completion callbacks are marshaled to the main thread via `LongEventHandler` (previously invoked directly on pool threads in two paths). Empty stub `LoadDefaultShowcaseItems` deleted. Defensive null-recreation removed from settings accessors (initializers + `ExposeData` recreation remain the safety net; existing settings files load unchanged).

## [2.2.0] - 2026-12-15

Internal refactoring, phase 6 (stage handling), and phase 7 outcome:
- Hediff/Thought stage handling unified behind shared helpers (`GetStagesList`, string-field get/set, `ResetCachedLabelCap`) in both the sanitizer and the auditor — four duplicated stage-resolution blocks removed. Two deliberate micro-differences vs the old code: `ThoughtStage.description` now goes through the same reflection path as everything else (equivalent), and `cachedLabelCap` is now reset for Hediff stages too (previously only Thought stages).
- Phase 7 spike (replacing direct injection + disk rescan with the vanilla language pipeline) was attempted but could not be measured: test launches stall in `ModLister` metadata validation while RimStack holds the workshop folder. Static evidence from the decompiled 1.7 `Verse.LoadedLanguage` shows `AllDirectories` is a live getter over `RunningMods × foldersToLoadDescendingOrder`, so vanilla `LoadData()` does rescan external folders on reload — but startup timing (language load vs RUML ctor) remains unproven without a sentinel run. The disk-rescan fallback is therefore **retained** until the spike can be measured with RimStack closed; no pipeline behavior changes in this release.

## [2.1.2] - 2026-12-15

Internal refactoring, phase 5 (translation detector):
- Target-mod resolution now uses documented deterministic evidence rules (declared dependency wins; otherwise two independent evidence kinds among loadAfter, packageId containment, and name-token overlap; a single candidate is taken as-is) instead of weighted scoring with magic bonuses/thresholds. Badge attribution may change for ambiguous translation mods — unresolved cases now stay unresolved instead of guessing.
- Language-token matching: bare word tokens match whole words in mod names and whole segments in packageIds (bracketed/dotted tokens keep substring semantics), removing false positives from substrings inside unrelated names.
- Detector cache now invalidates lazily on installed-translation/catalog changes (`FolderManager.Changed`) — badges no longer go stale until restart or a language switch.
- Language-folder filesystem probes are cached per package/language instead of hitting disk on every query.

## [2.1.1] - 2026-12-15

Internal refactoring, phase 4 (auditor), with small behavior fixes:
- Def audit now runs in a single pass over def types, routing each def to its owning mod's report (previously all def types were re-scanned for every mod — O(mods × all defs)).
- "Translated" criterion unified: presence of a live injection in the active language. The Cyrillic-in-value heuristic is now only a fallback for the Russian target (values authored in Russian inside Defs). Audit percentages may shift slightly for non-Russian targets.
- Def-type exclusions are now an explicit name set instead of substring matching on type names.
- Folder-prefix matching for Keyed strings is precomputed per mod (was `Path.GetFullPath` per key).
- The audit no longer force-applies sanitizer injections into live defs at start (measurement must not mutate the game); it still ensures English default-language data is loaded.
- Audit now runs on a background thread with results marshaled back to the UI — clicking "Run Audit" no longer freezes the game.

## [2.1.0] - 2026-12-14

Internal refactoring, phase 3 (structure), no feature changes:
- The settings window was split out of the 1,800-line `RUMLMod` god class into per-tab views (`InstalledTabView`, `AuditTabView`, `CloudTabView`, `SettingsTabView`); `RUMLMod` now only handles lifecycle and routing (~260 lines).
- All window state (scrolls, filters, caches) lives in one explicit `RUMLState` object passed to the views, instead of instance fields plus static caches on `RUMLMod`.
- Cache invalidation is event-driven (`FolderManager.Changed`): managers no longer call back into `RUMLMod`, breaking the cyclic dependency. Audit-selection cache building moved to `AuditSelectionService`.
- Settings access unified through `RUMLFolderManager.CurrentSettings` (registered once at startup); per-call `LoadedModManager.GetMod` lookups removed.
- Verified by clean build and in-game smoke test (mod loads, translation filter applies, no RUML errors in log).

## [2.0.2] - 2026-12-14

Internal refactoring, phase 2 (localization):
- All hardcoded UI strings moved to Keyed localization (English/Russian, 168 keys with full parity): cloud status messages, in-game notifications, tooltips, the auditor report export, and the settings category name. English players no longer see Russian fallback text anywhere in the RUML window.
- Removed 124 `CanTranslate()` fallback ternaries — keys are guaranteed by parity and validated; a missing key now surfaces instead of silently falling back to Russian.
- Removed 5 dead keys; `RUML_Installed` and `RUML_MsgTranslationsApplied` are now actually used instead of hardcoded duplicates.
- Russian texts are unchanged; English texts are translations of the same strings.

## [2.0.1] - 2026-12-14

Internal refactoring, phase 1 (no feature changes):
- Manifest and `info.json` parsing/writing moved to `System.Text.Json` (the old hand-rolled parser broke on escaped quotes/braces in descriptions).
- Pack zip extraction deduplicated into a single path for install and batch update; batch update now also gets the MAX_PATH filename guard, and the risky-extension blocklist now also covers `.jar`, `.sh`, `.py`.
- Removed the hardcoded folder→packageId table (it had drifted: a `soovereign` typo and a missing pack); RUML-known mods are now derived from the cloud catalog. Ludeon packageIds and the default manifest URL are single-sourced.
- Update detection now compares versions numerically (`1.10.0 > 1.9.0`) instead of string equality.
- Silent `catch { }` blocks now log warnings; a missing private game field now logs one clear error instead of silently disabling the translation filter.

## [2.0.0] - 2026-12-14

### Breaking changes
- RimWorld **1.7 only** (`1.7.5028 rev893`). Support for 1.5 and 1.6 removed — delete any old RUML copy from your `Mods` folder before installing this version.
- All legacy translation packs removed from the repository (`Translations/`, `packs/` wiped, `manifest.json` is now empty). Packs will be recreated from scratch against RimWorld 1.7 versions of the source mods.

### Changed
- Core rebuilt for the RimWorld 1.7 runtime: **net10.0 / WaylithClr** (old .NET Framework binaries cannot load on 1.7).
- Added a reproducible build project `Mod/Source/RUML/RUML.csproj` (references game-root `Assembly-CSharp.dll` + `UnityStubs.dll`); build output goes to `Mod/1.7/Assemblies/RUML.dll`.
- Mod layout is now `1.7/`-only: `About/`, `LoadFolders.xml` (`v1.7 -> 1.7/`), `1.7/Assemblies/`, `1.7/Languages/{English,Russian}/Keyed/`.
- `RUMLCloudManager`: migrated downloads from the obsolete `WebClient`/`ServicePointManager` (SYSLIB0014 on net10) to `HttpClient`; behavior (cache bypass, download progress) preserved.
- Verified against decompiled 1.7 assemblies and smoke-tested in the real game: mod loads, translation folder filter and language sanitizer run without errors.
