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
    // (github.com/FallenStar08), merged from the standalone Requisition Extras addon with
    // permission. Gated by EnableNetworkKeyUnlock.
    //
    // Scoped narrower than the addon: the addon searched every bound network via a cache; this
    // uses the network of a Remote Terminal you are actually carrying, which needs no cache.
    // Single-player only for now - unlocking a chest in multiplayer must be server-authoritative.
    public class NetworkKeyUnlockGlobalTile : GlobalTile
    {
        // Keys that are not used up when they unlock a chest.
        private static bool IsKeyConsumed(int keyType) => keyType != ItemID.ShadowKey;

        public override void RightClick(int x, int y, int type)
        {
            if (RequisitionClientConfig.Instance?.EnableNetworkKeyUnlock != true)
                return;
            if (Main.netMode != NetmodeID.SinglePlayer)
                return;
            Tile tile = Main.tile[x, y];

            bool isContainer = Main.tileContainer[type]
                || TileID.Sets.BasicChest[type]
                || TileID.Sets.IsAContainer[type];
            if (!isContainer)
                return;

            bool isLocked = Chest.IsLocked(x, y) || TileLoader.IsLockedChest(x, y, type);
            if (!isLocked)
                return;

            Player player = Main.LocalPlayer;
            int requiredKey = GetRequiredKey(tile, type);
            if (requiredKey <= ItemID.None)
                return;

            // If you carry the key yourself, vanilla opens it; don't touch the network.
            if (player.HasItem(requiredKey))
                return;

            // Find a network (via a bound Remote Terminal you carry) that holds the key.
            var sys = StorageWorldSystem.Instance;
            if (sys == null)
                return;

            System.Collections.Generic.List<System.Guid> diskIds = null;
            foreach (Item inv in player.inventory)
            {
                if (inv.IsAir || inv.ModItem is not RemoteTerminal remote)
                    continue;
                TerminalEntity terminal = remote.FindBoundTerminal();
                if (terminal == null)
                    continue;

                var ids = StorageNetwork.GetAllConnectedDiskIds(terminal.Position);
                if (ids != null && ids.Count > 0 && sys.CountItem(ids, requiredKey) > 0)
                {
                    diskIds = ids;
                    break;
                }
            }
            if (diskIds == null)
                return;

            // Unlock must target the chest's top-left tile or its art breaks.
            int left = x - (tile.TileFrameX % 36 / 18);
            int top = y - (tile.TileFrameY % 36 / 18);
            if (!Chest.Unlock(left, top))
                return;

            if (IsKeyConsumed(requiredKey))
                sys.ExtractItem(diskIds, requiredKey, 1);

            if (RequisitionClientConfig.Instance?.EnableChestUnlockMessages == true)
                Main.NewText($"Unlocked with {Lang.GetItemNameValue(requiredKey)} from storage.",
                    new Microsoft.Xna.Framework.Color(150, 200, 255));
        }

        private static int GetRequiredKey(Tile tile, int tileType)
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
