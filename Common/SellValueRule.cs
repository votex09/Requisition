using System;

namespace TerraStorage.Common
{
    // How much one sold duplicate pays, in copper, at a configured percentage of the item's NPC
    // sell value. Kept Terraria-free so the money rule is the real code the game runs, not a copy.
    //
    // The rule (Ky's spec): worthless gear (NPC value 0 or 1) sells for nothing; at 100% the item
    // is worth full price with no discount; otherwise the discounted value floors at 1 copper so a
    // bulk sell of cheap-but-not-worthless gear still pays something.
    public static class SellValueRule
    {
        public static long For(int itemValue, int percent)
        {
            if (percent >= 100)
                return itemValue;
            if (itemValue <= 1)
                return 0;
            return Math.Max(1, (long)(itemValue * percent / 100f));
        }
    }
}
