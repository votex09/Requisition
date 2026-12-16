using System;
using System.Collections.Generic;
using Terraria;
using Terraria.GameContent.Creative;
using Terraria.ID;
using Terraria.ModLoader;
using TerraStorage;
using TerraStorage.Helpers;

namespace TerraStorage.Systems
{
    // Builds and maintains a reverse-lookup index mapping each craftable item type to the
    // list of all <see cref="Recipe"/>s that produce it. Built once in
    // <see cref="PostAddRecipes"/> and then used throughout the session by
    // <see cref="Helpers.RecipeResolver"/> to avoid O(n) scans over all recipes per lookup. 
    public class RecipeCacheSystem : ModSystem
    {
        // Maps item type -> list of recipes that produce that item.
        public Dictionary<int, List<Recipe>> RecipesByResult { get; private set; } = new();

        public static RecipeCacheSystem Instance => ModContent.GetInstance<RecipeCacheSystem>();

        // Journey Mode research-as-free-ingredients. The hook is installed once and self-gates on
        // every call, so toggling the config or changing mode takes effect live. It returns null
        // (=> no change to crafting) unless both research flags are on and the world is Journey
        // Mode. On a client/single-player it reads the local player's creative tracker; server
        // handlers install a per-request hook that reads that sender's synced research state.
        public override void Load()
        {
            RecipeResolver.ResearchedItemTypes = ResearchedTypesForCrafting;
        }

        public override void Unload()
        {
            RecipeResolver.ResearchedItemTypes = null;
        }

        public static HashSet<int> ResearchedTypesForPlayer(Player player)
        {
            var cfg = RequisitionConfig.Instance;
            if (cfg == null || !cfg.EnableResearchCrafting || !cfg.EnableResearchDuplication)
                return null;
            if (!Main.GameModeInfo.IsJourneyMode)
                return null;

            if (Main.netMode == NetmodeID.Server)
            {
                if (player == null)
                    return null;
                var synced = player.GetModPlayer<StoragePlayerSystem>().ServerResearchedTypes;
                return synced != null && synced.Count > 0 ? synced : null;
            }

            var sacrifices = (player ?? Main.LocalPlayer)?.creativeTracker?.ItemSacrifices;
            if (sacrifices == null)
                return null;

            var list = new List<int>();
            sacrifices.FillListOfItemsThatCanBeObtainedInfinitely(list);
            return list.Count > 0 ? new HashSet<int>(list) : null;
        }

        private static HashSet<int> ResearchedTypesForCrafting()
        {
            // Server handlers temporarily replace RecipeResolver.ResearchedItemTypes with a
            // requester-specific hook; outside one there is no "local player" whose research counts.
            if (Main.netMode == NetmodeID.Server)
                return null;
            return ResearchedTypesForPlayer(Main.LocalPlayer);
        }

        public override void PostAddRecipes()
        {
            BuildCache();
        }

        private void BuildCache()
        {
            RecipesByResult.Clear();

            for (int i = 0; i < Recipe.numRecipes; i++)
            {
                var recipe = Main.recipe[i];
                if (recipe == null || recipe.createItem == null || recipe.createItem.type <= ItemID.None)
                    continue;

                int resultType = recipe.createItem.type;
                if (!RecipesByResult.ContainsKey(resultType))
                    RecipesByResult[resultType] = new List<Recipe>();

                RecipesByResult[resultType].Add(recipe);
            }
        }

        // Shared miss result: GetRecipesFor is called from per-frame draw paths (Crafting Tree
        // node indicators), where allocating a fresh empty list per call is churn. Callers only
        // read the result.
        private static readonly List<Recipe> Empty = new();

        // Get all recipes that produce the given item type. Do not mutate the result.
        public List<Recipe> GetRecipesFor(int itemType)
        {
            return RecipesByResult.TryGetValue(itemType, out var recipes) ? recipes : Empty;
        }

        // Allocation-free existence check for per-frame callers.
        public bool HasRecipesFor(int itemType) => RecipesByResult.ContainsKey(itemType);
    }
}
