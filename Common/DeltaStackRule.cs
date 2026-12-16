using System;
using System.Collections.Generic;

namespace TerraStorage.Common
{
    // Keeps the client's pooled stacks for one (type, prefix) in step with the server's total.
    //
    // A delta names only the new total for a pooled item, not where the server's stacks were split.
    // The old client code added the whole difference to the first matching stack (and removed only
    // that stack when it went non-positive), which left every stack behind it untouched: withdrawing
    // or crafting across two stacks of one item left the client showing stock the server no longer
    // had. This rule adjusts the existing stacks in the same order the server does - filling from
    // the first partial stack on growth, draining from the first matching stack on shrink - and
    // splits new stacks at maxStack so the mirror always has the exact total and valid stack sizes.
    public static class DeltaStackRule
    {
        public static void Apply(List<int> counts, int newTotal, int maxStack)
        {
            if (counts == null)
                return;

            if (maxStack < 1)
                maxStack = 1;

            if (newTotal <= 0)
            {
                counts.Clear();
                return;
            }

            NormalizeExisting(counts, maxStack);

            int current = 0;
            foreach (int count in counts)
                current += count;

            if (current == newTotal)
                return;

            if (current < newTotal)
            {
                int toAdd = newTotal - current;

                for (int i = 0; i < counts.Count && toAdd > 0; i++)
                {
                    int room = maxStack - counts[i];
                    if (room <= 0)
                        continue;

                    int add = Math.Min(room, toAdd);
                    counts[i] += add;
                    toAdd -= add;
                }

                while (toAdd > 0)
                {
                    int take = Math.Min(toAdd, maxStack);
                    counts.Add(take);
                    toAdd -= take;
                }
                return;
            }

            int toRemove = current - newTotal;
            int index = 0;
            while (toRemove > 0 && index < counts.Count)
            {
                int take = Math.Min(counts[index], toRemove);
                counts[index] -= take;
                toRemove -= take;

                if (counts[index] <= 0)
                {
                    counts.RemoveAt(index);
                    continue;
                }

                index++;
            }
        }

        // A client that already diverged under the old rule can hold a stack above maxStack or a
        // zero/negative entry. Split oversized stacks back into valid sizes first so growth and
        // shrink below operate on a sane layout and the final total is exact either way.
        private static void NormalizeExisting(List<int> counts, int maxStack)
        {
            for (int i = 0; i < counts.Count; )
            {
                int count = counts[i];
                if (count <= 0)
                {
                    counts.RemoveAt(i);
                    continue;
                }

                if (count > maxStack)
                {
                    counts[i] = maxStack;
                    int remaining = count - maxStack;
                    int insertAt = i + 1;
                    while (remaining > 0)
                    {
                        int take = Math.Min(remaining, maxStack);
                        counts.Insert(insertAt++, take);
                        remaining -= take;
                    }
                }

                i++;
            }
        }
    }
}
