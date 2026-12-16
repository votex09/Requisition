using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader.Default;
using TerraStorage.Common;
using TerraStorage.Systems;

namespace TerraStorage.Content.UI.Extras
{
    // How a duplicate is chosen to keep when selling. Ported from Requisition Extras
    // (FallenStar), reworked to run on StoredItemStack so it respects Requisition's own
    // uniqueness rule (see StackIdentity): a stack that is its own item - mod data, or after
    // issue #2 a per-instance globalData like a WeaponPerks roll - is never a duplicate and is
    // never sold.
    public enum SellMode
    {
        KeepBestPrefix,   // Keep the highest-value copy of each item type, sell the rest.
        KeepFirstFound,   // Keep the first copy found, sell the rest regardless of prefix.
        ExactMatchesOnly, // Only sell copies that match an already-kept copy on type AND prefix.
    }

    public sealed class SellReportLine
    {
        public Item Sample;
        public int Count;
        public long Value;
    }

    public sealed class SellReport
    {
        public List<SellReportLine> Lines { get; } = new();
        public int ItemsSold;
        public long EarnedCopper;
        public bool BlockedMultiplayer;
    }

    // Which broad equipment groups the sell may touch.
    public enum EquipmentCategory
    {
        Weapons,
        Armor,
        Accessories,
        Other,
    }

    // Everything the sell honours: the mode, how many copies to keep per group, and which
    // categories are included.
    public sealed class SellOptions
    {
        public SellMode Mode = SellMode.KeepBestPrefix;
        public int KeepCount = 1;
        public readonly HashSet<EquipmentCategory> Included = new()
        {
            EquipmentCategory.Weapons,
            EquipmentCategory.Armor,
            EquipmentCategory.Accessories,
            EquipmentCategory.Other,
        };
    }

    public static class DuplicateSellService
    {
        // Broad equipment group for a stored stack, mirroring how the storage filter bar sorts
        // items so the Extras tab's category toggles line up with what the player sees.
        public static EquipmentCategory CategoryOf(Item item)
        {
            if (item.mountType != -1)
                return EquipmentCategory.Other;
            if (item.accessory)
                return EquipmentCategory.Accessories;
            if (item.headSlot >= 0 || item.bodySlot >= 0 || item.legSlot >= 0)
                return EquipmentCategory.Armor;
            if (item.damage > 0 || item.ammo > 0 || item.bait > 0 || item.pick > 0 || item.axe > 0
                || item.hammer > 0 || item.fishingPole > 0)
                return EquipmentCategory.Weapons;
            return EquipmentCategory.Other;
        }

        // Whether a stack is in scope given the included categories.
        public static bool ShouldSell(Item item, SellOptions options)
            => options.Included.Contains(CategoryOf(item));

        // Sells duplicate unstackable equipment across the given disks. Returns a report; the
        // caller shows it. Coins go to the local player. In singleplayer this mutates the disks
        // directly and bumps the storage version so the grid refreshes and the world saves.
        public static SellReport Execute(IReadOnlyList<Guid> diskIds, SellOptions options)
        {
            options ??= new SellOptions();
            var report = new SellReport();

            // Disk data is authoritative on the server; a client editing it would desync. MP
            // support needs a request packet (deferred), so refuse rather than corrupt state.
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                report.BlockedMultiplayer = true;
                return report;
            }

            var sys = StorageWorldSystem.Instance;
            if (sys == null || diskIds == null || diskIds.Count == 0)
                return report;

            var disks = diskIds.Select(sys.GetDiskData).Where(d => d != null).ToList();
            if (disks.Count == 0)
                return report;

            var favorites = StoragePlayerSystem.Local;
            var candidates = CollectCandidates(disks, favorites, options);
            if (candidates.Count == 0)
                return report;

            var toSell = SelectToSell(candidates, options.Mode, Math.Max(1, options.KeepCount));
            if (toSell.Count == 0)
                return report;

            var grouped = new Dictionary<(int, int), SellReportLine>();
            foreach (var c in toSell)
            {
                c.Disk.Items.Remove(c.Stack);

                long value = RequisitionConfig.SellValueFor(c.Value);
                report.EarnedCopper += value;
                report.ItemsSold++;

                var key = (c.Type, c.Prefix);
                if (!grouped.TryGetValue(key, out var line))
                {
                    line = new SellReportLine { Sample = c.Item, Count = 0, Value = 0 };
                    grouped[key] = line;
                    report.Lines.Add(line);
                }
                line.Count++;
                line.Value += value;
            }

            if (report.ItemsSold > 0)
            {
                GiveCoins(Main.LocalPlayer, report.EarnedCopper);
                sys.BumpStorageVersion();
                BackupSystem.MarkDirty();
            }

            return report;
        }

        private sealed class Candidate
        {
            public DiskData Disk;
            public StoredItemStack Stack;
            public Item Item;
            public int Type;
            public int Prefix;
            public int Value;
        }

        // Unstackable equipment only, skipping favorites, unloaded mod items, and any stack that
        // is its own item (IsUnique) - the last rule is what keeps a god-roll weapon from being
        // treated as a spare copy of a plain one.
        private static List<Candidate> CollectCandidates(List<DiskData> disks, StoragePlayerSystem favorites, SellOptions options)
        {
            var list = new List<Candidate>();
            foreach (var disk in disks)
            {
                foreach (var stored in disk.Items.ToList())
                {
                    if (stored.IsUnique)
                        continue;

                    Item item = stored.ToItem();
                    if (item == null || item.IsAir || item.maxStack != 1)
                        continue;
                    if (item.ModItem is UnloadedItem)
                        continue;
                    if (favorites.IsItemFavorited(item.type, item.prefix))
                        continue;
                    if (!ShouldSell(item, options))
                        continue;

                    list.Add(new Candidate
                    {
                        Disk = disk,
                        Stack = stored,
                        Item = item,
                        Type = item.type,
                        Prefix = item.prefix,
                        Value = item.value,
                    });
                }
            }
            return list;
        }

        private static List<Candidate> SelectToSell(List<Candidate> candidates, SellMode mode, int keepCount)
        {
            // The decision lives in the Terraria-free DuplicateSellRule so it can be unit-tested
            // without an Item or a disk. This maps Candidates to (type, prefix, value) triples and
            // back. The caller only removes the returned stacks and totals them, so the order the
            // indices come back in does not matter.
            var triples = candidates
                .Select(c => new SellCandidate(c.Type, c.Prefix, c.Value))
                .ToList();
            var indices = DuplicateSellRule.IndicesToSell(triples, MapMode(mode), keepCount);
            return indices.Select(i => candidates[i]).ToList();
        }

        private static SellMatchMode MapMode(SellMode mode) => mode switch
        {
            SellMode.KeepFirstFound => SellMatchMode.KeepFirstFound,
            SellMode.ExactMatchesOnly => SellMatchMode.ExactMatchesOnly,
            _ => SellMatchMode.KeepBestPrefix,
        };

        private static void GiveCoins(Player player, long totalCopper)
        {
            if (player == null || totalCopper <= 0)
                return;

            var src = player.GetSource_Misc("Requisition_SellDuplicates");
            GiveCoin(player, src, ItemID.PlatinumCoin, totalCopper / 1_000_000);
            totalCopper %= 1_000_000;
            GiveCoin(player, src, ItemID.GoldCoin, totalCopper / 10_000);
            totalCopper %= 10_000;
            GiveCoin(player, src, ItemID.SilverCoin, totalCopper / 100);
            GiveCoin(player, src, ItemID.CopperCoin, totalCopper % 100);
        }

        private static void GiveCoin(Player player, Terraria.DataStructures.IEntitySource src, int coinType, long count)
        {
            while (count > 0)
            {
                int stack = (int)Math.Min(count, 999);
                player.QuickSpawnItem(src, coinType, stack);
                count -= stack;
            }
        }

        public static string FormatCoins(long copper)
        {
            var parts = new List<string>();
            long plat = copper / 1_000_000; copper %= 1_000_000;
            long gold = copper / 10_000; copper %= 10_000;
            long silver = copper / 100;
            long cop = copper % 100;
            if (plat > 0) parts.Add($"{plat} Plat");
            if (gold > 0) parts.Add($"{gold} Gold");
            if (silver > 0) parts.Add($"{silver} Silver");
            if (cop > 0 || parts.Count == 0) parts.Add($"{cop} Copper");
            return string.Join(", ", parts);
        }
    }
}
