using System;
using System.Collections.Generic;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using TerraStorage.Common;
using TerraStorage.Content.Items;
using TerraStorage.Content.Tiles;
using TerraStorage.Helpers;
using TerraStorage.Systems;

namespace TerraStorage.Content.UI.Extras
{
    // Fills a Crafting Core's empty station slots with station items pulled from storage, so the
    // most missing crafting stations become available without shift-clicking each one in by hand.
    // Feature contributed by FallenStar (github.com/FallenStar08), merged from the standalone
    // Requisition Extras addon. Gated by EnableStationAutoPopulate.
    //
    // Scoped to the network of a bound Remote Terminal you are carrying - the same convention as
    // smart overflow and network-key unlock - so no multi-network cache is needed. In
    // multiplayer the server resolves that network from the sender's carried Remote Terminal (or
    // nearest Terminal) and performs the Core mutation and disk extraction itself.
    public static class StationAutoPopulateService
    {
        // The set of station tiles some recipe actually requires. Computed once (recipes are fixed
        // after load) so a fill does not re-scan every recipe. Filters out plain blocks a storage
        // item might place but no recipe uses as a station.
        private static HashSet<int> _recipeStationTiles;

        public static int Execute(CraftingCoreEntity core)
        {
            if (core == null || Main.netMode == NetmodeID.MultiplayerClient)
                return 0;

            var diskIds = FindCarriedNetwork(Main.LocalPlayer);
            // No carried Remote Terminal (or its network is empty): fall back to the network of the
            // Crafting Terminal nearest the Core. The Core sits in the world beside its base, so this
            // is the intuitive source; it matches the Remote-Terminal convention rather than replacing it.
            if (diskIds == null || diskIds.Count == 0)
                diskIds = FindNearestTerminalNetwork(core);
            if (diskIds == null || diskIds.Count == 0)
                return 0;

            return ExecuteForNetwork(core, diskIds);
        }

        // Mutates the Core and the already-resolved server/SP disk network. Callers on the server
        // begin modification tracking and sync the Core/disk deltas after this returns.
        public static int ExecuteForNetwork(CraftingCoreEntity core, List<Guid> diskIds)
        {
            if (core == null || diskIds == null || diskIds.Count == 0)
                return 0;

            var sys = StorageWorldSystem.Instance;
            if (sys == null)
                return 0;

            core.EnsureSlotsInitialized();

            // Tiles the Core already provides, and the free slots left to fill.
            var have = new HashSet<int>();
            int free = 0;
            for (int s = 0; s < CraftingCoreEntity.StationSlotCount; s++)
            {
                var it = core.StationSlots[s];
                if (it == null || it.IsAir) { free++; continue; }
                if (it.createTile >= TileID.Dirt) have.Add(it.createTile);
            }
            if (free <= 0)
                return 0;

            // A higher-tier station satisfies a lower-tier recipe through the adjTile system (a Mythril
            // Anvil counts as an Anvil), and the crafting resolver applies that when checking stations.
            // Expand what the Core "has" the same way, so a tile already covered by an adjTile is not
            // treated as missing and filled with a redundant lower-tier station.
            AdjTileHelper.ExpandAll(have);

            var needed = RecipeStationTiles();
            var missing = new HashSet<int>();
            foreach (int t in needed)
                if (!have.Contains(t)) missing.Add(t);
            if (missing.Count == 0)
                return 0;

            // Station items in storage that provide a needed tile the Core lacks (one per item type).
            var candidates = new List<StationCandidate>();
            var seenType = new HashSet<int>();
            foreach (var id in diskIds)
            {
                var disk = sys.GetDiskData(id);
                if (disk?.Items == null) continue;
                foreach (var stored in disk.Items)
                {
                    Item item = stored.ToItem();
                    if (item == null || item.IsAir) continue;
                    if (item.createTile < TileID.Dirt) continue;

                    // The tiles this item provides to the Core: its own createTile plus every adjTile
                    // equivalent, so a Mythril Anvil counts as covering both Mythril Anvil and Anvil.
                    var provided = new HashSet<int> { item.createTile };
                    AdjTileHelper.ExpandAll(provided);

                    bool coversMissing = false;
                    foreach (int t in provided)
                        if (missing.Contains(t)) { coversMissing = true; break; }
                    if (!coversMissing) continue;
                    if (!seenType.Add(item.type)) continue;
                    candidates.Add(new StationCandidate(item.type, new List<int>(provided).ToArray(), item.rare, item.value));
                }
            }
            if (candidates.Count == 0)
                return 0;

            var plan = StationAutoPopulateRule.PlanInsertions(candidates, missing, free);
            int inserted = 0;

            foreach (int itemType in plan)
            {
                int slot = FirstEmptySlot(core);
                if (slot < 0)
                    break;

                Item station = sys.ExtractItem(diskIds, itemType, 1);
                if (station == null || station.IsAir)
                    continue;

                if (!core.InsertStation(station, slot))
                {
                    // No room after all - put it straight back so nothing is lost.
                    sys.InsertItem(diskIds, station);
                    continue;
                }

                inserted++;
            }

            if (inserted > 0)
            {
                sys.BumpStorageVersion();
                BackupSystem.MarkDirty();
            }
            return inserted;
        }

        // The network of a bound Remote Terminal the given player is carrying, or null.
        public static List<System.Guid> FindCarriedNetwork(Player player)
        {
            if (player == null)
                return null;
            foreach (Item inv in player.inventory)
            {
                if (inv.IsAir || inv.ModItem is not RemoteTerminal remote)
                    continue;
                TerminalEntity terminal = remote.FindBoundTerminal();
                if (terminal == null)
                    continue;
                var ids = StorageNetwork.GetAllConnectedDiskIds(terminal.Position);
                if (ids != null && ids.Count > 0)
                    return ids;
            }
            return null;
        }

        // The network of the Crafting Terminal nearest the Core, within the usual network radius, or
        // null. Used when no bound Remote Terminal is carried: the Core is placed in the world beside
        // its base, so the nearest Terminal is the network the player is standing at. Same radius and
        // distance metric as StorageNetwork.HasTerminalNearby.
        public static List<System.Guid> FindNearestTerminalNetwork(CraftingCoreEntity core)
        {
            if (core == null)
                return null;

            int cx = core.Position.X;
            int cy = core.Position.Y;
            int radiusSq = StorageNetwork.SearchRadius * StorageNetwork.SearchRadius;

            TerminalEntity nearest = null;
            int bestDistSq = int.MaxValue;
            foreach (var kvp in TileEntity.ByID)
            {
                if (kvp.Value is not TerminalEntity terminal)
                    continue;
                int dx = cx - terminal.Position.X;
                int dy = cy - terminal.Position.Y;
                int distSq = dx * dx + dy * dy;
                if (distSq <= radiusSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    nearest = terminal;
                }
            }

            if (nearest == null)
                return null;

            return StorageNetwork.GetAllConnectedDiskIds(nearest.Position);
        }

        private static int FirstEmptySlot(CraftingCoreEntity core)
        {
            for (int s = 0; s < CraftingCoreEntity.StationSlotCount; s++)
                if (core.StationSlots[s].IsAir)
                    return s;
            return -1;
        }

        private static HashSet<int> RecipeStationTiles()
        {
            if (_recipeStationTiles != null)
                return _recipeStationTiles;

            var set = new HashSet<int>();
            foreach (Recipe r in Main.recipe)
            {
                if (r?.requiredTile == null) continue;
                foreach (int t in r.requiredTile)
                    if (t >= TileID.Dirt) set.Add(t);
            }
            _recipeStationTiles = set;
            return set;
        }
    }
}
