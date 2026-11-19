using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.UI;

namespace TerraStorage.Content.UI.Extras
{
    // The Terminal's "Extras" tab: sells duplicate unstackable equipment held in the connected
    // storage network. Drawn in the same immediate-mode style as UIDiskPanel (DrawBorderString +
    // square checkboxes + DrawInvBG action button) so it matches the rest of the Terminal UI.
    // Feature contributed by FallenStar (github.com/FallenStar08), merged with permission.
    public sealed class ExtrasPanel : UIElement
    {
        private readonly Func<IReadOnlyList<Guid>> _getDiskIds;
        private readonly Action _refresh;

        private readonly SellOptions _options = new();
        private string _report = "";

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

        private static readonly Color BtnNormal = new Color(63, 82, 151) * 0.85f;
        private static readonly Color BtnHover = new Color(90, 115, 205) * 0.95f;
        private static readonly Color BtnDisabled = new Color(35, 35, 50) * 0.85f;
        private static readonly Color Border = new Color(130, 140, 180);
        private static readonly Color Check = new Color(120, 200, 120);

        public ExtrasPanel(Func<IReadOnlyList<Guid>> getDiskIds, Action refresh)
        {
            _getDiskIds = getDiskIds;
            _refresh = refresh;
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
            var report = DuplicateSellService.Execute(_getDiskIds(), _options);

            if (report.BlockedMultiplayer)
                _report = "Sell Duplicates is single-player only.";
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

            foreach (string line in Wrap(
                "Sells spare unstackable gear in the network. Favourited and unique items are never sold.",
                Math.Min(w - 8f, 700f), 0.7f))
            {
                Utils.DrawBorderString(sb, line, new Vector2(x, y), Color.LightGray, 0.7f);
                y += 14f;
            }
            y += 6f;
            UIDrawHelpers.DrawSolidRect(sb, new Rectangle((int)x, (int)y, (int)(w - 8f), 1), new Color(60, 80, 140));
            y += 12f;

            // Mode (radio: one active at a time).
            Utils.DrawBorderString(sb, "Mode", new Vector2(x, y), Color.White, 0.75f);
            y += 18f;
            float cx = x;
            for (int i = 0; i < 3; i++)
            {
                _modeRects[i] = DrawCheckOption(sb, cx, y, ModeLabel(Modes[i]), _options.Mode == Modes[i]);
                if (_modeRects[i].Contains(Main.MouseScreen.ToPoint()))
                    Main.instance.MouseText(ModeTooltip(Modes[i]));
                cx += _modeRects[i].Width + 24f;
            }
            y += 26f + 6f;

            // Copies to keep stepper.
            Utils.DrawBorderString(sb, "Copies to keep", new Vector2(x, y + 5f), Color.White, 0.75f);
            float sx = x + 118f;
            _decRect = new Rectangle((int)sx, (int)y, 26, 24);
            _numRect = new Rectangle((int)(sx + 28f), (int)y, 44, 24);
            _incRect = new Rectangle((int)(sx + 74f), (int)y, 26, 24);
            DrawSquareButton(sb, _decRect, "-");
            DrawSquareButton(sb, _incRect, "+");
            UIDrawHelpers.DrawSolidRect(sb, _numRect, BtnDisabled);
            UIDrawHelpers.DrawRectBorder(sb, _numRect, Border);
            string keep = _options.KeepCount.ToString();
            var ks = FontAssets.MouseText.Value.MeasureString(keep) * 0.9f;
            Utils.DrawBorderString(sb, keep,
                new Vector2(_numRect.X + (_numRect.Width - ks.X) / 2f, _numRect.Y + (_numRect.Height - ks.Y) / 2f),
                Color.White, 0.9f);
            if (_numRect.Contains(Main.MouseScreen.ToPoint()))
            {
                Main.instance.MouseText("Copies of each item to keep.\nExtra copies are sold.");
                Main.LocalPlayer.mouseInterface = true;
            }
            y += 24f + 12f;

            // Include categories.
            Utils.DrawBorderString(sb, "Include", new Vector2(x, y), Color.White, 0.75f);
            y += 18f;
            cx = x;
            for (int i = 0; i < 4; i++)
            {
                _catRects[i] = DrawCheckOption(sb, cx, y, CatLabel(Cats[i]), _options.Included.Contains(Cats[i]));
                cx += _catRects[i].Width + 24f;
            }
            y += 26f + 14f;

            // Sell action button (wide, matches the Disks panel's action buttons).
            var sellSize = FontAssets.MouseText.Value.MeasureString("Sell Duplicates") * 0.8f;
            _sellRect = new Rectangle((int)x, (int)y, (int)(sellSize.X + 44f), 30);
            DrawActionButton(sb, _sellRect, "Sell Duplicates");
            y += 30f + 12f;

            // Report.
            if (!string.IsNullOrEmpty(_report))
                foreach (string line in Wrap(_report, Math.Min(w - 8f, 700f), 0.7f))
                {
                    Utils.DrawBorderString(sb, line, new Vector2(x, y), Color.Gold, 0.7f);
                    y += 14f;
                }
        }

        // Square checkbox + label; returns the clickable rect (natural width).
        private static Rectangle DrawCheckOption(SpriteBatch sb, float x, float y, string label, bool on)
        {
            const float box = 14f, rowH = 22f, pad = 6f;
            var ts = FontAssets.MouseText.Value.MeasureString(label) * 0.7f;
            var hit = new Rectangle((int)x, (int)y, (int)(box + pad + ts.X), (int)rowH);

            var br = new Rectangle((int)x, (int)(y + (rowH - box) / 2f), (int)box, (int)box);
            UIDrawHelpers.DrawSolidRect(sb, br, BtnDisabled);
            UIDrawHelpers.DrawRectBorder(sb, br, Border);
            if (on)
                UIDrawHelpers.DrawSolidRect(sb,
                    new Rectangle(br.X + 3, br.Y + 3, br.Width - 6, br.Height - 6), Check);

            Utils.DrawBorderString(sb, label,
                new Vector2(x + box + pad, y + (rowH - ts.Y) / 2f), on ? Color.White : Color.LightGray, 0.7f);

            if (hit.Contains(Main.MouseScreen.ToPoint()))
                Main.LocalPlayer.mouseInterface = true;
            return hit;
        }

        // Small square button for the stepper (square, not the rounded slot look).
        private static void DrawSquareButton(SpriteBatch sb, Rectangle rect, string label)
        {
            bool hover = rect.Contains(Main.MouseScreen.ToPoint());
            UIDrawHelpers.DrawSolidRect(sb, rect, hover ? BtnHover : BtnDisabled);
            UIDrawHelpers.DrawRectBorder(sb, rect, Border);
            var size = FontAssets.MouseText.Value.MeasureString(label) * 0.9f;
            Utils.DrawBorderString(sb, label,
                new Vector2(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f),
                Color.White, 0.9f);
            if (hover)
                Main.LocalPlayer.mouseInterface = true;
        }

        // Wide action button in the mod's rounded style (matches Disks' Upgrade/Defrag).
        private static void DrawActionButton(SpriteBatch sb, Rectangle rect, string label)
        {
            bool hover = rect.Contains(Main.MouseScreen.ToPoint());
            Utils.DrawInvBG(sb, rect, hover ? BtnHover : BtnNormal);
            var size = FontAssets.MouseText.Value.MeasureString(label) * 0.8f;
            Utils.DrawBorderString(sb, label,
                new Vector2(rect.X + (rect.Width - size.X) / 2f, rect.Y + (rect.Height - size.Y) / 2f),
                Color.White, 0.8f);
            if (hover)
                Main.LocalPlayer.mouseInterface = true;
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

        private static IEnumerable<string> Wrap(string text, float maxWidth, float scale)
        {
            var lines = new List<string>();
            string cur = "";
            foreach (string word in text.Split(' '))
            {
                string test = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && FontAssets.MouseText.Value.MeasureString(test).X * scale > maxWidth)
                {
                    lines.Add(cur);
                    cur = word;
                }
                else
                {
                    cur = test;
                }
            }
            if (cur.Length > 0)
                lines.Add(cur);
            return lines;
        }
    }
}
