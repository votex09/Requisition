using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using TerraStorage.Content.Tiles;
using TerraStorage.Helpers;
using TerraStorage.Systems;

namespace TerraStorage.Content.Items
{
    // Live tooltip for the Remote Terminal: shows the bound Terminal's tile coordinates and the
    // current used/total capacity of its connected network, colour-coded by how full it is.
    // Feature contributed by FallenStar (github.com/FallenStar08), merged from the standalone
    // Requisition Extras addon with permission. Gated by EnableRemoteTooltips.
    public class RemoteTerminalTooltip : GlobalItem
    {
        public override bool AppliesToEntity(Item entity, bool lateInstantiation)
            => lateInstantiation && entity.ModItem is RemoteTerminal;

        public override void ModifyTooltips(Item item, List<TooltipLine> tooltips)
        {
            if (RequisitionClientConfig.Instance?.EnableRemoteTooltips != true)
                return;
            if (item.ModItem is not RemoteTerminal remote)
                return;

            if (!remote.IsBound)
            {
                Add(tooltips, "RemoteUnbound", "Not bound to a Terminal", new Color(255, 68, 68));
                return;
            }

            TerminalEntity terminal = remote.FindBoundTerminal();
            if (terminal == null)
            {
                Add(tooltips, "RemoteMissing", "Bound Terminal not found", new Color(255, 150, 60));
                return;
            }

            Add(tooltips, "RemotePos",
                $"Bound: ({terminal.Position.X}, {terminal.Position.Y})", new Color(170, 170, 170));

            var diskIds = StorageNetwork.GetAllConnectedDiskIds(terminal.Position);
            if (diskIds == null || diskIds.Count == 0)
                return;

            var sys = StorageWorldSystem.Instance;
            if (sys == null)
                return;

            long used = 0, total = 0;
            foreach (var id in diskIds)
            {
                var disk = sys.GetDiskData(id);
                if (disk != null)
                {
                    used += disk.UsedStacks;
                    total += disk.MaxStacks;
                }
            }

            var color = new Color(102, 255, 102); // green
            float fill = total > 0 ? used / (float)total : 0f;
            if (fill >= 0.9f) color = new Color(255, 68, 68);       // near full: red
            else if (fill >= 0.75f) color = new Color(255, 255, 102); // filling: yellow

            Add(tooltips, "RemoteCapacity", $"Capacity: {used:N0} / {total:N0}", color);
        }

        private void Add(List<TooltipLine> tooltips, string name, string text, Color color)
            => tooltips.Add(new TooltipLine(Mod, name, text) { OverrideColor = color });
    }
}
