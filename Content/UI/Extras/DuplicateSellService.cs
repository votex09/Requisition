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

    public static class DuplicateSellService
    {
        // Sells duplicate unstackable equipment across the given disks. Returns a report; the
        // caller shows it. Coins go to the local player. In singleplayer this mutates the disks
        // directly and bumps the storage version so the grid refreshes and the world saves.
        public static SellReport Execute(IReadOnlyList<Guid> diskIds, SellMode mode)
        {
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
            var candidates = CollectCandidates(disks, favorites);
            if (candidates.Count == 0)
                return report;

            var toSell = SelectToSell(candidates, mode);
            if (toSell.Count == 0)
                return report;

            var grouped = new Dictionary<(int, int), SellReportLine>();
            foreach (var c in toSell)
            {
                c.Disk.Items.Remove(c.Stack);

                long value = Math.Max(1, (long)(c.Value * 0.20f));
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
        private static List<Candidate> CollectCandidates(List<DiskData> disks, StoragePlayerSystem favorites)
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

        private static List<Candidate> SelectToSell(List<Candidate> candidates, SellMode mode)
        {
            var sold = new List<Candidate>();

            if (mode == SellMode.ExactMatchesOnly)
            {
                var seen = new HashSet<(int, int)>();
                foreach (var c in candidates)
                {
                    var key = (c.Type, c.Prefix);
                    if (!seen.Add(key))
                        sold.Add(c); // a second+ copy of the exact same type+prefix
                }
                return sold;
            }

            // Group by type; keep one, sell the rest.
            var groups = new Dictionary<int, List<Candidate>>();
            foreach (var c in candidates)
            {
                if (!groups.TryGetValue(c.Type, out var g))
                    groups[c.Type] = g = new List<Candidate>();
                g.Add(c);
            }

            foreach (var g in groups.Values)
            {
                if (g.Count < 2)
                    continue;

                int keepIndex = 0;
                if (mode == SellMode.KeepBestPrefix)
                {
                    for (int i = 1; i < g.Count; i++)
                        if (g[i].Value > g[keepIndex].Value)
                            keepIndex = i; // first wins ties
                }

                for (int i = 0; i < g.Count; i++)
                    if (i != keepIndex)
                        sold.Add(g[i]);
            }

            return sold;
        }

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
