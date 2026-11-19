using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.UI;
using TerraStorage.Content.UI.Elements;

namespace TerraStorage.Content.UI.Extras
{
    // The Terminal's "Extras" tab content: sells duplicate unstackable equipment held in the
    // connected storage network. Feature contributed by FallenStar (github.com/FallenStar08),
    // merged from the standalone Requisition Extras addon with permission.
    public sealed class ExtrasPanel : UIElement
    {
        private readonly Func<IReadOnlyList<Guid>> _getDiskIds;
        private readonly Action _refresh;

        private SellMode _mode = SellMode.KeepBestPrefix;
        private UIText _report;
        private TSButton _sellButton;

        public ExtrasPanel(Func<IReadOnlyList<Guid>> getDiskIds, Action refresh)
        {
            _getDiskIds = getDiskIds;
            _refresh = refresh;
        }

        public override void OnInitialize()
        {
            var title = new UIText("Sell Duplicate Equipment", 1f);
            title.Left.Set(0f, 0f);
            title.Top.Set(0f, 0f);
            Append(title);

            var help = new UIText(
                "Sells spare copies of unstackable gear kept in the network. Items that are their "
                + "own thing - favourited, or carrying unique data such as a Weapon Perks roll - are "
                + "never sold. Coins drop near you.",
                0.7f, true);
            help.Left.Set(0f, 0f);
            help.Top.Set(26f, 0f);
            help.Width.Set(-10f, 1f);
            Append(help);

            AddModeButton("Keep best prefix", SellMode.KeepBestPrefix, 0);
            AddModeButton("Keep first found", SellMode.KeepFirstFound, 1);
            AddModeButton("Exact matches only", SellMode.ExactMatchesOnly, 2);

            _sellButton = new TSButton("Sell Duplicates");
            _sellButton.Width.Set(160f, 0f);
            _sellButton.Height.Set(30f, 0f);
            _sellButton.Left.Set(0f, 0f);
            _sellButton.Top.Set(96f, 0f);
            _sellButton.OnLeftClick += OnSell;
            Append(_sellButton);

            _report = new UIText("", 0.75f, true);
            _report.Left.Set(0f, 0f);
            _report.Top.Set(136f, 0f);
            _report.Width.Set(-10f, 1f);
            Append(_report);
        }

        private void AddModeButton(string label, SellMode mode, int index)
        {
            var btn = new TSButton(label, 0.7f);
            btn.Width.Set(150f, 0f);
            btn.Height.Set(26f, 0f);
            btn.Left.Set(index * 158f, 0f);
            btn.Top.Set(64f, 0f);
            btn.OnLeftClick += (evt, el) =>
            {
                _mode = mode;
                SoundEngine.PlaySound(SoundID.MenuTick);
                _report?.SetText("Mode: " + label);
            };
            Append(btn);
        }

        private void OnSell(UIMouseEvent evt, UIElement el)
        {
            var report = DuplicateSellService.Execute(_getDiskIds(), _mode);

            if (report.BlockedMultiplayer)
            {
                _report?.SetText("Sell Duplicates is single-player only.");
                return;
            }
            if (report.ItemsSold == 0)
            {
                _report?.SetText("No duplicate equipment found.");
                return;
            }

            _refresh?.Invoke();
            _report?.SetText($"Sold {report.ItemsSold} item(s) for "
                + DuplicateSellService.FormatCoins(report.EarnedCopper) + ".");
        }

        protected override void DrawSelf(SpriteBatch spriteBatch)
        {
            var dims = GetDimensions().ToRectangle();
            Utils.DrawInvBG(spriteBatch, dims, new Color(20, 20, 35) * 0.35f);
            base.DrawSelf(spriteBatch);
        }
    }
}
