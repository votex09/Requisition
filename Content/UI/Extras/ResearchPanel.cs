using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.Creative;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.UI;
using TerraStorage.Common;
using TerraStorage.Content.UI.Elements;

namespace TerraStorage.Content.UI.Extras
{
    // The Terminal's "Research" tab: lists every item the player has researched in Journey Mode and
    // spawns unlimited copies on click - the community-requested research-duplication disk, the same
    // idea as Magic Storage's research add-on. Only shown when ResearchRule.TabVisible holds (server
    // flag + Journey Mode + a research disk in the network + single-player).
    //
    // Immediate-mode like ExtrasPanel: DrawSelf lays out and paints the grid, LeftClick routes. The
    // list is built once per open (Rebuild) and re-filtered on search, never per frame.
    public sealed class ResearchPanel : UIElement
    {
        private readonly Func<bool> _hasResearchDisk;
        private readonly Func<bool> _freshPress;   // false on the click that opened the Terminal

        private readonly List<int> _all = new();     // every researched item type
        private readonly List<int> _shown = new();   // after the search filter

        private StorageSearchBar _search;
        private UIScrollbar _scrollbar;
        private string _query = "";

        private const float CellSize = 48f;
        private const float SearchHeight = 30f;
        private float _scrollPixels;
        private Rectangle _gridRect;
        private int _columns = 1;

        public ResearchPanel(Func<bool> hasResearchDisk, Func<bool> freshPress)
        {
            _hasResearchDisk = hasResearchDisk;
            _freshPress = freshPress;
        }

        public override void OnInitialize()
        {
            _search = new StorageSearchBar();
            _search.Width.Set(-24, 1f);
            _search.Height.Set(SearchHeight, 0f);
            _search.Left.Set(0, 0f);
            _search.Top.Set(0, 0f);
            _search.SetPlaceholder(Language.GetTextValue("Mods.TerraStorage.UI.Research.SearchHint"));
            _search.OnTextChanged += t => { _query = t ?? ""; ApplyFilter(); };
            Append(_search);

            _scrollbar = new UIScrollbar();
            _scrollbar.Height.Set(0, 1f);
            _scrollbar.Top.Set(SearchHeight + 4, 0f);
            _scrollbar.Left.Set(-18, 1f);
            Append(_scrollbar);

            Rebuild();
        }

        // Rebuild the full researched list from the player's Journey Mode unlocks. Called on tab open,
        // not per frame. On tML for 1.4.4.9 research is the vanilla Creative unlock tracker: the items
        // the player has sacrificed enough of to duplicate freely are exactly the "researched" ones.
        public void Rebuild()
        {
            _all.Clear();
            Main.LocalPlayer.creativeTracker.ItemSacrifices.FillListOfItemsThatCanBeObtainedInfinitely(_all);
            _all.Sort();
            _scrollPixels = 0;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            _shown.Clear();
            foreach (int type in _all)
                if (string.IsNullOrEmpty(_query) || ItemSearchHelper.Matches(type, _query))
                    _shown.Add(type);
            _scrollPixels = 0;
        }

        public override void ScrollWheel(UIScrollWheelEvent evt)
        {
            base.ScrollWheel(evt);
            int rows = (_shown.Count + _columns - 1) / _columns;
            int visible = Math.Max(1, _gridRect.Height / (int)CellSize);
            float max = Math.Max(0, (rows - visible) * CellSize);
            _scrollPixels = Math.Clamp(_scrollPixels - evt.ScrollWheelValue / 120f * CellSize, 0, max);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            int rows = (_shown.Count + _columns - 1) / _columns;
            int visible = Math.Max(1, _gridRect.Height / (int)CellSize);
            _scrollbar.SetView(visible, rows);
            _scrollbar.ViewPosition = rows > visible ? _scrollPixels / CellSize : 0f;
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            base.LeftClick(evt);
            if (UIClickBlocker.IsConsumed || _freshPress != null && !_freshPress())
                return;

            Point p = evt.MousePosition.ToPoint();
            if (!_gridRect.Contains(p))
                return;

            int index = CellIndexAt(p);
            if (index < 0 || index >= _shown.Count)
                return;

            int type = _shown[index];
            bool shift = Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftShift)
                || Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.RightShift);
            if (shift)
                SpawnToInventory(type, fullStack: true);
            else
                SpawnToCursor(type);
            UIClickBlocker.Consume();
        }

        public override void RightClick(UIMouseEvent evt)
        {
            base.RightClick(evt);
            if (UIClickBlocker.IsConsumed || _freshPress != null && !_freshPress())
                return;

            Point p = evt.MousePosition.ToPoint();
            if (!_gridRect.Contains(p))
                return;

            int index = CellIndexAt(p);
            if (index < 0 || index >= _shown.Count)
                return;

            SpawnToInventory(_shown[index], fullStack: false);
            UIClickBlocker.Consume();
        }

        private int CellIndexAt(Point p)
        {
            int relX = p.X - _gridRect.X;
            int relY = p.Y - _gridRect.Y + (int)_scrollPixels;
            int col = relX / (int)CellSize;
            int row = relY / (int)CellSize;
            if (col < 0 || col >= _columns)
                return -1;
            return row * _columns + col;
        }

        // A plain click puts one copy on the cursor (vanilla duplication feel); if the cursor is
        // occupied, route to the inventory instead of overwriting what the player holds.
        private void SpawnToCursor(int type)
        {
            if (!_all.Contains(type))
                return;
            var it = new Item();
            it.SetDefaults(type);
            it.stack = 1;
            if (Main.mouseItem.IsAir)
            {
                Main.mouseItem = it;
            }
            else
            {
                int stack = ResearchRule.StackToSpawn(1, it.maxStack);
                Item.NewItem(Main.LocalPlayer.GetSource_FromThis(), Main.LocalPlayer.Center, type, stack, false, 0);
            }
            SoundEngine.PlaySound(SoundID.Grab);
        }

        // Shift / right-click spawns straight into the inventory: a full stack (shift) or one (right).
        private void SpawnToInventory(int type, bool fullStack)
        {
            if (!_all.Contains(type))
                return;
            var tmp = new Item();
            tmp.SetDefaults(type);
            int count = ResearchRule.StackToSpawn(fullStack ? tmp.maxStack : 1, tmp.maxStack);
            if (count <= 0)
                return;
            Item.NewItem(Main.LocalPlayer.GetSource_FromThis(), Main.LocalPlayer.Center, type, count, false, 0);
            SoundEngine.PlaySound(SoundID.Grab);
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            var d = GetInnerDimensions();
            float x = d.X, y = d.Y + 6f;

            // Grid geometry (below the search bar).
            float gridTop = y + SearchHeight + 6f;
            _columns = Math.Max(1, (int)((d.Width - 20f) / CellSize));
            _gridRect = new Rectangle((int)x, (int)gridTop, (int)(_columns * CellSize), (int)(d.Y + d.Height - gridTop));

            int rows = (_shown.Count + _columns - 1) / _columns;
            int visible = Math.Max(1, _gridRect.Height / (int)CellSize);
            float maxScroll = Math.Max(0, (rows - visible) * CellSize);
            _scrollPixels = Math.Clamp(_scrollPixels, 0, maxScroll);

            // Count line sits in the gap between search bar and grid.
            string label = Language.GetTextValue("Mods.TerraStorage.UI.Research.Count", _shown.Count);
            Utils.DrawBorderString(sb, label, new Vector2(x, y + SearchHeight - 2), Color.LightGray, 0.7f);

            Point mouse = Main.MouseScreen.ToPoint();
            int firstRow = (int)(_scrollPixels / CellSize);
            int lastRow = firstRow + visible + 1;

            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int col = 0; col < _columns; col++)
                {
                    int index = row * _columns + col;
                    if (index >= _shown.Count)
                        break;

                    float cx = x + col * CellSize;
                    float cy = gridTop + row * CellSize - _scrollPixels;
                    var cell = new Rectangle((int)cx, (int)cy, (int)CellSize - 2, (int)CellSize - 2);

                    bool hover = cell.Contains(mouse);
                    UIDrawHelpers.DrawSolidRect(sb, cell, hover ? UIControls.BoxHover : UIControls.BoxOff);
                    UIDrawHelpers.DrawItemInCell(sb, _shown[index], 1, cell);

                    if (hover)
                    {
                        Main.LocalPlayer.mouseInterface = true;
                        var tip = new Item();
                        tip.SetDefaults(_shown[index]);
                        Main.HoverItem = tip;
                    }
                }
            }
        }
    }
}
