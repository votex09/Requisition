using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;
using TerraStorage.Content.UI;

namespace TerraStorage.Content.UI.Elements
{
    // A drop-down mod selector for the Terminal's Storage and Crafting tabs. The closed control
    // is a compact button beside the search bar showing the active mod filter ("All Mods" by
    // default); clicking it opens a scrollable list of every loaded mod plus vanilla Terraria.
    // The list floats above the rest of the Terminal while open and closes on selection, the
    // button, Escape, or a click outside (handled by the Terminal's input overlay).
    public class UIModSelector : UIElement
    {
        public const float ButtonHeight = 30f;
        private const float ListGap = 4f;
        private const float ListPadding = 4f;
        private const float RowHeight = 24f;
        private const float ScrollbarWidth = 10f;
        private const int MaxVisibleRows = 8;
        private const int ScrollThumbMinHeight = 16;

        private readonly struct ModOption
        {
            public readonly string Key;
            public readonly string DisplayName;

            public ModOption(string key, string displayName)
            {
                Key = key;
                DisplayName = displayName;
            }
        }

        private readonly List<ModOption> _options = new();
        private bool _optionsLoaded;
        private int _selectedIndex;
        private bool _open;
        private int _scrollOffset;
        private bool _draggingScrollbar;
        private bool _prevMouseLeft;

        public string SelectedModKey => _options.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _options.Count
            ? _options[_selectedIndex].Key
            : "";

        public bool IsOpen => _open;

        // Fired when the active mod filter changes. Empty key means "All Mods".
        public event Action<string> OnSelectionChanged;

        // Fired when the list opens/closes, used by TerminalUIState to install/remove its
        // full-panel click-catcher overlay so an outside click closes the list instead of
        // activating whatever sits beneath it.
        public event Action<bool> OnOpenChanged;

        private void EnsureOptions()
        {
            if (_optionsLoaded)
                return;
            _optionsLoaded = true;

            _options.Clear();
            _options.Add(new ModOption("", Language.GetTextValue("Mods.TerraStorage.UI.ModSelector.AllMods")));
            _options.Add(new ModOption("Terraria", Language.GetTextValue("Mods.TerraStorage.UI.ModSelector.Vanilla")));

            var mods = new List<ModOption>();
            foreach (Mod mod in ModLoader.Mods)
            {
                if (mod == null || string.IsNullOrEmpty(mod.Name)
                    || mod.Name.Equals("ModLoader", StringComparison.OrdinalIgnoreCase)
                    || mod.Name.Equals("Terraria", StringComparison.OrdinalIgnoreCase))
                    continue;

                string displayName = mod.DisplayNameClean;
                if (string.IsNullOrEmpty(displayName))
                    displayName = mod.Name;
                mods.Add(new ModOption(mod.Name, displayName));
            }

            mods.Sort((a, b) =>
            {
                int cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            });
            _options.AddRange(mods);
        }

        private int VisibleRows
        {
            get
            {
                int count = _options.Count;
                if (count < 2)
                    count = 2;
                return Math.Min(MaxVisibleRows, count);
            }
        }

        private int MaxScroll => Math.Max(0, _options.Count - VisibleRows);

        private Rectangle GetButtonRect(CalculatedStyle dims)
            => new Rectangle((int)dims.X, (int)dims.Y, (int)dims.Width, (int)ButtonHeight);

        private Rectangle GetListRect(CalculatedStyle dims)
        {
            int visibleRows = Math.Min(MaxVisibleRows, Math.Max(1, _options.Count));
            return new Rectangle(
                (int)dims.X,
                (int)(dims.Y + ButtonHeight + ListGap),
                (int)dims.Width,
                (int)(visibleRows * RowHeight + ListPadding * 2f));
        }

        private Rectangle GetScrollTrack(Rectangle listRect)
            => new Rectangle(listRect.Right - (int)ScrollbarWidth - 3, listRect.Y + (int)ListPadding,
                (int)ScrollbarWidth, listRect.Height - (int)(ListPadding * 2f));

        private Rectangle GetScrollThumb(Rectangle listRect)
        {
            Rectangle track = GetScrollTrack(listRect);
            int total = _options.Count;
            if (total <= VisibleRows)
                return Rectangle.Empty;

            float thumbHeight = Math.Max(ScrollThumbMinHeight,
                track.Height * (VisibleRows / (float)total));
            float travel = Math.Max(0f, track.Height - thumbHeight);
            float ratio = MaxScroll > 0 ? _scrollOffset / (float)MaxScroll : 0f;
            return new Rectangle(track.X, (int)(track.Y + travel * ratio), track.Width, (int)thumbHeight);
        }

        public void OpenList()
        {
            EnsureOptions();
            if (_open)
                return;

            _open = true;
            _draggingScrollbar = false;
            _scrollOffset = Math.Clamp(_selectedIndex, 0, MaxScroll);
            int visibleRows = Math.Min(MaxVisibleRows, Math.Max(1, _options.Count));
            Height.Set(ButtonHeight + ListGap + visibleRows * RowHeight + ListPadding * 2f, 0f);
            Recalculate();
            OnOpenChanged?.Invoke(true);
        }

        public void CloseList()
        {
            if (!_open)
                return;

            _open = false;
            _draggingScrollbar = false;
            Height.Set(ButtonHeight, 0f);
            Recalculate();
            OnOpenChanged?.Invoke(false);
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if (UIClickBlocker.IsConsumed)
                return;

            Point p = evt.MousePosition.ToPoint();
            CalculatedStyle dims = GetDimensions();
            Rectangle buttonRect = GetButtonRect(dims);

            if (buttonRect.Contains(p))
            {
                if (_open)
                    CloseList();
                else
                    OpenList();
                SoundEngine.PlaySound(SoundID.MenuTick);
                UIClickBlocker.Consume();
                return;
            }

            if (!_open)
                return;

            Rectangle listRect = GetListRect(dims);
            if (!listRect.Contains(p))
            {
                CloseList();
                UIClickBlocker.Consume();
                return;
            }

            Rectangle track = GetScrollTrack(listRect);
            if (_options.Count > VisibleRows && track.Contains(p))
            {
                _draggingScrollbar = true;
                UpdateScrollFromMouse(p.Y, listRect);
                UIClickBlocker.MarkGesture();
                UIClickBlocker.Consume();
                return;
            }

            int rowsTop = listRect.Y + (int)ListPadding;
            int row = (int)((p.Y - rowsTop) / RowHeight);
            int optionIndex = _scrollOffset + row;
            if (p.Y >= rowsTop && optionIndex >= 0 && optionIndex < _options.Count)
            {
                SelectIndex(optionIndex);
                CloseList();
            }
            UIClickBlocker.Consume();
        }

        public override void RightClick(UIMouseEvent evt)
        {
            base.RightClick(evt);
            if (!_open || UIClickBlocker.IsConsumed)
                return;

            if (ContainsPoint(evt.MousePosition))
            {
                CloseList();
                UIClickBlocker.Consume();
            }
        }

        public override void ScrollWheel(UIScrollWheelEvent evt)
        {
            base.ScrollWheel(evt);
            if (!_open)
                return;

            Rectangle listRect = GetListRect(GetDimensions());
            if (Main.MouseScreen.Y < listRect.Y)
                return;

            _scrollOffset = Math.Clamp(_scrollOffset - evt.ScrollWheelValue / 120, 0, MaxScroll);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            bool realLeft = UIClickBlocker.RealMouseLeft;
            bool leftPressed = realLeft && !_prevMouseLeft;
            _prevMouseLeft = realLeft;

            if (_open && _draggingScrollbar)
            {
                UIClickBlocker.MarkGesture();
                Main.LocalPlayer.mouseInterface = true;
                if (!realLeft)
                    _draggingScrollbar = false;
                else
                    UpdateScrollFromMouse(Main.MouseScreen.Y, GetListRect(GetDimensions()));
            }

            if (_open && leftPressed && !ContainsPoint(Main.MouseScreen))
                CloseList();

            if (_open && Main.keyState.IsKeyDown(Keys.Escape))
                CloseList();
        }

        private void SelectIndex(int index)
        {
            if (index == _selectedIndex)
                return;
            _selectedIndex = index;
            SoundEngine.PlaySound(SoundID.MenuTick);
            OnSelectionChanged?.Invoke(SelectedModKey);
        }

        private void UpdateScrollFromMouse(float mouseY, Rectangle listRect)
        {
            if (_options.Count <= VisibleRows)
                return;

            Rectangle track = GetScrollTrack(listRect);
            Rectangle thumb = GetScrollThumb(listRect);
            float travel = Math.Max(1f, track.Height - thumb.Height);
            float ratio = Math.Clamp((mouseY - track.Y - thumb.Height / 2f) / travel, 0f, 1f);
            _scrollOffset = (int)Math.Round(ratio * MaxScroll);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            EnsureOptions();

            CalculatedStyle dims = GetDimensions();
            Point mouse = Main.MouseScreen.ToPoint();
            Rectangle buttonRect = GetButtonRect(dims);
            bool buttonHover = buttonRect.Contains(mouse);

            bool filterActive = !string.IsNullOrEmpty(SelectedModKey);
            Color buttonBg = _open || buttonHover
                ? new Color(90, 115, 205) * 0.95f
                : new Color(63, 82, 151) * 0.85f;
            Utils.DrawInvBG(sb, buttonRect, buttonBg);

            if (filterActive)
                UIDrawHelpers.DrawSolidRect(sb,
                    new Rectangle(buttonRect.X + 4, buttonRect.Y + 5, 2, buttonRect.Height - 10),
                    new Color(60, 200, 200));

            string label = _options.Count > 0 && _selectedIndex < _options.Count
                ? _options[_selectedIndex].DisplayName
                : "";
            const float textScale = 0.72f;
            const float arrowSpace = 18f;
            float labelLeft = buttonRect.X + (filterActive ? 11f : 8f);
            label = FitText(label, buttonRect.Right - arrowSpace - labelLeft, textScale);
            var textSize = FontAssets.MouseText.Value.MeasureString(label) * textScale;
            Utils.DrawBorderString(sb, label,
                new Vector2(labelLeft,
                    buttonRect.Y + (buttonRect.Height - textSize.Y) / 2f + textSize.Y * UIControls.ButtonNudgeFrac),
                Color.White, textScale);

            DrawChevron(sb, buttonRect.Right - 15, buttonRect.Y + buttonRect.Height / 2, !_open);

            if (buttonHover)
            {
                Main.LocalPlayer.mouseInterface = true;
                Main.hoverItemName = Language.GetTextValue("Mods.TerraStorage.UI.ModSelector.ButtonTooltip")
                    + (filterActive ? "\n" + label : "");
            }

            if (!_open)
                return;

            Rectangle listRect = GetListRect(dims);
            UIDrawHelpers.DrawUnderlay(sb, listRect);
            Utils.DrawInvBG(sb, listRect, new Color(28, 36, 70) * 0.98f);

            int visibleRows = Math.Min(MaxVisibleRows, _options.Count);
            bool needsScroll = _options.Count > visibleRows;
            int rowsTop = listRect.Y + (int)ListPadding;
            float rowTextWidth = listRect.Width - 18f - (needsScroll ? ScrollbarWidth + 3f : 0f);
            for (int row = 0; row < visibleRows; row++)
            {
                int optionIndex = _scrollOffset + row;
                if (optionIndex >= _options.Count)
                    break;

                var rowRect = new Rectangle(listRect.X + 3, rowsTop + (int)(row * RowHeight),
                    listRect.Width - 6, (int)RowHeight - 2);
                bool selected = optionIndex == _selectedIndex;
                bool hover = rowRect.Contains(mouse);
                if (selected)
                    UIDrawHelpers.DrawSolidRect(sb, rowRect, new Color(73, 94, 171) * 0.95f);
                else if (hover)
                    UIDrawHelpers.DrawSolidRect(sb, rowRect, new Color(90, 115, 205) * 0.75f);

                string rowLabel = FitText(_options[optionIndex].DisplayName, rowTextWidth, 0.7f);
                float rowTextH = FontAssets.MouseText.Value.MeasureString(rowLabel).Y * 0.7f;
                Utils.DrawBorderString(sb, rowLabel,
                    new Vector2(rowRect.X + 6f,
                        rowRect.Y + (rowRect.Height - rowTextH) / 2f + rowTextH * UIControls.ButtonNudgeFrac),
                    selected ? Color.White : new Color(232, 236, 246), 0.7f);

                if (hover)
                {
                    Main.LocalPlayer.mouseInterface = true;
                    Main.hoverItemName = _options[optionIndex].DisplayName;
                }
            }

            if (needsScroll)
            {
                Rectangle track = GetScrollTrack(listRect);
                UIDrawHelpers.DrawSolidRect(sb, track, new Color(18, 24, 48));
                Rectangle thumb = GetScrollThumb(listRect);
                Color thumbColor = thumb.Contains(mouse) || _draggingScrollbar
                    ? new Color(140, 160, 220)
                    : new Color(100, 120, 180);
                UIDrawHelpers.DrawSolidRect(sb, thumb, thumbColor);
            }
        }

        // Draws a small crisp triangle instead of relying on a font glyph, which rendered oversized
        // and off-centre at this size. Points down when closed, up when the list is open.
        private static void DrawChevron(SpriteBatch sb, int centerX, int centerY, bool pointsDown)
        {
            for (int row = 0; row < 4; row++)
            {
                int halfWidth = pointsDown ? 4 - row : row + 1;
                UIDrawHelpers.DrawSolidRect(sb,
                    new Rectangle(centerX - halfWidth, centerY - 4 + row * 2, halfWidth * 2 + 1, 2),
                    Color.White);
            }
        }

        private static string FitText(string text, float maxWidth, float scale)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var font = FontAssets.MouseText.Value;
            if (font.MeasureString(text).X * scale <= maxWidth)
                return text;

            const string ellipsis = "...";
            int low = 0;
            int high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                string candidate = text.Substring(0, mid) + ellipsis;
                if (font.MeasureString(candidate).X * scale <= maxWidth)
                    low = mid;
                else
                    high = mid - 1;
            }
            return low > 0 ? text.Substring(0, low) + ellipsis : ellipsis;
        }
    }
}
