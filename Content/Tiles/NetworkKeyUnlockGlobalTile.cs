using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using TerraStorage.Content.Items;
using TerraStorage.Helpers;
using TerraStorage.Systems;


namespace TerraStorage.Content.Tiles
{
    // Lets a locked chest be opened with a key held in your storage network instead of your
    // inventory, as long as you carry a bound Remote Terminal. Feature contributed by FallenStar
    // (github.com/FallenStar08), merged from the standalone Requisition Extras addon.
    // Gated by EnableNetworkKeyUnlock.
    //
    // Scoped narrower than the addon: the addon searched every bound network via a cache; this
    // uses the network of a Remote Terminal you are actually carrying, which needs no cache.
    // In multiplayer the client sends the chest's top-left tile and the server validates reach,
    // consumes the key from the carried network and unlocks the chest authoritatively.
    public class NetworkKeyUnlockGlobalTile : GlobalTile
    {
        // Keys that are not used up when they unlock a chest.
        public static bool IsKeyConsumed(int keyType) => keyType != ItemID.ShadowKey;

        public static bool IsContainerType(int type)
            => Main.tileContainer[type]
               || TileID.Sets.BasicChest[type]
               || TileID.Sets.IsAContainer[type];

        public static bool IsLockedChest(int x, int y, int type)
            => Chest.IsLocked(x, y) || TileLoader.IsLockedChest(x, y, type);

        // The network of a bound Remote Terminal the player carries that holds at least one key of
        // this type, or null. Shared by the client's click test and the server's validation.
        public static System.Collections.Generic.List<System.Guid> FindNetworkHoldingKey(Player player, int keyType)
        {
            var sys = StorageWorldSystem.Instance;
            if (sys == null || player == null)
                return null;

            foreach (Item inv in player.inventory)
            {
                if (inv.IsAir || inv.ModItem is not RemoteTerminal remote)
                    continue;
                TerminalEntity terminal = remote.FindBoundTerminal();
                if (terminal == null)
                    continue;

                var ids = StorageNetwork.GetAllConnectedDiskIds(terminal.Position);
                if (ids != null && ids.Count > 0 && sys.CountItem(ids, keyType) > 0)
                    return ids;
            }
            return null;
        }

        public override void RightClick(int x, int y, int type)
        {
            if (RequisitionConfig.Instance?.EnableNetworkKeyUnlock != true)
                return;
            Tile tile = Main.tile[x, y];

            if (!IsContainerType(type))
                return;

            if (!IsLockedChest(x, y, type))
                return;

            Player player = Main.LocalPlayer;
            int requiredKey = GetRequiredKey(tile, type);
            if (requiredKey <= ItemID.None)
                return;

            // If you carry the key yourself, vanilla opens it; don't touch the network.
            if (player.HasItem(requiredKey))
                return;

            // Unlock must target the chest's top-left tile or its art breaks.
            int left = x - (tile.TileFrameX % 36 / 18);
            int top = y - (tile.TileFrameY % 36 / 18);

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                // The server resolves the carried network and validates that it holds the key,
                // so the client does not depend on its mirrored disk data being up to date.
                NetworkHandler.SendNetworkKeyUnlockRequest(
                    ModLoader.GetMod("TerraStorage"), left, top);
                return;
            }

            var diskIds = FindNetworkHoldingKey(player, requiredKey);
            if (diskIds == null)
                return;

            if (!Chest.Unlock(left, top))
                return;

            if (IsKeyConsumed(requiredKey))
                StorageWorldSystem.Instance.ExtractItem(diskIds, requiredKey, 1);

            if (RequisitionClientConfig.Instance?.EnableChestUnlockMessages == true)
                Main.NewText($"Unlocked with {Lang.GetItemNameValue(requiredKey)} from storage.",
                    new Microsoft.Xna.Framework.Color(150, 200, 255));
        }

        public static int GetRequiredKey(Tile tile, int tileType)
        {
            int style = tile.TileFrameX / 36;
            if (tileType == TileID.Containers && style < Chest.chestTypeToIcon.Length)
            {
                int key = Chest.chestTypeToIcon[style];
                if (key > ItemID.None)
                    return key;
            }
            if (tileType == TileID.Containers2 && style < Chest.chestTypeToIcon2.Length)
            {
                int key = Chest.chestTypeToIcon2[style];
                if (key > ItemID.None)
                    return key;
            }
            return ItemID.None;
        }
    }
}
