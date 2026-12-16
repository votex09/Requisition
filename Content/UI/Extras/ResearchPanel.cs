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
using Terraria.ModLoader;
using Terraria.UI;
using TerraStorage.Common;
using TerraStorage.Content.UI.Elements;
using TerraStorage.Systems;

namespace TerraStorage.Content.UI.Extras
{
    // The Terminal's "Research" tab (Journey Mode). One grid shows:
    //   - fully-researched items, drawn normally: click to spawn a copy (duplication), and
    //   - researchable items you have NOT finished, drawn greyed with a "cur/needed" badge: click to
    //     finish researching them using copies pulled from the storage network.
    // The community-requested research-duplication disk (via AudioForger, offered by FallenStar),
    // like Magic Storage's research add-on. Only shown when ResearchRule.TabVisible holds (server
    // flag + Journey Mode). In multiplayer the server grants duplicated items and validates
    // research completion from the player's synced research state, and performs research-from-storage
    // extraction from its authoritative disk data.
    //
    // Immediate-mode like ExtrasPanel: DrawSelf lays out and paints the grid, LeftClick routes. The
    // list is built once per open (Rebuild) and re-filtered on search, never per frame.
    public sealed class ResearchPanel : UIElement
    {
        private static int _serverRefreshVersion;

        internal static void NotifyServerResearchChanged() => _serverRefreshVersion++;
        // One grid entry: an item plus its research state.
        private readonly struct Cell
        {
            public readonly int Type;
            public readonly bool Complete;
            public readonly int Current;
            public readonly int Needed;
            public Cell(int type, bool complete, int current, int needed)
            { Type = type; Complete = complete; Current = current; Needed = needed; }
        }

        private readonly Func<bool> _freshPress;   // false on the click that opened the Terminal
        private readonly Func<IReadOnlyList<Guid>> _getDiskIds;
        private readonly Func<int> _getTerminalId;

        private readonly List<Cell> _all = new();   // every shown cell (researched + researchable)
        private readonly List<Cell> _shown = new(); // after the search filter

        private StorageSearchBar _search;
        private UIScrollbar _scrollbar;
        private string _query = "";
        private int _lastServerRefreshVersion;

        private const float CellSize = 48f;
        private const float SearchHeight = 30f;
        private const float GridTopGap = 6f;     // gap between the search bar and the grid
        private const float FooterGap = 30f;     // reserved at the bottom, clear of the Terminal footer
        private float _scrollPixels;
        private Rectangle _gridRect;
        private int _columns = 1;

        public ResearchPanel(Func<bool> freshPress, Func<IReadOnlyList<Guid>> getDiskIds,
            Func<int> getTerminalId)
        {
            _freshPress = freshPress;
            _getDiskIds = getDiskIds;
            _getTerminalId = getTerminalId;
            _lastServerRefreshVersion = _serverRefreshVersion;
        }

        public override void OnInitialize()
        {
            _search = new StorageSearchBar();
            _search.Width.Set(-24, 1f);
            _search.Height.Set(SearchHeight, 0f);
            _search.Left.Set(0, 0f);
            _search.Top.Set(0, 0f);
            // Leave the default placeholder ("Search...  #tooltip  @mod") so it matches the Storage
            // tab and shows the working search modes.
            _search.OnTextChanged += t => { _query = t ?? ""; ApplyFilter(); };
            Append(_search);

            _scrollbar = new UIScrollbar();
            // Match the Storage tab: the bar spans the grid only, stopping short of the footer so it
            // never runs past the window edge over the "x / y slots" line.
            _scrollbar.Height.Set(-(SearchHeight + GridTopGap + FooterGap), 1f);
            _scrollbar.Top.Set(SearchHeight + GridTopGap, 0f);
            _scrollbar.Left.Set(-18, 1f);
            Append(_scrollbar);

            Rebuild();
        }

        // Rebuild the grid from the player's research state + the storage network. Called on tab open
        // and after a research, not per frame. On tML for 1.4.4.9 research is the vanilla Creative
        // unlock tracker (per-player): items sacrificed to their cap are "researched".
        public void Rebuild()
        {
            _all.Clear();

            // The tab can be built while the flag is on in a non-Journey world (it is only shown when
            // the Journey gate holds), so the creative tracker may be absent. Guard rather than NRE.
            var sacrifices = Main.LocalPlayer?.creativeTracker?.ItemSacrifices;
            if (sacrifices == null)
            {
                _shown.Clear();
                return;
            }
            var catalog = CreativeItemSacrificesCatalog.Instance;
            var neededByType = catalog.SacrificeCountNeededByItemId;

            // Fully-researched items (duplicable).
            var researched = new List<int>();
            sacrifices.FillListOfItemsThatCanBeObtainedInfinitely(researched);
            var seen = new HashSet<int>();
            foreach (int type in researched)
            {
                if (!seen.Add(type))
                    continue;
                int needed = neededByType.TryGetValue(type, out int n) ? n : 0;
                int current = sacrifices.GetSacrificeCount(type);
                _all.Add(new Cell(type, true, current, needed));
            }

            // Researchable items not yet complete that are either partially researched or sitting in
            // storage (so "research from storage" is actually possible for them).
            var storage = StorageWorldSystem.Instance?.GetItemCounts(_getDiskIds());
            for (int type = 1; type < ItemID.Count; type++)
            {
                if (seen.Contains(type))
                    continue;
                if (!neededByType.TryGetValue(type, out int needed) || needed <= 0)
                    continue;
                int current = sacrifices.GetSacrificeCount(type);
                if (current >= needed)
                    continue; // fully researched but not in the duplicable list - skip, already covered
                bool partial = current > 0;
                bool inStorage = storage != null && storage.TryGetValue(type, out int c) && c > 0;
                if (partial || inStorage)
                    _all.Add(new Cell(type, false, current, needed));
            }

            _all.Sort((a, b) => a.Type.CompareTo(b.Type));
            _scrollPixels = 0;
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            _shown.Clear();
            foreach (var cell in _all)
                if (string.IsNullOrEmpty(_query) || ItemSearchHelper.Matches(cell.Type, _query))
                    _shown.Add(cell);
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
            int refreshVersion = _serverRefreshVersion;
            if (refreshVersion != _lastServerRefreshVersion)
            {
                _lastServerRefreshVersion = refreshVersion;
                Rebuild();
            }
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

            var cell = _shown[index];
            if (cell.Complete)
            {
                bool shift = Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.LeftShift)
                    || Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.RightShift);
                if (shift)
                    SpawnToInventory(cell.Type, fullStack: true);
                else
                    SpawnToCursor(cell.Type);
            }
            else
            {
                ResearchFromStorage(cell);
            }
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

            var cell = _shown[index];
            if (cell.Complete)
                SpawnToInventory(cell.Type, fullStack: false);
            else
                ResearchFromStorage(cell);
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
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                StoragePlayerSystem.Local?.SendResearchSyncIfChanged();
                NetworkHandler.SendResearchSpawnRequest(ModLoader.GetMod("TerraStorage"), type,
                    fullStack: false, toCursor: true);
                return;
            }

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
            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                StoragePlayerSystem.Local?.SendResearchSyncIfChanged();
                NetworkHandler.SendResearchSpawnRequest(ModLoader.GetMod("TerraStorage"), type,
                    fullStack, toCursor: false);
                return;
            }

            var tmp = new Item();
            tmp.SetDefaults(type);
            int count = ResearchRule.StackToSpawn(fullStack ? tmp.maxStack : 1, tmp.maxStack);
            if (count <= 0)
                return;
            Item.NewItem(Main.LocalPlayer.GetSource_FromThis(), Main.LocalPlayer.Center, type, count, false, 0);
            SoundEngine.PlaySound(SoundID.Grab);
        }

        // Finish researching an item using copies from the storage network. Extracts the remaining
        // count from disks and registers it as a sacrifice; anything extracted but not consumed is put
        // back so no item is lost. Only runs when the network actually holds enough (ResearchProgressRule).
        private void ResearchFromStorage(in Cell cell)
        {
            int remaining = ResearchProgressRule.Remaining(cell.Current, cell.Needed);
            if (remaining <= 0)
                return;

            if (Main.netMode == NetmodeID.MultiplayerClient)
            {
                StoragePlayerSystem.Local?.SendResearchSyncIfChanged();
                NetworkHandler.SendResearchFromStorageRequest(
                    ModLoader.GetMod("TerraStorage"),
                    _getTerminalId?.Invoke() ?? -1,
                    cell.Type,
                    cell.Current);
                return;
            }

            var sys = StorageWorldSystem.Instance;
            if (sys == null)
                return;
            var diskIds = _getDiskIds();
            if (sys.CountItem(diskIds, cell.Type) < remaining)
            {
                Main.NewText(Language.GetTextValue("Mods.TerraStorage.UI.Research.NotEnough", Lang.GetItemNameValue(cell.Type)), Color.Orange);
                return;
            }

            Item extracted = sys.ExtractItem(diskIds, cell.Type, remaining);
            if (extracted.IsAir || extracted.type != cell.Type)
            {
                if (!extracted.IsAir)
                    sys.InsertItem(diskIds, extracted);
                return;
            }

            int used = Math.Min(extracted.stack, remaining);
            Main.LocalPlayer.creativeTracker.ItemSacrifices.RegisterItemSacrifice(cell.Type, used);

            int leftover = extracted.stack - used;
            if (leftover > 0)
            {
                extracted.stack = leftover;
                sys.InsertItem(diskIds, extracted);
            }

            SoundEngine.PlaySound(SoundID.Research);
            Main.NewText(Language.GetTextValue("Mods.TerraStorage.UI.Research.Researched", Lang.GetItemNameValue(cell.Type)), Color.LightGreen);
            Rebuild();
        }

        protected override void DrawSelf(SpriteBatch sb)
        {
            var d = GetInnerDimensions();
            float x = d.X, y = d.Y + 6f;

            // Grid spans from just below the search bar to clear of the footer (matches the Storage
            // tab's content area), so cells never overlap the count line or run past the window edge.
            float gridTop = y + SearchHeight + GridTopGap;
            float gridBottom = d.Y + d.Height - FooterGap;
            _columns = Math.Max(1, (int)((d.Width - 20f) / CellSize));
            _gridRect = new Rectangle((int)x, (int)gridTop, (int)(_columns * CellSize), (int)Math.Max(0, gridBottom - gridTop));

            int rows = (_shown.Count + _columns - 1) / _columns;
            int visible = Math.Max(1, _gridRect.Height / (int)CellSize);
            float maxScroll = Math.Max(0, (rows - visible) * CellSize);
            _scrollPixels = Math.Clamp(_scrollPixels, 0, maxScroll);

            Point mouse = Main.MouseScreen.ToPoint();
            bool hovered = false;
            int hoveredIndex = -1;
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

                    // Skip cells scrolled outside the grid rect so they don't paint over the search bar.
                    if (cell.Bottom < gridTop || cell.Top > gridBottom)
                        continue;

                    bool hover = cell.Contains(mouse);
                    // Vanilla inventory-slot background (the same texture the Storage grid uses), so
                    // the cells match vanilla and follow the active texture pack like the rest of the UI.
                    // Hover brightens the SAME rounded texture (not a flat square overlay), so the
                    // highlight keeps the slot's squircle shape instead of a sharp-cornered box.
                    Utils.DrawInvBG(sb, cell, hover ? new Color(90, 115, 205) * 0.6f : new Color(63, 82, 151) * 0.4f);

                    var shown = _shown[index];
                    UIDrawHelpers.DrawItemInCell(sb, shown.Type, 1, cell);

                    if (!shown.Complete)
                    {
                        // Grey the icon out with the SAME rounded slot texture (a dark tint), not a
                        // flat square, so the shading keeps the slot's squircle shape. Then badge the
                        // research progress so unresearched items read as "not yet duplicable".
                        Utils.DrawInvBG(sb, cell, new Color(20, 20, 30) * 0.62f);
                        string prog = shown.Current + "/" + shown.Needed;
                        var ps = FontAssets.MouseText.Value.MeasureString(prog) * 0.55f;
                        Utils.DrawBorderString(sb, prog,
                            new Vector2(cell.X + (cell.Width - ps.X) / 2f, cell.Y + cell.Height - ps.Y - 1),
                            Color.White, 0.55f);
                    }

                    if (hover)
                    {
                        hovered = true;
                        hoveredIndex = index;
                    }
                }
            }

            // Tooltip: point Terraria at a fresh clone (its tooltip code mutates HoverItem) and set
            // hoverItemName, exactly like the Storage grid - without the name line no tooltip shows.
            if (hovered && hoveredIndex >= 0)
            {
                var shown = _shown[hoveredIndex];
                Main.LocalPlayer.mouseInterface = true;
                var tip = new Item();
                tip.SetDefaults(shown.Type);
                Main.HoverItem = tip.Clone();
                Main.hoverItemName = shown.Complete
                    ? tip.AffixName()
                    : tip.AffixName() + "\n" + Language.GetTextValue("Mods.TerraStorage.UI.Research.Progress", shown.Current, shown.Needed);
            }

            // Count / help line, left-aligned in the footer strip (the Terminal's own "x / y slots"
            // status sits bottom-right, so left keeps them clear of each other).
            string label = Language.GetTextValue("Mods.TerraStorage.UI.Research.Count", _shown.Count);
            Utils.DrawBorderString(sb, label, new Vector2(d.X, d.Y + d.Height - 16), Color.LightGray, 0.7f);
        }
    }
}
