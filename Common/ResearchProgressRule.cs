namespace TerraStorage.Common
{
    // The arithmetic behind researching an item from storage, kept free of Terraria so it can be
    // tested. Research progress is (current, needed): an item is fully researched when current has
    // reached needed. To finish an item from storage you need (needed - current) more, and you can
    // only do it when that many copies are actually sitting in the storage network.
    public static class ResearchProgressRule
    {
        // An item with no defined research requirement (needed <= 0) is not researchable at all.
        public static bool IsResearchable(int needed) => needed > 0;

        public static bool IsComplete(int current, int needed) => needed > 0 && current >= needed;

        // How many more units are required to finish research (0 when already complete or not
        // researchable).
        public static int Remaining(int current, int needed)
        {
            if (needed <= 0 || current >= needed)
                return 0;
            return needed - current;
        }

        // Whether the network holds enough copies to finish research right now.
        public static bool CanResearchFromStorage(int current, int needed, int inStorage)
            => IsResearchable(needed) && inStorage >= Remaining(current, needed);
    }
}
