using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using TerraStorage.Content.Tiles;

namespace TerraStorage.Content.Items
{
    // Registers Storage Disk crafting recipes. Only the initial Tier 1 recipe is registered
    // here. Tier 2–6 disks are obtained exclusively by upgrading through the Terminal's
    // Disks tab, which preserves the disk's GUID and stored items.
    public class DiskRecipeSystem : ModSystem
    {
        public override void AddRecipes()
        {
            // Tier 1: Basic Storage Disk (64 stacks)
            Recipe.Create(ModContent.ItemType<StorageDiskTier1>())
                .AddRecipeGroup(TileRecipeSystem.GroupGoldBar, 10)
                .AddIngredient(ItemID.Glass, 3)
                .AddIngredient(ItemID.Lens, 1)
                .AddTile(TileID.Anvils)
                .Register();

            // Research Disk: unlocks the Journey Mode research-duplication tab. Only craftable in a
            // Journey Mode world (it does nothing otherwise) and gated by the same server flag, so it
            // cannot be made when the feature is off. Late-game materials at an Ancient Manipulator.
            // NOTE: recipe + gating are a design call (see DECISIONS.md) - Ky can retune freely.
            var research = Recipe.Create(ModContent.ItemType<ResearchDisk>())
                .AddIngredient(ItemID.FragmentSolar, 1)
                .AddIngredient(ItemID.LunarTabletFragment, 1)
                .AddIngredient(ItemID.Glass, 10)
                .AddTile(TileID.LunarCraftingStation);
            research.AddCondition(Language.GetText("Mods.TerraStorage.Research.CondJourney"), () => Main.GameModeInfo.IsJourneyMode);
            research.AddCondition(Language.GetText("Mods.TerraStorage.Research.CondEnabled"),
                () => RequisitionConfig.Instance?.EnableResearchDuplication == true);
            research.Register();
        }
    }
}
