# Requisition Extras — merge plan (P0)

## Status / decisions

- Ky approved: client/server flag split, **headline features default ON**, start with P1.
- **P1 Sell Duplicates — done** (`feat/extras-merge` @ e04128d). Native 4th tab, flag
  `EnableSellDuplicatesTab` (client config, default ON). Reworked to run on
  `StoredItemStack` and skip `IsUnique` stacks. **MP: refused** (needs a request packet).
  **Full god-roll protection lands when issue #2 merges** — on master today `IsUnique`
  covers mod-data but not WeaponPerks globalData, so a WeaponPerk roll on a vanilla item
  could still be sold until issue #2 is merged. Ky to test in-game.
- Scope call: `EnableSellDuplicatesTab` lives in the **client** config (it shows/hides a
  client tab); the world-mutation MP risk is handled by the SP-only guard, not the flag.
- **P4 Live Remote Tooltips — done** (`feat/extras-merge` @ a0d9616). Native `GlobalItem`
  showing bound coords + used/total capacity (green/yellow/red by fill), unbound/missing
  states handled. Flag `EnableRemoteTooltips` (client, default ON). Skipped the addon's
  world-space beacon overlay (extra scope). Ky to test in-game.
- **P6 Network-key chest unlock — done** (`feat/extras-merge`). Scoped to a **bound Remote
  Terminal you carry** (no multi-network cache needed): right-click a locked chest, and if you
  lack the key but your remote's network has it, the chest unlocks and the key is consumed
  (Shadow Key exempt). Flags `EnableNetworkKeyUnlock` + `EnableChestUnlockMessages` (client,
  default ON). **Single-player only** (MP unlock must be server-authoritative). Chest frame
  math is untested in-game — Ky to verify.
- **P7 Better defrag restack — dropped as redundant.** Our `DefragmentCore.Sweep` already
  "tops up partial stacks of the same identity" (and respects issue #2 uniqueness), which is
  exactly what the addon's `ConsolidateStacks` pre-pass did.
- **P2 Smart Overflow — done** (`feat/extras-merge`). Void-bag-style: when inventory is full,
  pickups route to the network of a bound Remote Terminal you carry (`StorageOverflowPlayer`
  ModPlayer + `StorageOverflowGlobalItem` pickup range), reentrancy-guarded, coins/hearts
  exempt. Flag `EnableSmartOverflow` (client, default ON). **Single-player only** (MP needs
  the server deposit packet). **Highest-risk port so far — needs careful in-game testing**
  (pickup reentrancy, item-loss edge cases).
- **P5 Crafting-Core auto-populate — implemented, default OFF, needs in-game test.** A "Fill
  Stations from Storage" button in the Crafting Core UI pulls station items from the network of a
  carried bound Remote Terminal into the Core's empty slots (greedy set-cover in
  `Common/StationAutoPopulateRule`, 11 unit tests). SP-only, additive-only, put-back-on-failure.
  Flag `EnableStationAutoPopulate` (client, **default OFF** — new + unverified). See DECISIONS.md.
- **P3 Filter categories — done (scoped)** (`feat/extras-merge`). Added **Fishing** and **Pets**
  categories natively to `UICategoryFilterBar` (enum + `Add()` + `ClassifyItemInstance`), no IL
  detours. Fishing pulls rods/bait/angler gear out of Tools/Ammo; Pets catches mounts/vanity/
  light pets. Flags `EnableFishingCategory` + `EnablePetsCategory` (client, default ON,
  ReloadRequired). **Deferred**: the addon's modded fishing-accessory scan (tooltip + recipe
  inheritance) and the Clicker/Capture damage-type categories (need optional mods) — revisit
  after in-game tuning.

## Provenance & permission

Merging **Requisition Extras** (`FallenStar08/RequisitionExtras`, internal name
`TerraStorageOverflow`, v1.3.0) into Requisition, each feature behind a config flag.

## Provenance & permission

- Author: **FallenStar** (GitHub `FallenStar08`, Steam `Fararagi`, Ko‑Fi `fararagi`).
- Addon has **no LICENSE file**. Permission rests on the public offer recorded on the
  Requisition workshop comments:
  - FallenStar (Aug 15): built the duplicate-seller as "part of my future™ addon".
  - votex09 (Aug 16): "@FallenStar … I could merge it in if it seems robust enough."
  Ky (project owner) approved proceeding on this documented offer. Credits go in the
  workshop description regardless (see bottom).
- Addon targets tML **2022.9 / 1.4.4**; Requisition is on **2026.09**. Every file needs a
  port pass + in-game re-test.

## Scope

40 `.cs` files. ~13 user-facing features + shared infra (reflection/detour helpers,
loggers, localisation stub, network/storage utils).

## Config flag schema (proposed)

Split by what the feature touches. **Client** = pure UX. **Server** = mutates world/disk
data, so the host should own it in multiplayer. Defaults are **OFF** so merging changes
nothing for existing Requisition users until a feature is tested and flipped on.

| Flag | Scope | Feature | Reload |
|---|---|---|---|
| `EnableSmartOverflow` | Client | Pickup overflow → network (void-bag style) | no |
| `EnableRightClickDeposit` | Client | Right-click remote = deposit inventory | no |
| `EnableShiftClickRedirect` | Client | Shift-click from chest overflows to network | no |
| `EnableLootAllRedirect` | Client | Loot-All excess overflows to network | no |
| `EnableSellDuplicatesTab` | Server | "Extras" tab: sell duplicate equipment | no |
| `EnableRemoteTooltips` | Client | Remote shows bound coords + live capacity | no |
| `EnableStationAutoPopulate` | Client | Crafting-Core "fill stations" button | no |
| `EnableNetworkKeyUnlock` | Server | Unlock chests with a key held in the network | no |
| `EnableChestUnlockMessages` | Client | Chat message on network-key unlock | no |
| `EnableFishingCategory` | Client | Fishing filter category | yes |
| `EnablePetsCategory` | Client | Pet/light-pet filter category | yes |
| `EnableClickerCategory` | Client | Clicker-damage category (needs ClickerClass) | yes |
| `EnableCaptureCategory` | Client | Capture-damage category (needs CaptureDiscClass) | yes |
| `EnableDefragRestack` | Server | Defragment also restacks within a disk | no |
| `EnableCustomDiskStacking` | Server | Addon's own stack/uniqueness rules (see conflict) | yes |
| `EnableMPDepositBuffer` | Server | Batch MP deposits (internal, likely always on) | yes |

Design call for Ky: the client/server split above, and whether defaults stay OFF.

## Per-feature integration map

"Detour target" = the Requisition member the addon hooks. All were re-checked against
current master and still exist with compatible signatures.

### P1 — Sell Duplicates tab
- Addon: `Content/UI/Extras/ExtrasTabSystem.cs`, `ExtrasPanel.cs`,
  `Content/UI/Services/DuplicateSellService.cs`, `Content/UI/Components/{SellReportRow,SummaryRow}.cs`,
  `Content/UI/Styles/*`.
- Detours: `TerminalUIState` tab row — `OnActivate`, `UpdateTabVisuals`, `SwitchTab`
  (adds a 4th tab to `private enum ActiveTab { Storage, Crafting, Disks }`).
- Integration: add `Extras` to the `ActiveTab` enum + a tab button in `TerminalUIState`;
  call `DuplicateSellService` directly instead of detouring where possible.
- Risk: **medium**. Tab enum is private and the addon injects via IL detour; cleaner to
  add the tab natively. Sell logic must respect issue #2 uniqueness (don't sell a god-roll
  item that has a distinct perk).

### P2 — Overflow / deposit redirects
- Addon: `Common/GlobalItems/StorageVacuumLogic.cs`, `RemoteRightClickDeposit.cs`,
  `Common/ModPlayers/StorageShiftClickPlayer.cs`, `Common/Hooks/ChestUIHookSystem.cs`
  (detours vanilla `ChestUI.LootAll`), `Common/Systems/RemoteCacheSystem.cs`,
  `Common/Utils/StorageNetworkHelper.cs`, `Common/Networking/StorageBufferSystem.cs`.
- Integration: needs the bound-network list + deposit path from `StoragePlayerSystem` /
  `NetworkHandler`. Reuse Requisition's existing deposit API rather than re-implementing.
- Risk: **medium-high**. Multi-network cycling + MP buffering is the largest behavioral
  surface; MP is untested even in the addon.

### P3 — Filter categories (fishing/pets/clicker/capture)
- Addon: `Common/Hooks/CategoryFilterBarHookSystem.cs` (19KB), `Content/UI/Styles/*`.
- Detours: `UICategoryFilterBar.InitActiveCategories`, `ClassifyItemInstance` (both
  private static in current master — confirmed present).
- Risk: **medium**. Detours private methods; a native extension point on the filter bar
  would be safer than IL. Clicker/Capture need the optional mods present.

### P4 — Live remote tooltips
- Addon: `Common/GlobalItems/RemoteTerminalToolTip.cs`, `Common/Systems/TerminalLocationSystem.cs`,
  `Common/Utils/Items/TooltipsUtils.cs`.
- Risk: **low**. Self-contained `GlobalItem.ModTooltips`.

### P5 — Crafting-Core auto-populate stations
- Addon: `Content/UI/Services/CraftingCoreStationInserter.cs` (16KB), `StationEjector.cs`,
  `Common/Hooks/CraftingCoreUIHookSystem.cs`, `Common/Utils/Items/{RecipeUtils,TileResolverUtils,ItemConditionsUtils}.cs`.
- Detours: reaches into Crafting-Core UI state via reflection (`_uiState`, `_panel`).
- Risk: **high**. Deep reflection into Crafting-Core UI that we've edited recently; the
  station-scan logic is large. Port last, behind its own flag.

### P6 — Unlock chests with network keys
- Addon: `Content/Tiles/StorageUnlockGlobalTile.cs`, `Common/Utils/Items/TileResolverUtils.cs`.
- Risk: **low-medium**. `GlobalTile` + a network key lookup.

### P7 — Better defragment (restack)
- Addon: `Common/Hooks/DefragHook.cs` — detours `StorageWorldSystem.Defragment(List<Guid>)`
  (public, confirmed present).
- **Conflict**: overlaps Requisition's own `Defragment`/`DefragmentCore`. Decide whether
  to fold restack into our `DefragmentCore.Sweep` (preferred, testable) instead of a detour.

### P8 — Custom disk stacking
- Addon: `Common/Hooks/DiskDataHook.cs` — detours `DiskData.InsertItem`,
  `DiskData.TagValueEquals`, `DiskData.PerInstanceDataMatches`.
- **Direct conflict with issue #2**: our fix made items unique when `globalData` differs
  (god-roll/perk items). The addon's `InsertItem` bypasses NBT for stackables and uses its
  own type+prefix match. These two must be reconciled or the addon will undo issue #2.
  Recommend: do NOT port this detour; keep Requisition's uniqueness logic. Flag only if a
  concrete stacking gap remains after issue #2.

### Reconcile / drop
- `Common/GlobalItems/RemoteTerminalBindingFix.cs` — collides with PR #5's Remote Terminal
  binding fix. Likely drop; verify PR #5 covers it.
- `Common/Commands/TestItemsCommand.cs`, `Common/Utils/Loggers.cs`, `Loca.g.cs` — dev-only,
  drop or gate behind debug.

## Shared infra to port
`Common/Utils/Reflection/{Reflect,DetourHelpers}.cs` (only if we keep any detour),
`Common/Utils/StorageNetworkHelper.cs`, `Common/Utils/Players/InventoryUtils.cs`,
`Common/Utils/UI/UIUtils.cs`. Prefer replacing detours with direct calls / new public
hooks on Requisition types now that we own the code.

## Sequencing
P1 → P4 → P6 → P3 → P2 → P7 → P5, P8 last (or drop). Each phase: port to 2026.09 API,
gate behind its flag, compile against the real `tModLoader.dll`, Ky tests in-game before
the next phase.

## Credits (for description_workshop.txt)
> Extras features (smart overflow, sell duplicates, filter categories, live remote
> tooltips, crafting-core auto-populate, network-key chest unlock) contributed by
> **FallenStar** — github.com/FallenStar08 · ko-fi.com/fararagi. Originally the standalone
> "Requisition Extras" addon, merged with permission.
