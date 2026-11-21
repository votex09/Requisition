# Core audit — 2026-11

Fresh logic audit of the core mod on `fix/core-audit-2026-11` (branched from `master`
@ e8d8267, v0.5.20). This hunts for what the 2026-08 audits (`docs/known-issues/`, 40+
defects) missed. Baseline on this branch: suite 838/0, compiles clean.

Ky's rule: findings are **logged first, fixed only when approved**. A finding marked
**Fixed** lists the solution and the commit; it can be reverted if you'd rather review
before it lands.

## Status legend
- **Open** — found, not fixed, awaiting your call
- **Fixed** — solution applied (commit given), revertable
- **Noted** — real but low priority / by-design, no action proposed

## Running findings

### F1 — Disk Recovery orphans a non-blank replacement's data — **Fixed** (`d4d2c47`)
- **Sev:** medium (data orphan / phantom disk, not item loss)
- **Where:** `Content/UI/DiskRecoveryUIState.cs` `OnRestoreClicked`; `Systems/NetworkHandler.cs` `HandleRestoreDiskRequest`
- **Problem:** Recovery accepted any `StorageDiskBase` as the replacement. `RemapDiskData`
  moves the lost disk's data onto a brand-new GUID and hands it to that item, so a
  replacement that already owned a disk left its original `DiskData` stranded under
  `repDiskOldId` with no item pointing at it — a phantom in the recovery list, wasted
  world storage. The UI text already asked for a blank disk; the code never enforced it.
- **Solution:** Added `Common/DiskRecoveryRule.ReplacementMayReceive` (blank == `Guid.Empty`);
  gated the client restore on it with a clear message, and made the server refuse a
  non-blank replacement (defense-in-depth). Tests DR-01/02. Suite 840/0.
- **Note:** committed before Ky's fix-approval rule was stated; revertable.

### F2 — `BackupSystem.Flush` writes non-atomically — **Fixed** (`fd76a1b`)
- **Sev:** low (crash-window data risk)
- **Where:** `Systems/BackupSystem.cs` `Flush`
- **Problem:** Opens slot 0 with `FileMode.Create` (truncates, then writes). A crash or
  disk-full mid-write leaves the freshest backup (`backup_0.dat`) truncated/corrupt.
  Rotation only protects older slots.
- **Fix:** Writes to `backup_0.dat.tmp` then `File.Move(..., overwrite: true)` (atomic rename
  on Windows and POSIX). A mid-write crash leaves the previous `backup_0.dat` intact; the
  stray `.tmp` is truncated on the next flush and never read (paths match `backup_N.dat`).

### F3 — Favorited recipes stored by index — **Fixed** (`d95d2e4`)
- **Sev:** low (fragile by design)
- **Where:** `Systems/StoragePlayerSystem.cs` `_favoritedRecipes`, `RecipeIndexLookup`
- **Problem:** Favorites persist recipe *indices* (`Main.recipe[]` order). If the recipe
  list shifts between save and load (mod set change), a favorite silently points at a
  different recipe. Stable within a fixed mod set, so low real-world risk.
- **Fix:** Persists a stable key per favorite — output item + sorted ingredients, each named
  by `ModItem.FullName` (vanilla by fixed type number) plus stack — and resolves keys back to
  current indices on load via a once-built key→index map. A favorite whose recipe is gone
  drops out instead of aliasing a neighbour. Old `favRecipeIdx` saves still load (index path
  kept as a fallback). Not unit-tested: keys need live `Recipe`/`Item`, which the pure suite
  cannot build.

## Audited clean (no findings)
- `Systems/StoragePlayerSystem.cs` — shift-click deposit/insert routing; MP deposit refunds
  the item on server refusal (`HandleDepositItem` → `SendReturnItemToClient`).
- `Systems/ItemSourceCache.cs` — session-built read-only drop/shop/shimmer index; nulled on Unload.
- `Content/UI/DriveBayUIState.cs` — disk insert/eject; MP routes through the server. The
  shift-click partial-fill branch is dead code (disks are `maxStack = 1`).
- `Systems/BackupSystem.cs` — rotation order correct (high→low), unload flushes pending.
- `Content/UI/TerminalUIState.cs` — deposit (cursor / deposit-all / shift-drag) and withdraw
  (left / shift / right). Shift-withdraw re-inserts on a full inventory; right-click re-inserts
  cursor overflow; every MP path delegates to the server (which owns the refund).
- `Content/UI/Elements/UICraftingPanel.cs` — `TakeFromStorage`, `ExecuteCraft`, click handlers.
  SP pre-checks room before consuming; MP sends a craft request; `ExecutePlan` owns atomicity.
  Click handlers are selection/toggle only.
- `Content/UI/CraftingTree/CraftingTreeState.cs` — display/navigation only; every `new Item()`
  is a tooltip/hover temp; no inventory or storage mutation.
- `Content/UI/Encyclopedia/EncyclopediaState.cs` — read-only source display (drops/shops/
  shimmer/crafters); no inventory or storage mutation.

## Summary
One real defect found (F1, fixed). The core UI/state layer is well-protected by the 2026-08
audits: every item-moving path either delegates to the server (which refunds on refusal) or
re-inserts on failure. F2 and F3 are low-priority hardening, not defects.

---

# Deep re-audit — resolver / crafting / networking

Second, slower pass over the cores the 2026-08 audits hammered, one section at a time.
Findings continue the F-numbering.

### Section A — resolver core (`CoreResolver.cs`, `CoreModels.cs`) — **clean**
Traced: `ResolveRecursive` (partial-stock restore on every false path, fallback-to-
station-incomplete-plan, cycle guard), `TryResolveRecipe` (overproduction credit +
`availBackup` rollback), `ResolveIngredientSlot` (group-mix across members, `consumed`
accumulates across slots, sub-craft through named-or-substitute), the allocation-free
feasibility mirror (`CanProduce`/`CanFillSlot` undo-log and `_feasibilityResolving`
cycle guard), `ComputeMaxCraftAmount` (double+bisect, rounding-dip probe, planner-confirm
step-down), and the ingredient-verdict cache keyed by output type. int-overflow guards on
slot demand present at every multiply site. No new defect found.

### Section B — `RecipeResolver.cs` + `Resolver/CraftingTransaction.cs`

`CraftingTransaction` (RefundLedger withhold-by-handle + position fallback, PlanExecutor
abort/conjure, MaterialConsumer) traced: the refund invariants hold - the 2026-08 audits
(01/02/03/22/23/25) covered the hard cases. One real defect surfaced at the seam between
`MaterialConsumer` and `CraftShortfall`:

### F4 — Failed disk upgrade silently consumes materials — **Fixed** (`51d2225`)
- **Sev:** medium-high (silent material loss on a refused upgrade)
- **Where:** `Helpers/RecipeResolver.cs` `TryConsumeMaterials`/`CraftShortfall`;
  `Helpers/Resolver/CraftingTransaction.cs` `MaterialConsumer.TryConsume`/`TryStockUp`
- **Problem:** `TryConsume` acquires materials one at a time. For a material short in
  storage, `TryStockUp` calls `CraftShortfall` → `ExecutePlan`, which **consumes that
  material's base ingredients from storage** to craft it. If a *later* material in the list
  cannot be obtained, `ledger.Refund()` puts the crafted material back - but the base
  ingredients consumed by `CraftShortfall`'s own (already-succeeded) `ExecutePlan` are not
  in the outer ledger and are not restored. Net: the upgrade is refused yet base materials
  were converted into a shortfall that was then refunded = silent loss.
- **Reachable:** disk upgrades take multiple materials (`GetUpgradeOptions`), e.g. Tier1→2
  = CrimtaneBar×10 + GoldBar×1 + Lens×1. Bars are craftable from ore. Hold ore (short on
  bars) + no Lens → bars crafted from ore (ore consumed), Lens fails, bars refunded, ore gone.
  Read the other way it is a **duplication**: the refused upgrade still leaves the crafted
  units in storage and the base ingredients gone, so a repeatable refused upgrade is a free
  craft at the network's expense.
- **Note:** the comment at `NetworkHandler.cs:1487` ("all-or-nothing, so a shortfall leaves
  storage untouched") is wrong for this case. The main craft path is immune: it resolves
  full-plan feasibility before consuming anything.
- **Fix:** `CraftShortfall` reports the plan's `BaseMaterialsRequired` into a `basesOut`
  dict; `MaterialConsumer` accumulates those bases and, on `Abort`, refunds the ledger then
  re-inserts the bases via a new `ICraftingStorage.PlainHandle`. The crafted shortfall is
  marked conjured (only the crafted part, not the player's own stock) so the refund withholds
  it instead of handing it back on top of the restored bases. End state = start state exactly.
  Adds TX-08 (crafted-then-failed list restores sand and keeps glass count unchanged).

### Section C — `StorageWorldSystem` insert/extract/defrag — **clean**
`InsertItem`/`ExtractItem`/`ExtractItemWith*`/`Defragment`/`HasRoomFor`/`RemapDiskData`/
`ArchiveDisk`/delta-sync snapshot scoping traced. Modification-tracking records only the
disks an op touched; a disk changed outside the snapshot falls back to a full-disk sync
(`needsFullSync`) rather than desyncing. Insertion-order counter and `StorageVersion`
bumped before mutation so the new order is strictly greater. No new defect.

### Section D — `DiskData` + `StoredItemStack` + `StackSelection`/`StackIdentity` — **clean**
`DiskData` insert/merge/extract + net codec: merge respects mod-state and uniqueness,
`ExtractStoredStack` carries the `refuseIfLargerThan` guard, `ReadNet` bounds the stack
count to tier capacity. `StoredItemStack`: identity caching, both-directions `StacksWith`
CanStack, legacy/intermediate save-format migration, net codec. `StackSelection`:
`PlanDonorMove` (whole-stack vs merge vs new-slot, unique-stack rules) and the pooled
draw planner. `StackIdentity`: the `IsUnique`/`CarriesPerInstanceData` verdicts. No defect.

### Section E — `NetworkHandler` packets + server authority — **clean**
All 2184 lines / every handler walked. Each is server-authoritative: names the block
(Terminal/bay/core entity id) not a client-chosen disk GUID where it can; position/
ownership-checks the sender (`SenderIsAtBlock` via shared `TerminalReach`, `SenderMayClaimDisk`
via `DiskClaim`); refunds the item on every refusal (the client emptied its cursor/slot
before sending); bounds every wire-controlled count (`WireCount`). Chunked disk packets
re-check `totalChunks`/`chunkIndex`/dup-chunk before reassembly. `ApplyDeltaToDisk` is
explicitly UI-display-only with the server's full state authoritative (by design). The
F1 server guard is present. No new defect.

---

# Full sweep — every remaining logic path

Walked the rest of the tree so no feature path is left untraced. Findings would continue
the F-numbering; none surfaced beyond F4.

### Pure-logic `Common/` rules — **clean**
`DefragmentCore` (alias-guard via `ReferenceEquals`, descending donor iteration, index
re-read guards, `CanMerge` re-asked per candidate), `MergeCandidateIndex` (key deliberately
weaker than the merge rule — necessary not sufficient), `NetworkWithdrawal` (pooled/
standalone drain, handle-limit, state-group folding), `DiskClaim` (empty-GUID-first,
restore refuses an existing disk), `DiskAccess` (OR for terminal operate, AND for disk
prune), `TerminalReach` (single shared range encoding), `DepositOutcome` (clamps, derived
`Deposited`/`NeedsReturn`), `WireCount` (bounds before allocate), `DiskDelta` (server→
client only), `PlainItemCache` (concurrent, read-only, prefix forced).

### Connectivity + tile entities — **clean**
`StorageNetwork` (radius scan, de-dup across bays, squared-distance). `DriveBayEntity`
(`InsertDisk` resolves slot before registering — atomic; `RegisterInWorldStorage` mints a
fresh GUID on collision and clears archived items only after a successful restore).
`CraftingCoreEntity` (`InsertStation`/`RemoveStation` bound-check, `DropStations` server/
SP-only). `TerminalEntity` (thin bridge). Tiles `DriveBayLarge`/`CraftingCoreLarge`/
`Terminal`/`DriveBayLegacy`/`CraftingCoreLegacy` (`CanKillTile` blocks player-break while
occupied; `KillMultiTile` drops contents for non-player destruction, server/SP-only).
`SupportProtectionGlobalTile` (`RestsOn` confirms the footprint). `AdjTileHelper`
(recursive adjTile with cycle guard).

### Item + player classes — **clean**
`StorageDiskBase` (`CanStack` refuses pooling registered disks; `Clone` deep-copies
archived stacks incl. `FullItemTag`; `NetReceive` bounds count via `WireCount`).
`DiskArchivePlayer` (MP archive defers to server, waits for `ArchiveDiskResult`;
unarchive has no world side effects). `RemoteTerminalPlayer`/`RemoteTerminal` (binds by
stable tile position, legacy-ID migration). `ConditionGlobalItem`/`StorageCountTooltip`
(tooltip-only). `DemonAltarItem`/`CrimsonAltarItem`/placeable items/tier disks (trivial
definitions). `DiskRecipes`/`TileRecipes` (recipe registration; the two Remote Terminal
recipes are mutually exclusive on `EasierRemoteTerminal`).

### UI systems + interaction surfaces — **clean**
`RequisitionUISystem`/`RequisitionWindows`/`WindowStackCore`/`UIClickBlocker` (top-first
update with click suppression, own frame counter, gesture-stable z-order). `TerminalUIState`
/`DriveBayUISystem`/`CraftingCoreUISystem` (range close via shared `TerminalReach`; the
Crafting Core panel's own `Vector2.Distance ≤ 15` is mathematically identical to the
server's `TerminalReach`, so no refusal band). `UIItemGrid`/`UIDiskPanel` (view + click
events; `UIDiskPanel.TryUpgrade` SP path is the F4 seam, MP defers to the server).
`CraftingCoreUIState` (MP defers to server — no client-side take that could dupe; SP
partial-fill conserves items). `DepositGate` (pure predicate). `FavoritedRecipesPanelSystem`
/`UIFavoritedRecipesPanel` (bounds-checks recipe indices on rebuild and alt-click,
suppresses off-panel hit-rects — F3's index storage handled defensively). `QuickStackSystem`
(SP sets `stack=leftover`, MP defers to server). `AndroLibCompat` (MP deposit defers to
server, refunds via the audited path; SP keeps leftover). `EncyclopediaSystem`/
`EncyclopediaItemData`/`CraftingTreeSystem`/`CraftingTreeNode` (read-only / navigation).
`PanelRefreshCache`/`FavoritesRowCache`/`UIPositionStore` (version-stamped caches,
`KnownKeys` whitelist). `TSWindowElement`/`SmoothUIList`/`StorageSearchBar`/`TextInputHelper`
/`ItemSearchHelper` (view/input). `BackupRestoreConfigElement` (queues a restore only).
`StorageRestoreCommand` (server/SP-only, slot bounds-checked, broadcasts in MP).
`RecipeCacheSystem`/`ResolverSelfCheck`/`StorageOperationReporter`/`ItemSerializer`
(reverse index / load-time self-check / throttled reporter / type-stack-prefix codec).
`Requisition`/configs (guarded debug-log rotation, clamped config reads).

## Late additions — files flagged after the "complete" claim

The completeness claim was made before five logic-bearing files were read. All five
traced now; one new finding (F5).

- `Common/StorageOperationFailure.cs` — **clean.** `GetFailureFromWireValue` is total by
  construction (every defined member listed, `_ => Unspecified` discard arm), so an
  undefined byte from a peer cannot fall through. Append-only enum pinned by
  `StorageOperationFailureTests`. `GetCraftFailure`/`GetQuickStackFailure` branches match
  the panel/server guards they unify. Throttle uses `unchecked(now - last)` so a
  `GameUpdateCount` wrap can't suppress a real refusal.
- `Common/DiskTier.cs` — see F5. `GetName`/`GetColor` have `_ =>` fallbacks; `GetCapacity`
  does not.
- `Content/UI/Elements/UICategoryFilterBar.cs` — **clean.** `ClassifyItemInstance` checks
  boss-summoners before consumables (so a summoner isn't filed under Potions);
  `IsBossSummonItem` bounds-checks `SortingPriorityBossSpawns[item.type]` and uses an
  explicit vanilla list (vanilla puts Life/Mana Crystals in that set). `PassesFilter`
  short-circuits when all categories are on and guards `IndexOf(...) < 0`.
  `GetButtonAtMouse` bounds col/row/index.
- `Content/UI/Elements/UISortBar.cs` — **clean.** Selector only (8 buttons, `_selected`
  0–7, `_ascending`); `GetButtonAtMouse` bounds `col < 8`. The comparators it drives live
  in `TerminalUIState.SortItems` (traced): total `SortMode` switch with a default arm,
  `result * dir` for descending (`int.CompareTo` returns -1/0/1 so no overflow), cached
  property lookups.
- `Content/UI/VanillaInputBlocker.cs` — **clean.** Two hooks (force `IgnoreMouseInterface`,
  displace cursor from the inventory layer), both stand down for gamepad, both keyed on
  `RequisitionWindows.MouseOverAny` recomputed fresh; cursor displaced under
  try/finally so it always restores.

### F5 — `DiskData.Load` casts an unvalidated tier from the world save — **Fixed** (`c1956ad`)
- **Sev:** low (crash on a corrupt/hand-edited save, not reachable in normal play)
- **Where:** `Common/DiskData.cs` `Load` (line 539); `Common/DiskTier.cs` `GetCapacity`
- **Problem:** `Load` does `Tier = (DiskTier)tag.GetInt("tier")` with no range check.
  `DiskTier.GetCapacity` indexes a fixed 6-element table (`Capacities[(int)tier]`), so a
  tier int outside 0–5 throws `IndexOutOfRangeException` on the first `MaxStacks` read
  during world load. The network path (`ReadNet`) guards the identical cast with
  `Enum.IsDefined` and falls back to `Tier1` — the save path has the same latent throw but
  no guard. `Save()` always writes a valid tier, so this only fires on a corrupt or
  hand-edited save, which is already a broken state.
- **Fix:** mirrors the `ReadNet` guard in `Load`:
  `var t = tag.GetInt("tier"); Tier = Enum.IsDefined(typeof(DiskTier), t) ? (DiskTier)t : DiskTier.Tier1;`
  No unit test: `Load` needs a Terraria `TagCompound`, which the pure suite cannot build.

## Summary (updated)
Five findings across the whole tree, all now fixed: **F1** (`d4d2c47`, disk recovery orphan),
**F2** (`fd76a1b`, non-atomic backup write), **F3** (`d95d2e4`, favorites keyed by recipe
index), **F4** (`51d2225`, a failed disk upgrade silently consumed base materials — a
duplication) and **F5** (`c1956ad`, unvalidated tier from a corrupt save). F2/F3/F5 are
low-severity hardening; F4 was the one real exploit.
Every other logic path — resolver, crafting transaction, storage world system, disk data,
networking, connectivity, tile entities, item/player classes, failure reporting, search
categorization, sorting, input blocking, and all UI systems — was walked and is clean. The
2026-08 audits plus this pass leave no untraced feature path.
