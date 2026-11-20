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

### F2 — `BackupSystem.Flush` writes non-atomically — **Noted**
- **Sev:** low (crash-window data risk)
- **Where:** `Systems/BackupSystem.cs` `Flush`
- **Problem:** Opens slot 0 with `FileMode.Create` (truncates, then writes). A crash or
  disk-full mid-write leaves the freshest backup (`backup_0.dat`) truncated/corrupt.
  Rotation only protects older slots.
- **Proposed fix:** Write to `backup_0.dat.tmp`, then `File.Move(..., overwrite: true)`.

### F3 — Favorited recipes stored by index — **Noted**
- **Sev:** low (fragile by design)
- **Where:** `Systems/StoragePlayerSystem.cs` `_favoritedRecipes`, `RecipeIndexLookup`
- **Problem:** Favorites persist recipe *indices* (`Main.recipe[]` order). If the recipe
  list shifts between save and load (mod set change), a favorite silently points at a
  different recipe. Stable within a fixed mod set, so low real-world risk.
- **Proposed fix (if ever):** key by mod+name+output instead of index.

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
