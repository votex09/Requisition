using System;
using System.ComponentModel;
using Newtonsoft.Json;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using TerraStorage.Content.UI.Elements;

namespace TerraStorage
{
    public class RequisitionClientConfig : ModConfig
    {
        public static RequisitionClientConfig Instance { get; private set; }

        public override ConfigScope Mode => ConfigScope.ClientSide;

        public override void OnLoaded() => Instance = this;

        [JsonIgnore]
        [ShowDespiteJsonIgnore]
        [CustomModConfigItem(typeof(VersionConfigElement))]
        public string Version => ModContent.GetInstance<Requisition>().Version.ToString();

        [Header("General")]

        [DefaultValue(true)]
        public bool RememberSearchQuery { get; set; }

        [DefaultValue(true)]
        public bool InStorageTooltip { get; set; }

        private const int MinimumGridScrollRows = 1;
        private const int MaximumGridScrollRows = 255;
        private const int DefaultGridScrollRows = 3;

        [DefaultValue(DefaultGridScrollRows)]
        [Range(MinimumGridScrollRows, MaximumGridScrollRows)]
        public int GridScrollRows { get; set; }

        public static int GetGridScrollRows()
        {
            int configuredRows = Instance?.GridScrollRows ?? DefaultGridScrollRows;

            return Math.Clamp(configuredRows, MinimumGridScrollRows, MaximumGridScrollRows);
        }

        [Header("Utilities")]

        // Pure-UX Extras features from FallenStar's "Requisition Extras" addon (github.com/FallenStar08).
        // These only change what this client displays, so they stay client-side; the world-mutating
        // Extras toggles (sell duplicates, smart overflow, network-key unlock) are server-side.
        [DefaultValue(true)]
        public bool EnableRemoteTooltips { get; set; }

        [DefaultValue(true)]
        [ReloadRequired]
        public bool EnableFishingCategory { get; set; }

        [DefaultValue(true)]
        [ReloadRequired]
        public bool EnablePetsCategory { get; set; }

        [DefaultValue(true)]
        public bool EnableChestUnlockMessages { get; set; }

        // Crafting-Core "fill stations" button. Off by default: it is new, moves items from storage
        // into the Core, and has not been verified in-game yet. Flip on after testing.
        [DefaultValue(false)]
        public bool EnableStationAutoPopulate { get; set; }

        [Header("CraftingTree")]

        [DefaultValue(1.0f)]
        [Range(0.3f, 2.0f)]
        [Increment(0.1f)]
        public float CraftingTreeDefaultZoom { get; set; }

        [Header("Appearance")]

        [DefaultValue(85)]
        [Range(0, 100)]
        [Increment(5)]
        [Slider]
        public int PanelUnderlayOpacity { get; set; }

        [Header("Debug")]

        [DefaultValue(false)]
        public bool DebugTooltips { get; set; }

        [JsonIgnore]
        [ShowDespiteJsonIgnore]
        [CustomModConfigItem(typeof(BackupRestoreConfigElement))]
        public object BackupRestore => null;
    }
}
