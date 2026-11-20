using System.Collections.Generic;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerraStorage.Common;

namespace TerraStorage.Content.Items
{
    // The Research Disk: a disk that, once inserted in a Drive Bay connected to a Crafting Terminal,
    // unlocks a "Research" tab in that Terminal. The tab lists every item the player has researched
    // in Journey Mode and lets them spawn unlimited copies of any of them - the same idea as Magic
    // Storage's research add-on, requested by the community and offered by FallenStar.
    //
    // It is not a StorageDiskBase: it stores no items and needs no GUID or DiskData entry. The bay
    // accepts it in a disk slot (see DriveBayEntity.InsertDisk) purely as a key that unlocks the tab;
    // the Terminal detects its presence with TerminalEntity.HasResearchDisk.
    //
    // Gated three ways (see ResearchRule.TabVisible): a server config flag, a Journey Mode world, and
    // single-player. Duplication is a cheat-like power, so it is off by default and never MP.
    public class ResearchDisk : ModItem
    {
        public override void SetStaticDefaults()
        {
            // Not itself researchable: it is the key to the duplication menu, not something to dupe.
            Item.ResearchUnlockCount = 0;
        }

        public override void SetDefaults()
        {
            Item.width = 24;
            Item.height = 24;
            Item.maxStack = 1;
            Item.value = Item.buyPrice(gold: 20);
            Item.rare = ItemRarityID.Red;
        }

        public override void ModifyTooltips(List<TooltipLine> tooltips)
        {
            tooltips.Add(new TooltipLine(Mod, "ResearchDiskDesc",
                Language.GetTextValue("Mods.TerraStorage.UI.ResearchDisk.Desc")));
            tooltips.Add(new TooltipLine(Mod, "ResearchDiskHint",
                Language.GetTextValue("Mods.TerraStorage.UI.ResearchDisk.Hint")));
        }
    }
}
