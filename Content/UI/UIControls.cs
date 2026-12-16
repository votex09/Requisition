using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;

namespace TerraStorage.Content.UI
{
    // Shared immediate-mode form controls (checkbox, stepper, buttons, word-wrap) used by the
    // Extras and Crafting panels so toggles and fields look identical everywhere.
    //
    // Theming: every box is drawn with Utils.DrawInvBG (the inventory-slot texture), which UI
    // texture packs replace, so the controls pick up an active pack's slot art instead of a
    // hardcoded rectangle. State is shown by tint + a crisp checkmark drawn from the vanilla
    // MagicPixel. Text uses DrawBorderString (the vanilla font). This keeps the controls as
    // vanilla-facing as the rest of the Terminal UI.
    internal static class UIControls
    {
        // Tints modulate the slot texture (so a pack's slot shape still shows through).
        public static readonly Color BoxOff = new Color(63, 82, 151) * 0.55f;
        public static readonly Color BoxOn = new Color(70, 130, 60) * 0.95f;
        public static readonly Color BoxHover = new Color(90, 115, 205) * 0.95f;
        public static readonly Color BtnNormal = new Color(63, 82, 151) * 0.85f;
        public static readonly Color BtnHover = new Color(90, 115, 205) * 0.95f;

        // The vanilla font's line box has extra space below the baseline, so a string centred by
        // its measured height still sits a touch high against a box; nudge down by a fraction of
        // the line height (scales with font size). A checkbox label aligning to a small circle
        // wants more than text centred in a tall button/symbol cell, so they use different values.
        public const float LabelNudgeFrac = 0.3f;   // checkbox label vs its circle
        public const float ButtonNudgeFrac = 0.16f; // text in buttons, tabs, +/- cells, the number

        // Draws text horizontally left-aligned at x, vertically centred on centerY (nudged down).
        public static void CenteredText(SpriteBatch sb, float x, float centerY, string text, Color color, float scale)
        {
            var ts = FontAssets.MouseText.Value.MeasureString(text) * scale;
            Utils.DrawBorderString(sb, text, new Vector2(x, centerY - ts.Y / 2f + ts.Y * LabelNudgeFrac), color, scale);
        }

        // Draws just a checkbox box centred vertically on <paramref name="centerY"/>. Returns the
        // box rect (for hit-testing). State is shown by tint (green = on) so it stays themable and
        // geometry-safe - no rotated primitives.
        public static Rectangle CheckboxBox(SpriteBatch sb, float x, float centerY, float size, bool on, bool hover = false)
        {
            var r = new Rectangle((int)x, (int)(centerY - size / 2f), (int)size, (int)size);
            Utils.DrawInvBG(sb, r, hover ? BoxHover : on ? BoxOn : BoxOff);
            return r;
        }

        // Draws a checkbox + label centred on <paramref name="centerY"/>; returns the clickable
        // rect (natural width). The label is centred on the same line as the box.
        public static Rectangle Checkbox(SpriteBatch sb, float x, float centerY, string label, bool on, float scale = 0.7f)
        {
            const float box = 16f, pad = 6f;
            var ts = FontAssets.MouseText.Value.MeasureString(label) * scale;
            float rowH = MathHelper.Max(box, ts.Y);
            var hit = new Rectangle((int)x, (int)(centerY - rowH / 2f), (int)(box + pad + ts.X), (int)rowH);

            bool hover = hit.Contains(Main.MouseScreen.ToPoint());
            CheckboxBox(sb, x, centerY, box, on, hover);
            CenteredText(sb, x + box + pad, centerY, label, on ? Color.White : Color.LightGray, scale);

            if (hover)
                Main.LocalPlayer.mouseInterface = true;
            return hit;
        }

        // Small square button (stepper cells), drawn from the slot texture so it themes.
        public static void SquareButton(SpriteBatch sb, Rectangle rect, string label, float scale = 0.9f)
        {
            bool hover = rect.Contains(Main.MouseScreen.ToPoint());
            Utils.DrawInvBG(sb, rect, hover ? BtnHover : BtnNormal);
            var size = FontAssets.MouseText.Value.MeasureString(label) * scale;
            Utils.DrawBorderString(sb, label,
                new Vector2(rect.X + (rect.Width - size.X) / 2f,
                            rect.Y + (rect.Height - size.Y) / 2f + size.Y * ButtonNudgeFrac),
                Color.White, scale);
            if (hover)
                Main.LocalPlayer.mouseInterface = true;
        }

        // Wide action button in the mod's rounded style (matches the Disks panel's buttons).
        public static void ActionButton(SpriteBatch sb, Rectangle rect, string label, float scale = 0.8f)
        {
            bool hover = rect.Contains(Main.MouseScreen.ToPoint());
            Utils.DrawInvBG(sb, rect, hover ? BtnHover : BtnNormal);
            var size = FontAssets.MouseText.Value.MeasureString(label) * scale;
            Utils.DrawBorderString(sb, label,
                new Vector2(rect.X + (rect.Width - size.X) / 2f,
                            rect.Y + (rect.Height - size.Y) / 2f + size.Y * ButtonNudgeFrac),
                Color.White, scale);
            if (hover)
                Main.LocalPlayer.mouseInterface = true;
        }

        // Greedy word-wrap to fit a paragraph inside maxWidth pixels at the given font scale.
        public static IEnumerable<string> Wrap(string text, float maxWidth, float scale)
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
