using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraStorage.Systems;

namespace TerraStorage.Content.Items
{
    // Companion to StorageOverflowPlayer: reports virtual inventory space while overflow storage
    // is active, and pulls items toward the player when their real inventory is full so the
    // pickup hook can route them into storage. Part of the Smart Overflow feature contributed by
    // FallenStar (github.com/FallenStar08) and merged from the standalone Requisition Extras addon.
    public class StorageOverflowGlobalItem : GlobalItem
    {
        // Claim virtual space only when the network can actually take the item. Returning true while
        // the network is full tricks vanilla into grabbing an item that OnPickup then cannot store,
        // leaving it stuck in the suction loop at the player's feet.
        public override bool ItemSpace(Item item, Player player)
            => player.GetModPlayer<StorageOverflowPlayer>().CanAccept(item)
                || base.ItemSpace(item, player);

        public override bool GrabStyle(Item item, Player player)
        {
            if (player.whoAmI != Main.myPlayer)
                return false;
            // Only suction when the network can take the item; otherwise it would hover at the feet
            // forever (inventory full, network full, nothing can be picked up).
            if (!player.GetModPlayer<StorageOverflowPlayer>().CanAccept(item))
                return false;
            if (HasRoomForItem(player, item))
                return false;

            Vector2 toPlayer = player.Center - item.Center;
            float range = player.GetItemGrabRange(item);
            if (toPlayer.LengthSquared() > range * range)
                return false;

            toPlayer.Normalize();
            item.velocity = toPlayer * (12f + player.moveSpeed);
            return true;
        }

        private static bool HasRoomForItem(Player player, Item item)
        {
            for (int i = 0; i < 50; i++)
            {
                Item slot = player.inventory[i];
                if (slot.IsAir)
                    return true;
                if (slot.type == item.type && slot.stack < slot.maxStack)
                    return true;
            }
            return false;
        }
    }
}
