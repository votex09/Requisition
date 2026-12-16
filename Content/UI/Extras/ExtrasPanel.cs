using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using TerraStorage.Systems;

namespace TerraStorage.Content.UI.Extras
{
    // The Terminal's "Extras" tab: sells duplicate unstackable equipment held in the connected
    // storage network. Uses the shared UIControls (square checkbox, stepper, action button) so it
    // matches the Crafting tab and the rest of the Terminal UI.
    // Feature contributed by FallenStar (github.com/FallenStar08), merged from the standalone
    // Requisition Extras addon. In multiplayer the server performs the sale and pays the coins;
    // this panel only sends the chosen options and displays the server's report.
    public sealed class ExtrasPanel : UIElement
    {
        private readonly Func<IReadOnlyList<Guid>> _getDiskIds;
        private readonly Func<int> _getTerminalId;
        private readonly Action _refresh;

        private readonly SellOptions _options = new();
        private string _report = "";
        private int _lastServerResultVersion;

        private static readonly SellMode[] Modes =
        {
            SellMode.KeepBestPrefix, SellMode.KeepFirstFound, SellMode.ExactMatchesOnly,
        };

        private static readonly EquipmentCategory[] Cats =
        {
            EquipmentCategory.Weapons, EquipmentCategory.Armor,
            EquipmentCategory.Accessories, EquipmentCategory.Other,
        };

        private readonly Rectangle[] _modeRects = new Rectangle[3];
        private readonly Rectangle[] _catRects = new Rectangle[4];
        private Rectangle _decRect, _incRect, _numRect, _sellRect;

        public ExtrasPanel(Func<IReadOnlyList<Guid>> getDiskIds, Func<int> getTerminalId, Action refresh)
        {
            _getDiskIds = getDiskIds;
            _getTerminalId = getTerminalId;
            _refresh = refresh;
            _lastServerResultVersion = DuplicateSellService.ServerResultVersion;
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            int version = DuplicateSellService.ServerResultVersion;
            if (version == _lastServerResultVersion)
                return;
            _lastServerResultVersion = version;

            if (!DuplicateSellService.LastServerSuccess)
            {
                _report = "Sell Duplicates was refused.";
                return;
            }

            int sold = DuplicateSellService.LastServerItemsSold;
            if (sold == 0)
                _report = "No duplicate equipment found in the included categories.";
            else
            {
                _refresh?.Invoke();
                _report = $"Sold {sold} item(s) for "
                    + DuplicateSellService.FormatCoins(DuplicateSellService.LastServerEarnedCopper) + ".";
            }
            SoundEngine.PlaySound(SoundID.Grab);
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            Point p = evt.MousePosition.ToPoint();

            for (int i = 0; i < 3; i++)
                if (_modeRects[i].Contains(p))
                {
                    _options.Mode = Modes[i];
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    return;
                }

            if (_decRect.Contains(p)) { SetKeep(_options.KeepCount - 1); return; }
            if (_incRect.Contains(p)) { SetKeep(_options.KeepCount + 1); return; }

            for (int i = 0; i < 4; i++)
                if (_catRects[i].Contains(p))
                {
                    if (!_options.Included.Remove(Cats[i]))
                        _options.Included.Add(Cats[i]);
                    SoundEngine.PlaySound(SoundID.MenuTick);
                    return;
                }

            if (_sellRect.Contains(p))
                DoSell();
        }

        private void SetKeep(int value)
        {
            _options.KeepCount = Math.Clamp(value, 1, 99);
            SoundEngine.PlaySound(SoundID.MenuTick);
        }

        private void DoSell()
        {
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                var mod = ModLoader.GetMod("TerraStorage");
                NetworkHandler.SendSellDuplicatesRequest(mod, _getTerminalId?.Invoke() ?? -1,
                    _options, StoragePlayerSystem.Local?.FavoritedItems);
                _report = "Selling duplicates...";
                return;
            }

            var report = DuplicateSellService.Execute(_getDiskIds(), _options);

            if (report.BlockedMultiplayer)
                _report = "Sell Duplicates requires the server.";
            else if (report.ItemsSold == 0)
                _report = "No duplicate equipment found in the included categories.";
            else
            {
                _refresh?.Invoke();
                _report = $"Sold {report.ItemsSold} item(s) for "
                    + DuplicateSellService.FormatCoins(report.EarnedCopper) + ".";
            }
            SoundEngine.PlaySound(SoundID.Grab);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            var d = GetInnerDimensions();
            float x = d.X, y = d.Y + 6f, w = d.Width;

            Utils.DrawBorderString(sb, "Sell Duplicate Equipment", new Vector2(x, y), Color.White, 0.9f);
            y += 20f;

            foreach (string line in UIControls.Wrap(
                "Sells spare unstackable gear in the network. Favourited and unique items are never sold.",
                Math.Min(w - 8f, 700f), 0.7f))
            {
                Utils.DrawBorderString(sb, line, new Vector2(x, y), Color.LightGray, 0.7f);
                y += 14f;
            }
            y += 6f;
            UIDrawHelpers.DrawSolidRect(sb, new Rectangle((int)x, (int)y, (int)(w - 8f), 1), new Color(60, 80, 140));
            y += 14f;

            // Mode (radio: one active at a time).
            Utils.DrawBorderString(sb, "Mode", new Vector2(x, y), Color.White, 0.75f);
            y += 16f;
            float rowCenter = y + 11f;
            float cx = x;
            for (int i = 0; i < 3; i++)
            {
                _modeRects[i] = UIControls.Checkbox(sb, cx, rowCenter, ModeLabel(Modes[i]), _options.Mode == Modes[i]);
                if (_modeRects[i].Contains(Main.MouseScreen.ToPoint()))
                    Main.instance.MouseText(ModeTooltip(Modes[i]));
                cx += _modeRects[i].Width + 24f;
            }
            y += 26f + 8f;

            // Copies to keep stepper (label, box and number share one centre-line).
            float stepCenter = y + 12f;
            UIControls.CenteredText(sb, x, stepCenter, "Copies to keep", Color.White, 0.75f);
            float sx = x + 118f;
            _decRect = new Rectangle((int)sx, (int)(stepCenter - 12f), 26, 24);
            _numRect = new Rectangle((int)(sx + 28f), (int)(stepCenter - 12f), 44, 24);
            _incRect = new Rectangle((int)(sx + 74f), (int)(stepCenter - 12f), 26, 24);
            UIControls.SquareButton(sb, _decRect, "-");
            UIControls.SquareButton(sb, _incRect, "+");
            Utils.DrawInvBG(sb, _numRect, UIControls.BoxOff);
            string keep = _options.KeepCount.ToString();
            var ks = FontAssets.MouseText.Value.MeasureString(keep) * 0.9f;
            Utils.DrawBorderString(sb, keep,
                new Vector2(_numRect.X + (_numRect.Width - ks.X) / 2f, stepCenter - ks.Y / 2f + ks.Y * UIControls.ButtonNudgeFrac), Color.White, 0.9f);
            if (_numRect.Contains(Main.MouseScreen.ToPoint()))
            {
                Main.instance.MouseText("Copies of each item to keep.\nExtra copies are sold.");
                Main.LocalPlayer.mouseInterface = true;
            }
            y += 24f + 14f;

            // Include categories.
            Utils.DrawBorderString(sb, "Include", new Vector2(x, y), Color.White, 0.75f);
            y += 16f;
            rowCenter = y + 11f;
            cx = x;
            for (int i = 0; i < 4; i++)
            {
                _catRects[i] = UIControls.Checkbox(sb, cx, rowCenter, CatLabel(Cats[i]), _options.Included.Contains(Cats[i]));
                cx += _catRects[i].Width + 24f;
            }
            y += 26f + 16f;

            // Sell action button.
            var sellSize = FontAssets.MouseText.Value.MeasureString("Sell Duplicates") * 0.8f;
            _sellRect = new Rectangle((int)x, (int)y, (int)(sellSize.X + 44f), 30);
            UIControls.ActionButton(sb, _sellRect, "Sell Duplicates");
            y += 30f + 14f;

            // Report.
            if (!string.IsNullOrEmpty(_report))
                foreach (string line in UIControls.Wrap(_report, Math.Min(w - 8f, 700f), 0.7f))
                {
                    Utils.DrawBorderString(sb, line, new Vector2(x, y), Color.Gold, 0.7f);
                    y += 14f;
                }
        }

        private static string ModeLabel(SellMode mode) => mode switch
        {
            SellMode.KeepBestPrefix => "Keep best prefix",
            SellMode.KeepFirstFound => "Keep first found",
            _ => "Exact matches only",
        };

        private static string ModeTooltip(SellMode mode) => mode switch
        {
            SellMode.KeepBestPrefix => "Keeps the highest-value copies of each item\nand sells the rest.",
            SellMode.KeepFirstFound => "Keeps the first copies found and sells the rest,\nignoring prefixes.",
            _ => "Only sells copies that exactly match a kept copy\n(same item and prefix).",
        };

        private static string CatLabel(EquipmentCategory c) => c switch
        {
            EquipmentCategory.Weapons => "Weapons",
            EquipmentCategory.Armor => "Armor",
            EquipmentCategory.Accessories => "Accessories",
            _ => "Other",
        };
    }
}
