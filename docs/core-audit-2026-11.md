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
- `Content/UI/TerminalUIState.cs` — deposit/withdraw paths (cursor, deposit-all, shift-drag).

## Still to audit
- `Content/UI/Elements/UICraftingPanel.cs` (2682)
- `Content/UI/CraftingTree/CraftingTreeState.cs` (1893)
- `Content/UI/Encyclopedia/EncyclopediaState.cs` (1893)
- Rest of `Content/UI/TerminalUIState.cs` (tab/state machine)
