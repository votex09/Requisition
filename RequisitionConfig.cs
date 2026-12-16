using System.ComponentModel;
using Newtonsoft.Json;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using TerraStorage.Common;
using TerraStorage.Content.UI.Elements;

namespace TerraStorage
{
    public class RequisitionConfig : ModConfig
    {
        public static RequisitionConfig Instance { get; private set; }

        public override ConfigScope Mode => ConfigScope.ServerSide;

        public override void OnLoaded() => Instance = this;

        [JsonIgnore]
        [ShowDespiteJsonIgnore]
        [CustomModConfigItem(typeof(VersionConfigElement))]
        public string Version => ModContent.GetInstance<Requisition>().Version.ToString();

        [DefaultValue(false)]
        public bool QuickStarterPack { get; set; }

        [DefaultValue(false)]
        public bool EasierRemoteTerminal { get; set; }

        [Header("Utilities")]

        // Utilities features merged from the standalone "Requisition Extras" addon by FallenStar
        // (github.com/FallenStar08). These mutate shared world state or the economy, so they are
        // server-authoritative in multiplayer; the pure-UX Extras toggles stay client-side.
        [DefaultValue(true)]
        public bool EnableSellDuplicatesTab { get; set; }

        // Share of an item's buy price (Item.value) paid when selling duplicates. A vendor pays half
        // the buy price, so 50% matches a vendor sale and 100% pays full buy price. Worthless gear
        // (value 0 or 1) sells for nothing; otherwise the discounted value floors at 1 copper.
        [DefaultValue(20)]
        [Range(0, 100)]
        [Increment(5)]
        [Slider]
        public int SellValuePercent { get; set; }

        public static long SellValueFor(int itemValue)
            => SellValueRule.For(itemValue, Instance?.SellValuePercent ?? 20);

        [DefaultValue(true)]
        public bool EnableSmartOverflow { get; set; }

        [DefaultValue(true)]
        public bool EnableNetworkKeyUnlock { get; set; }

        [Header("ResearchDuplication")]

        // Journey Mode research duplication via the Research Disk. Cheat-like (spawns items from
        // nothing), so it is off by default and, unlike the Utilities toggles, also needs a Journey
        // Mode world before the tab appears (see ResearchRule.TabVisible). Works in single-player
        // and multiplayer; in multiplayer the server grants each duplicated item from the player's
        // synced research state.
        [DefaultValue(false)]
        public bool EnableResearchDuplication { get; set; }

        // Journey Mode research-as-free-ingredients: the Crafting tab treats researched items as
        // unlimited ingredients, spawning them to cover a shortfall instead of requiring physical
        // stock. Needs EnableResearchDuplication and Journey Mode to take effect, in single-player
        // and multiplayer. Off by default (it changes core crafting and can spawn items from
        // nothing).
        [DefaultValue(false)]
        public bool EnableResearchCrafting { get; set; }
    }
}
