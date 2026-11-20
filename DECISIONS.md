# DECISIONS

Design calls made without a prior Ky decision, logged per the working rules. Ky can
overrule any of these.

## P5 — Crafting-Core auto-populate integration (2026-11-20)

The addon's "fill stations" feature assumed a UI that had both the Crafting Core entity and a
storage network in one place. Ours does not: `CraftingCoreUIState` (the Core's 40-slot station
grid) has no disk or recipe context, and `UICraftingPanel` (which has `_diskIds` and the recipe
list) lives only in the Terminal's Crafting tab. Three calls were needed to wire it:

1. **Network source = the network of a bound Remote Terminal you carry.** Same convention as
   smart overflow (P2) and network-key unlock (P6), so no multi-network cache is introduced.
2. **Button lives in the Crafting Core UI** (`CraftingCoreUIState`), below the station grid,
   because that is where the slots are. It is hidden unless the flag is on.
3. **Default OFF**, unlike the other headline Extras (which default ON). This feature is new,
   moves items from storage into the Core, and has not been verified in-game. Flip on after
   Ky's in-game test.

Scope kept narrow to bound the risk: single-player only; additive only (it never removes or
prunes stations the player placed); each pull is `ExtractItem` → `InsertStation` with a
put-back-to-storage on any failure, so no item can be lost. The selection logic is the tested
`Common/StationAutoPopulateRule`.

**Needs Ky's in-game verification before the flag defaults ON** (same status as P1/P2/P6).
