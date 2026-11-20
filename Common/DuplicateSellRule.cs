using System.Collections.Generic;
using System.Linq;

namespace TerraStorage.Common
{
    // Which copies of duplicate gear to sell. Terraria-free: it works on (type, prefix, value)
    // triples in scan order and returns the indices to sell, so the selection rule is the real code
    // the game runs and can be tested without an Item, a disk, or a favorite set. The caller has
    // already dropped favourites, unique (per-instance) stacks, stackables and out-of-category
    // items - this only decides, among the remaining spares, which to keep.
    public enum SellMatchMode
    {
        KeepBestPrefix,   // Keep the highest-value copies of each type, sell the rest.
        KeepFirstFound,   // Keep the first keepCount in scan order, sell the rest regardless of prefix.
        ExactMatchesOnly, // Keep up to keepCount of each exact type+prefix, sell the surplus.
    }

    public readonly struct SellCandidate
    {
        public readonly int Type;
        public readonly int Prefix;
        public readonly int Value;
        public SellCandidate(int type, int prefix, int value)
        {
            Type = type;
            Prefix = prefix;
            Value = value;
        }
    }

    public static class DuplicateSellRule
    {
        // Returns the indices (into candidates) to sell, in scan order.
        public static List<int> IndicesToSell(IReadOnlyList<SellCandidate> candidates, SellMatchMode mode, int keepCount)
        {
            if (keepCount < 1)
                keepCount = 1;
            var sold = new List<int>();

            if (mode == SellMatchMode.ExactMatchesOnly)
            {
                // Keep up to keepCount of each exact type+prefix; sell the surplus.
                var seen = new Dictionary<(int, int), int>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    var key = (candidates[i].Type, candidates[i].Prefix);
                    seen.TryGetValue(key, out int n);
                    seen[key] = n + 1;
                    if (n >= keepCount)
                        sold.Add(i);
                }
                return sold;
            }

            // Group by type, preserving scan order within each group.
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!groups.TryGetValue(candidates[i].Type, out var g))
                    groups[candidates[i].Type] = g = new List<int>();
                g.Add(i);
            }

            foreach (var g in groups.Values)
            {
                if (g.Count <= keepCount)
                    continue;

                // KeepBestPrefix keeps the highest-value copies (stable: ties keep the earlier scan
                // position); KeepFirstFound keeps the first keepCount in scan order.
                List<int> ordered = mode == SellMatchMode.KeepBestPrefix
                    ? g.Select((idx, order) => (idx, order))
                        .OrderByDescending(x => candidates[x.idx].Value)
                        .ThenBy(x => x.order)
                        .Select(x => x.idx).ToList()
                    : g;

                for (int i = keepCount; i < ordered.Count; i++)
                    sold.Add(ordered[i]);
            }

            sold.Sort();
            return sold;
        }
    }
}
