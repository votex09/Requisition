namespace TerraStorage.Common
{
    // The decisions behind the Journey Mode research-duplication disk, kept free of Terraria so they
    // can be tested. The disk lets a player read their researched items from the Terminal and spawn
    // unlimited copies - a cheat-like feature, so it is gated hard: a server flag, a Journey Mode
    // world, a research disk actually inserted in the network, and single-player only (in multiplayer
    // the duplication would have to be server-authorised, which it is not yet).
    public static class ResearchRule
    {
        // Whether the Research tab should appear in the Terminal at all. Every gate must hold:
        //   featureEnabled  - the server config flag (default off: it duplicates items from nothing)
        //   journeyMode     - research only exists in a Journey Mode world
        //   hasResearchDisk - a research disk is inserted in the Terminal's connected network
        //   singlePlayer    - multiplayer is not supported yet
        public static bool TabVisible(bool featureEnabled, bool journeyMode, bool hasResearchDisk, bool singlePlayer)
            => featureEnabled && journeyMode && hasResearchDisk && singlePlayer;

        // Whether a particular item may be duplicated: it must be fully researched. The caller reads
        // that from the player's research state; this only states the rule so it is checked in one
        // place and can be tested.
        public static bool CanDuplicate(bool itemIsResearched)
            => itemIsResearched;

        // How many of an item one duplication click yields. A normal click takes a single unit; a
        // request for a full stack is capped at the item's own max stack (so a maxStack 1 item never
        // yields a stack of 999). A non-positive request or max stack yields nothing.
        public static int StackToSpawn(int requested, int maxStack)
        {
            if (requested <= 0 || maxStack <= 0)
                return 0;
            return requested < maxStack ? requested : maxStack;
        }
    }
}
