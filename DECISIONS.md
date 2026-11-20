# DECISIONS

Design calls made without a prior Ky decision, logged per the working rules. Ky can
overrule any of these.

## Research Disk — Journey Mode duplication (2026-11-20)

Community request (via AudioForger, offered by FallenStar): a disk that reads the player's Journey
Mode research and duplicates researched items from inside the Terminal, like Magic Storage's research
add-on. No prior design call existed, so these are mine - Ky should review before release.

1. **Enabled by the Journey world, not a physical key** (Ky's call, 2026-11-20): the Research tab
   appears in a Journey Mode world with the flag on - no disk required. The original design gated it on
   a `ResearchDisk` inserted in a Drive Bay; Ky judged "adding a disk to enable Journey features" dumb,
   so the disk gate was dropped. The `ResearchDisk` item is now vestigial (it unlocks nothing) - pending
   Ky's call on whether to delete the item + recipe or leave it as a harmless extra.
2. **Gated three ways** (`ResearchRule.TabVisible`): a server config flag `EnableResearchDuplication`
   (**default OFF** - it duplicates items from nothing), a Journey Mode world, and **single-player only**
   (MP duplication must be server-authorised, which it is not yet). Same SP-only stance as the other
   Extras that move items.
3. **Research source = the vanilla Creative unlock tracker** (`player.creativeTracker.ItemSacrifices`),
   because this tML targets Terraria 1.4.4.9 where research *is* the Creative sacrifice system - there
   is no tML `PlayerResearch` type. `FillListOfItemsThatCanBeObtainedInfinitely` gives exactly the
   fully-researched, duplicable set.
4. **Recipe (needs Ky's eye):** craftable only in Journey Mode and only with the flag on, at the
   Lunar Crafting Station, costing 1 Fragment of Solar + 1 Lunar Tablet Fragment + 10 Glass. Chosen so
   it is a deliberate post-ML unlock, not free. Retune freely.
5. **Texture is a placeholder** - `ResearchDisk.png` is a copy of the Tier-1 disk sprite. Needs real
   art before release.
6. **Interaction:** click = one to the cursor, Shift-click = a full stack to inventory, right-click =
   one to inventory. Search reuses `ItemSearchHelper`. The list is built once per tab open, not per
   frame.
7. **One grid, not a Duplicate/Research toggle** (Ky's call): researched items show normally (click to
   dupe); researchable-but-unfinished items show greyed with a `current/needed` badge and a progress
   tooltip. Clicking a greyed item finishes its research using copies pulled from the storage network
   (Ky: source = storage network; list = partially-researched + anything in storage). Extraction is
   refund-on-mismatch so no item is lost. Arithmetic is the tested `Common/ResearchProgressRule`.
8. **Researched items as free crafting ingredients** (Ky's call): the Crafting tab treats Journey Mode
   researched items as unlimited ingredients, so a recipe needing a researched item crafts without
   physical stock. My implementation calls, for Ky to review:
   - A separate flag `EnableResearchCrafting` (default OFF), and it also requires
     `EnableResearchDuplication`, Journey Mode and single-player (research state is local-only, so MP
     would desync). Gated via the self-gating `RecipeResolver.ResearchedItemTypes` hook (null = no
     change), installed in `RecipeCacheSystem.Load`.
   - Feasibility: `GetAvailableItems` inflates researched types to a huge count so recipes read as
     craftable. Consumption: `WorldCraftingStorage.ExtractStacks` spawns the shortfall on demand.
   - **Duplication guard**: a synthesised unit is not the player's, so an aborted craft must not refund
     it into storage. `ICraftingStorage.SynthesizedHandles()` (empty by default) lets `RefundLedger`
     withhold those handles in full. Covered by tests RW-01..06 (abort leaves none; success consumes it).
   - **Ingredient display reconciled**: the Crafting tab's ingredient preview folds researched types
     into its availability pool and draws an infinity sign (`∞`, U+221E) in green for a researched
     ingredient instead of a `have/needed` count, so the preview matches the craft that now succeeds.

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
