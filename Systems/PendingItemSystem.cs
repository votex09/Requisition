using Terraria.ModLoader;

namespace TerraStorage.Systems
{
    // Retries client-side items that could not be placed when a server result arrived (cursor and
    // inventory both occupied). Keeping them queued instead of dropping them is what makes an
    // occupied cursor unable to destroy a withdrawn or returned item.
    public class PendingItemSystem : ModSystem
    {
        public override void PostUpdateEverything()
        {
            NetworkHandler.DeliverPendingClientItems();
        }

        public override void OnWorldUnload()
        {
            NetworkHandler.ClearPendingClientItems();
        }
    }
}
