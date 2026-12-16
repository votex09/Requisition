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
   so the disk gate was dropped and the `ResearchDisk` item, its recipe, texture and l10n were deleted
   outright (Ky: "we have no use for a ResearchDisk").
2. **Gated two ways** (`ResearchRule.TabVisible`): a server config flag `EnableResearchDuplication`
   (**default OFF** - it duplicates items from nothing) and a Journey Mode world. Works in
   single-player and multiplayer; in multiplayer the client syncs its completed research state to
   the server, and the server validates and applies duplication, research-from-storage extraction
   and research-as-free-ingredients crafting.
3. **Research source = the vanilla Creative unlock tracker** (`player.creativeTracker.ItemSacrifices`),
   because this tML targets Terraria 1.4.4.9 where research *is* the Creative sacrifice system - there
   is no tML `PlayerResearch` type. `FillListOfItemsThatCanBeObtainedInfinitely` gives exactly the
   fully-researched, duplicable set. Vanilla keeps this tracker per-player; in multiplayer the client
   reports the set to the server through `ResearchSync`.
4. **No item, recipe or texture** (supersedes the original disk design): the feature is a Terminal tab,
   not an item, so there is nothing to craft or draw. The `ResearchDisk` item, its Lunar-station recipe
   and its placeholder sprite were all removed once the disk gate was dropped.
5. **Interaction:** click = one to the cursor, Shift-click = a full stack to inventory, right-click =
   one to inventory. Search reuses `ItemSearchHelper`. The list is built once per tab open, not per
   frame.
6. **One grid, not a Duplicate/Research toggle** (Ky's call): researched items show normally (click to
   dupe); researchable-but-unfinished items show greyed with a `current/needed` badge and a progress
   tooltip. Clicking a greyed item finishes its research using copies pulled from the storage network
   (Ky: source = storage network; list = partially-researched + anything in storage). Extraction is
   refund-on-mismatch so no item is lost. Arithmetic is the tested `Common/ResearchProgressRule`.
7. **Researched items as free crafting ingredients** (Ky's call): the Crafting tab treats Journey Mode
   researched items as unlimited ingredients, so a recipe needing a researched item crafts without
   physical stock. My implementation calls, for Ky to review:
   - A separate flag `EnableResearchCrafting` (default OFF), and it also requires
     `EnableResearchDuplication` and Journey Mode. Gated via the self-gating
     `RecipeResolver.ResearchedItemTypes` hook (null = no change), installed in
     `RecipeCacheSystem.Load`. On the server the craft/upgrade handlers temporarily install a
     per-requester hook reading that sender's synced completed research set.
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
3. **Default OFF**, unlike the other headline Extras (which default ON). This feature is new and
   moves items from storage into the Core. Flip on after Ky's in-game test.

Scope kept additive only (it never removes or prunes stations the player placed); each pull is
`ExtractItem` → `InsertStation` with a put-back-to-storage on any failure, so no item can be lost.
The selection logic is the tested `Common/StationAutoPopulateRule`. In multiplayer the server
resolves the network, checks Core proximity, performs the fill and syncs the Core and disk changes.

**Needs Ky's in-game UI verification before the flag defaults ON.**
