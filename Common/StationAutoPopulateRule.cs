using System.Collections.Generic;

namespace TerraStorage.Common
{
    // Which station items to pull from storage to fill a Crafting Core's empty station slots so the
    // most currently-missing crafting stations become available. Terraria-free: it works on plain
    // descriptors and returns item types to insert, so the selection is testable without an Item or
    // a disk. The caller has already limited candidates to station items that actually provide one of
    // the missing tiles; this only decides which of them to take and in what order.
    public readonly struct StationCandidate
    {
        public readonly int ItemType;
        public readonly int[] ProvidedTiles;
        public readonly int Rarity;
        public readonly int Value;
        public StationCandidate(int itemType, int[] providedTiles, int rarity, int value)
        {
            ItemType = itemType;
            ProvidedTiles = providedTiles;
            Rarity = rarity;
            Value = value;
        }
    }

    public static class StationAutoPopulateRule
    {
        // Greedy set-cover: repeatedly take the candidate that covers the most still-missing tiles
        // (ties broken by rarity, then value), one per item type, until nothing covers a missing tile
        // or the free slots run out. Returns item types to insert, in pick order.
        public static List<int> PlanInsertions(IReadOnlyList<StationCandidate> candidates, IReadOnlyCollection<int> missingTiles, int freeSlots)
        {
            var result = new List<int>();
            if (candidates == null || missingTiles == null || missingTiles.Count == 0 || freeSlots <= 0)
                return result;

            var remaining = new HashSet<int>(missingTiles);
            var usedTypes = new HashSet<int>();
            var seenType = new HashSet<int>();

            // Dedup by item type, keeping the first occurrence (scan order).
            var pool = new List<StationCandidate>(candidates.Count);
            foreach (var c in candidates)
            {
                if (c.ProvidedTiles == null || c.ProvidedTiles.Length == 0) continue;
                if (!seenType.Add(c.ItemType)) continue;
                pool.Add(c);
            }

            while (remaining.Count > 0 && result.Count < freeSlots)
            {
                int best = -1, bestCover = 0;
                for (int i = 0; i < pool.Count; i++)
                {
                    var c = pool[i];
                    if (usedTypes.Contains(c.ItemType)) continue;

                    int cover = 0;
                    foreach (var t in c.ProvidedTiles)
                        if (remaining.Contains(t)) cover++;
                    if (cover <= 0) continue;

                    if (best < 0 || cover > bestCover
                        || (cover == bestCover && Better(pool[i], pool[best])))
                    {
                        best = i;
                        bestCover = cover;
                    }
                }

                if (best < 0)
                    break;

                result.Add(pool[best].ItemType);
                usedTypes.Add(pool[best].ItemType);
                foreach (var t in pool[best].ProvidedTiles)
                    remaining.Remove(t);
            }

            return result;
        }

        // Only consulted on a coverage tie: prefer the rarer, then more valuable, station item.
        private static bool Better(StationCandidate a, StationCandidate b)
        {
            if (a.Rarity != b.Rarity) return a.Rarity > b.Rarity;
            return a.Value > b.Value;
        }
    }
}
