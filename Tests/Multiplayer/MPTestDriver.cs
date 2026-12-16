using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.Creative;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerraStorage.Common;
using TerraStorage.Content.Items;
using TerraStorage.Content.Tiles;
using TerraStorage.Content.UI.Extras;
using TerraStorage.Systems;

namespace TerraStorage.Systems
{
    // End-to-end multiplayer test harness. Test-only; excluded from the release mod build and
    // compiled into a temporary test copy by Tests/Multiplayer/run-mp-test.sh.
    public class MPTestDriver : ModSystem
    {
        private static readonly string Dir =
            Environment.GetEnvironmentVariable("MPTEST_DIR")
            ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ts-mp-test");
        private const int UniqueCount = 300;
        private const int UniqueType = ItemID.CopperShortsword;

        private static void Log(string file, string msg)
        {
            try
            {
                File.AppendAllText(Path.Combine(Dir, file),
                    $"[{DateTime.Now:HH:mm:ss.fff}][net={Main.netMode}] {msg}\n");
            }
            catch { }
        }

        // ───────────────────────── server ─────────────────────────

        private bool _serverSetup;
        private bool _serverLoggedPlayers;
        private bool _serverChestPlaced;
        private static int _serverTerminalId;
        private static int _serverChestX, _serverChestY;
        private static bool _journeyForced;

        // GameModeData is a struct returned by value from Main.GameModeInfo; the harness sets the
        // private backing field so the Journey Mode gates can be exercised without a Journey save.
        private static FieldInfo _journeyField;
        private static bool _journeyLookupDone;

        private static void ForceJourneyModeForTest()
        {
            if (Main.GameModeInfo.IsJourneyMode) return;
            if (!_journeyLookupDone)
            {
                _journeyLookupDone = true;
                _journeyField = typeof(Main).GetField("_currentGameModeInfo",
                    BindingFlags.Static | BindingFlags.NonPublic);
            }
            if (_journeyField == null) return;
            var data = (GameModeData)_journeyField.GetValue(null);
            data.IsJourneyMode = true;
            _journeyField.SetValue(null, data);
        }

        public override void PostWorldLoad()
        {
            if (Main.netMode != NetmodeID.Server)
                return;

            SetupServerWorld();
        }

        private void SetupServerWorld()
        {
            if (_serverSetup) return;
            _serverSetup = true;

            // Research Extras tests need the feature flags enabled and the Journey Mode gate true.
            if (RequisitionConfig.Instance != null)
            {
                RequisitionConfig.Instance.EnableResearchDuplication = true;
                RequisitionConfig.Instance.EnableResearchCrafting = true;
            }

            var sys = StorageWorldSystem.Instance;
            sys.RestoreFromTag(new TagCompound());

            // Place the test network away from any pre-existing TerraStorage blocks in the copied world.
            int offset = Math.Min(1200, Math.Max(40, Main.maxTilesX / 3));
            int sx = Main.spawnTileX + offset;
            if (sx > Main.maxTilesX - 50)
                sx = Math.Max(50, Main.spawnTileX - offset);
            int sy = Main.spawnTileY;

            var term = ModContent.GetInstance<TerminalEntity>();
            int termId = term.Place(sx, sy);
            _serverTerminalId = termId;
            var bay = ModContent.GetInstance<DriveBayEntity>();
            int bayId = bay.Place(sx + 3, sy);
            var core = ModContent.GetInstance<CraftingCoreEntity>();
            int coreId = core.Place(sx + 7, sy);

            var bayEntity = (DriveBayEntity)TileEntity.ByID[bayId];
            bayEntity.EnsureSlotsInitialized();
            var diskItem = new Item();
            diskItem.SetDefaults(ModContent.ItemType<StorageDiskTier6>());
            diskItem.stack = 1;
            bayEntity.InsertDisk(diskItem, 0);
            var diskBase = bayEntity.DiskSlots[0].ModItem as StorageDiskBase;
            Guid diskId = diskBase.DiskId;

            var data = sys.GetDiskData(diskId);
            data.Items.Clear();
            long order = 1;
            data.Items.Add(new StoredItemStack { ItemType = ItemID.DirtBlock, PrefixId = 0, Stack = 500, InsertionOrder = order++ });
            data.Items.Add(new StoredItemStack { ItemType = ItemID.DirtBlock, PrefixId = 0, Stack = 500, InsertionOrder = order++ });
            // Pre-fragmented legacy stacks: Defragment must merge these two into one.
            data.Items.Add(new StoredItemStack { ItemType = ItemID.StoneBlock, PrefixId = 0, Stack = 300, InsertionOrder = order++ });
            data.Items.Add(new StoredItemStack { ItemType = ItemID.StoneBlock, PrefixId = 0, Stack = 300, InsertionOrder = order++ });
            data.Items.Add(new StoredItemStack { ItemType = ItemID.Wood, PrefixId = 0, Stack = 20, InsertionOrder = order++ });
            data.Items.Add(new StoredItemStack { ItemType = ItemID.Gel, PrefixId = 0, Stack = 20, InsertionOrder = order++ });
            for (int i = 0; i < UniqueCount; i++)
            {
                var md = new TagCompound();
                md["uid"] = i;
                md["pad"] = new string('x', 400);
                data.Items.Add(new StoredItemStack
                {
                    ItemType = UniqueType,
                    PrefixId = 0,
                    Stack = 1,
                    InsertionOrder = order++,
                    ModData = md
                });
            }

            var coreEntity = (CraftingCoreEntity)TileEntity.ByID[coreId];
            coreEntity.EnsureSlotsInitialized();
            var station = new Item();
            station.SetDefaults(ItemID.WorkBench);
            station.stack = 1;
            coreEntity.StationSlots[0] = station;

            // Extras test fixtures:
            //  - 3 plain CopperPickaxes to sell down to 1;
            //  - a Furnace station item for Fill Stations;
            //  - a locked Gold Chest near spawn plus its key in storage;
            //  - a researchable item stack for Research-from-storage;
            //  - a simple recipe whose single ingredient will be researched for free-ingredient crafting.
            int sellType = ItemID.CopperPickaxe;
            for (int i = 0; i < 3; i++)
                data.Items.Add(new StoredItemStack { ItemType = sellType, PrefixId = 0, Stack = 1, InsertionOrder = order++ });
            var sellProbe = new Item();
            sellProbe.SetDefaults(sellType);
            long sellExpect = 2L * RequisitionConfig.SellValueFor(sellProbe.value);

            data.Items.Add(new StoredItemStack { ItemType = ItemID.Furnace, PrefixId = 0, Stack = 1, InsertionOrder = order++ });

            int chestX = sx + 9;
            int chestY = sy - 2;
            _serverChestX = chestX;
            _serverChestY = chestY;
            int keyType = Chest.chestTypeToIcon[2];
            data.Items.Add(new StoredItemStack { ItemType = keyType, PrefixId = 0, Stack = 1, InsertionOrder = order++ });

            var storedTypes = new HashSet<int>(data.Items.Where(s => !s.IsUnique).Select(s => s.ItemType));
            storedTypes.Add(sellType);
            storedTypes.Add(keyType);
            storedTypes.Add(ItemID.Furnace);

            int researchStorageType = 0;
            int researchStorageNeed = 0;
            var catalog = CreativeItemSacrificesCatalog.Instance;
            for (int t = 1; t < ItemID.Count && researchStorageType == 0; t++)
            {
                if (storedTypes.Contains(t) || t == ItemID.Wood || t == ItemID.Gel || t == ItemID.DirtBlock
                    || t == ItemID.StoneBlock)
                    continue;
                if (catalog == null || !catalog.TryGetSacrificeCountCapToUnlockInfiniteItems(t, out int need)
                    || need <= 0 || need > 999)
                    continue;
                var probe = new Item();
                probe.SetDefaults(t);
                if (probe.IsAir || probe.type != t || probe.maxStack <= 0 || !ItemLoader.CanResearch(probe))
                    continue;
                researchStorageType = t;
                researchStorageNeed = need;
            }
            if (researchStorageType > 0)
            {
                data.Items.Add(new StoredItemStack
                {
                    ItemType = researchStorageType,
                    PrefixId = 0,
                    Stack = researchStorageNeed,
                    InsertionOrder = order++
                });
                storedTypes.Add(researchStorageType);
            }

            int researchFreeType = 0;
            int researchCraftType = 0;
            int researchCraftStack = 0;
            int researchRecipe = -1;
            for (int i = 0; i < Recipe.numRecipes && researchRecipe < 0; i++)
            {
                var r = Main.recipe[i];
                if (r == null || r.Disabled || r.createItem == null || r.createItem.IsAir
                    || r.createItem.type <= 0 || r.createItem.stack <= 0)
                    continue;
                if (r.Conditions != null && r.Conditions.Count > 0)
                    continue;
                if (r.requiredItem == null)
                    continue;
                if (r.createItem.type < ItemID.Count && storedTypes.Contains(r.createItem.type))
                    continue;
                var ings = r.requiredItem.Where(x => x != null && !x.IsAir && x.type > 0).ToList();
                if (ings.Count != 1)
                    continue;
                int ingType = ings[0].type;
                if (ingType < ItemID.Count && storedTypes.Contains(ingType))
                    continue;
                if (ingType == sellType || ingType == keyType || ingType == ItemID.Furnace)
                    continue;
                if (catalog == null || !catalog.TryGetSacrificeCountCapToUnlockInfiniteItems(ingType, out int ingNeed)
                    || ingNeed <= 0)
                    continue;
                var ingProbe = new Item();
                ingProbe.SetDefaults(ingType);
                if (ingProbe.IsAir || ingProbe.type != ingType || !ItemLoader.CanResearch(ingProbe))
                    continue;
                bool stationsOk = true;
                if (r.requiredTile != null)
                {
                    foreach (int tile in r.requiredTile)
                    {
                        if (tile <= 0) continue;
                        if (tile != TileID.WorkBenches && tile != TileID.Furnaces)
                        {
                            stationsOk = false;
                            break;
                        }
                    }
                }
                if (!stationsOk)
                    continue;
                researchFreeType = ingType;
                researchCraftType = r.createItem.type;
                researchCraftStack = r.createItem.stack;
                researchRecipe = i;
            }

            // Find Torch recipe details for the expected craft result.
            string recipeInfo = "";
            foreach (var r in Main.recipe)
            {
                if (r == null || r.createItem.type != ItemID.Torch) continue;
                recipeInfo += $"torchRecipe create={r.createItem.stack} ing=[{string.Join(",", r.requiredItem.Where(x => x != null && x.type > 0).Select(x => $"{x.type}x{x.stack}"))}] tiles=[{string.Join(",", r.requiredTile)}] ";
                break;
            }

            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "setup.txt"),
                $"terminal={termId}\nbay={bayId}\ncore={coreId}\ndisk={diskId}\nspawn={sx},{sy}\n" +
                $"corex={sx + 7}\ncorey={sy}\n" +
                $"selltype={sellType}\nsellexpect={sellExpect}\n" +
                $"keytype={keyType}\nchestx={chestX}\nchesty={chestY}\n" +
                $"resstype={researchStorageType}\nresneed={researchStorageNeed}\n" +
                $"resfree={researchFreeType}\nrescraft={researchCraftType}\nrescraftstack={researchCraftStack}\nresrecipe={researchRecipe}\n");
            Log("driver_server.log", $"SETUP terminal={termId} bay={bayId} core={coreId} disk={diskId} stacks={data.UsedStacks} unique={data.Items.Count(s => s.IsUnique)} sell={sellType} expect={sellExpect} key={keyType} chest={chestX},{chestY} resstorage={researchStorageType}x{researchStorageNeed} resfree={researchFreeType} craft={researchCraftType}x{researchCraftStack} recipe={researchRecipe} {recipeInfo}");
        }

        // ───────────────────────── client ─────────────────────────

        private string _role;
        private int _stage;
        private int _stageTick;
        private int _ticks;
        private long _termId;
        private Guid _diskId;
        private bool _requestSent;
        private bool _fail;
        private string _failReason = "";

        private bool _checked1, _checked2, _checked3, _checked4, _checked5;
        private bool _checked6, _checked7, _checked8, _checked9, _checked10, _checked11, _checked12;
        private int _playerDirtBefore, _playerTorchBefore, _playerUniqueBefore;
        private int _torchBaseline;
        private string _phase = "0";
        private int _observedPhase = -1;
        private int _observedPhaseTick;
        private DiskData _beforeSnapshot;

        private bool _setupExtrasRead;
        private bool _bobCoreVisited, _bobChestVisited;
        private int _coreId, _coreX, _coreY;
        private int _sellType;
        private long _sellExpect;
        private int _keyType, _chestX, _chestY;
        private int _resStorageType, _resStorageNeed;
        private int _resFreeType, _resCraftType, _resCraftStack, _resRecipe;
        private int _fillTries, _fillCycles;
        private int _keyWaitTicks;
        private long _copperBefore;
        private int _craftBefore;
        private int _researchBefore, _researchMaxStack;

        private static string PhaseFile => Path.Combine(Dir, "phase.txt");
        private static string ReadyPath(string role) => Path.Combine(Dir, $"ready_{role}.txt");
        private static string ResultPath(string role) => Path.Combine(Dir, $"result_{role}.txt");
        private static string DonePath(string role) => Path.Combine(Dir, $"done_{role}.txt");

        public override void PostUpdateEverything()
        {
            if (Main.netMode == NetmodeID.Server)
            {
                // Keep a Remote Terminal in every active player's inventory so the server's
                // reach rule passes no matter where the spawned character ends up.
                bool any = false;
                int activePlayers = 0;
                foreach (var p in Main.player)
                {
                    if (p == null || !p.active) continue;
                    any = true;
                    activePlayers++;
                    if (p.inventory[0].IsAir || p.inventory[0].ModItem is not RemoteTerminal remote || !remote.IsBound)
                    {
                        var rt = new Item();
                        rt.SetDefaults(ModContent.ItemType<RemoteTerminal>());
                        rt.stack = 1;
                        if (rt.ModItem is RemoteTerminal bound
                            && TileEntity.ByID.TryGetValue(_serverTerminalId, out var te)
                            && te is TerminalEntity terminal)
                            bound.Bind(terminal);
                        p.inventory[0] = rt;
                    }
                }
                // Switch the server's runtime difficulty gate only after both clients are in, so
                // the normal-character handshake is not rejected as a Journey server.
                if (activePlayers >= 2)
                {
                    ForceJourneyModeForTest();
                    if (!_journeyForced)
                    {
                        _journeyForced = true;
                        Log("driver_server.log", "JOURNEY gate enabled for Extras research tests");
                    }

                    // Place the test chest now (after world generation/save has settled) and sync
                    // the 2x2 tile to clients, which already loaded the surrounding section.
                    if (!_serverChestPlaced && _serverChestX > 2 && _serverChestY > 2
                        && _serverChestX + 1 < Main.maxTilesX - 2
                        && _serverChestY + 1 < Main.maxTilesY - 2)
                    {
                        _serverChestPlaced = true;
                        for (int dx = 0; dx < 2; dx++)
                            for (int dy = 0; dy < 2; dy++)
                            {
                                var t = Main.tile[_serverChestX + dx, _serverChestY + dy];
                                t.HasTile = true;
                                t.TileType = TileID.Containers;
                                t.TileFrameX = (short)(72 + dx * 18);
                                t.TileFrameY = (short)(dy * 18);
                                t.Slope = 0;
                            }
                        NetMessage.SendTileSquare(-1, _serverChestX, _serverChestY, 2, 2);
                        Log("driver_server.log", $"LOCKED CHEST placed at {_serverChestX},{_serverChestY} locked={Chest.IsLocked(_serverChestX, _serverChestY)}");
                    }
                }
                if (any && !_serverLoggedPlayers)
                {
                    _serverLoggedPlayers = true;
                    Log("driver_server.log", "SERVER players active, remote terminals installed");
                }
                return;
            }

            if (Main.netMode != NetmodeID.MultiplayerClient || Main.gameMenu)
                return;

            // Test the Journey Mode-only Extras paths without needing a pre-made Journey world.
            ForceJourneyModeForTest();

            _ticks++;

            if (_role == null)
            {
                var p = Main.LocalPlayer;
                if (p == null || !p.active) return;
                _role = Environment.GetEnvironmentVariable("MPTEST_ROLE");
                if (string.IsNullOrEmpty(_role))
                    _role = p.name == "Tox" ? "Alice" : p.name == "Relyk" ? "Bob" : null;
                if (_role == null) return;
                Log($"driver_{_role}.log", $"ROLE {_role} player={p.name} pos={p.position / 16f}");
            }

            if (_fail)
            {
                if (!File.Exists(ResultPath(_role)))
                    File.WriteAllText(ResultPath(_role), $"RESULT FAIL {_failReason}");
                return;
            }

            if (_role == "Bob") TickObserver();
            else TickActor();
        }

        private static bool ReadSetup(out long terminalId, out Guid diskId)
        {
            terminalId = 0;
            diskId = Guid.Empty;
            string path = Path.Combine(Dir, "setup.txt");
            if (!File.Exists(path)) return false;
            try
            {
                bool hasTerminal = false;
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.StartsWith("terminal="))
                    {
                        terminalId = long.Parse(line.Substring(9));
                        hasTerminal = true;
                    }
                    else if (line.StartsWith("disk=")) diskId = Guid.Parse(line.Substring(5));
                }
                return hasTerminal && diskId != Guid.Empty;
            }
            catch { return false; }
        }

        private static string SetupValue(string key)
        {
            string path = Path.Combine(Dir, "setup.txt");
            if (!File.Exists(path)) return null;
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.StartsWith(key + "="))
                        return line.Substring(key.Length + 1);
                }
            }
            catch { }
            return null;
        }

        private static int SetupInt(string key)
            => int.TryParse(SetupValue(key), out int value) ? value : 0;

        private static long SetupLong(string key)
            => long.TryParse(SetupValue(key), out long value) ? value : 0;

        private void ReadSetupExtras()
        {
            if (_setupExtrasRead) return;
            _setupExtrasRead = true;
            _coreId = SetupInt("core");
            _coreX = SetupInt("corex");
            _coreY = SetupInt("corey");
            _sellType = SetupInt("selltype");
            _sellExpect = SetupLong("sellexpect");
            _keyType = SetupInt("keytype");
            _chestX = SetupInt("chestx");
            _chestY = SetupInt("chesty");
            _resStorageType = SetupInt("resstype");
            _resStorageNeed = SetupInt("resneed");
            _resFreeType = SetupInt("resfree");
            _resCraftType = SetupInt("rescraft");
            _resCraftStack = SetupInt("rescraftstack");
            _resRecipe = SetupInt("resrecipe");
        }

        private int Count(Item type)
        {
            var data = StorageWorldSystem.Instance.GetDiskData(_diskId);
            if (data == null) return -1;
            int total = 0;
            foreach (var s in data.Items)
                if (!s.IsUnique && s.ItemType == type.type && s.PrefixId == 0)
                    total += s.Stack;
            return total;
        }

        private static long PlayerCopper()
        {
            var p = Main.LocalPlayer;
            long total = 0;
            void Add(Item it)
            {
                if (it == null || it.IsAir) return;
                long unit = it.type == ItemID.PlatinumCoin ? 1_000_000
                    : it.type == ItemID.GoldCoin ? 10_000
                    : it.type == ItemID.SilverCoin ? 100
                    : it.type == ItemID.CopperCoin ? 1 : 0;
                total += unit * it.stack;
            }
            if (p.inventory != null)
                foreach (var it in p.inventory) Add(it);
            Add(Main.mouseItem);
            return total;
        }

        private static bool CoreHasItem(int coreId, int itemType)
        {
            if (!TileEntity.ByID.TryGetValue(coreId, out var entity)
                || entity is not CraftingCoreEntity core)
                return false;
            core.EnsureSlotsInitialized();
            for (int i = 0; i < CraftingCoreEntity.StationSlotCount; i++)
                if (core.StationSlots[i] != null && !core.StationSlots[i].IsAir
                    && core.StationSlots[i].type == itemType)
                    return true;
            return false;
        }

        private static void RegisterResearch(int itemType)
        {
            var catalog = CreativeItemSacrificesCatalog.Instance;
            if (catalog == null
                || !catalog.TryGetSacrificeCountCapToUnlockInfiniteItems(itemType, out int needed)
                || needed <= 0)
                return;
            Main.LocalPlayer.creativeTracker.ItemSacrifices.RegisterItemSacrifice(itemType, needed);
        }

        private int CountInt(int itemType)
        {
            var data = StorageWorldSystem.Instance.GetDiskData(_diskId);
            if (data == null) return -1;
            int total = 0;
            foreach (var s in data.Items)
                if (!s.IsUnique && s.ItemType == itemType && s.PrefixId == 0)
                    total += s.Stack;
            return total;
        }

        private int StoneStacks()
        {
            var data = StorageWorldSystem.Instance.GetDiskData(_diskId);
            if (data == null) return -1;
            return data.Items.Count(s => !s.IsUnique && s.ItemType == ItemID.StoneBlock && s.PrefixId == 0);
        }

        private int UniqueStored()
        {
            var data = StorageWorldSystem.Instance.GetDiskData(_diskId);
            if (data == null) return -1;
            return data.Items.Count(s => s.IsUnique && s.ItemType == UniqueType);
        }

        private static int PlayerHas(int itemType)
        {
            var p = Main.LocalPlayer;
            int total = 0;
            if (p.inventory != null)
                foreach (var it in p.inventory)
                    if (it != null && !it.IsAir && it.type == itemType)
                        total += it.stack;
            if (Main.mouseItem != null && !Main.mouseItem.IsAir && Main.mouseItem.type == itemType)
                total += Main.mouseItem.stack;
            return total;
        }

        private static int Phase()
        {
            try { return File.Exists(PhaseFile) ? int.Parse(File.ReadAllText(PhaseFile).Trim()) : 0; }
            catch { return 0; }
        }

        private static void SetPhase(int p) => File.WriteAllText(PhaseFile, p.ToString());

        private void Fail(string reason)
        {
            _fail = true;
            _failReason = reason;
            Log($"driver_{_role}.log", $"FAIL {reason}");
            try { File.WriteAllText(ResultPath(_role), $"RESULT FAIL {reason}"); } catch { }
        }

        private void SyncInitial()
        {
            if (!ReadSetup(out _termId, out _diskId))
                return;

            var sys = StorageWorldSystem.Instance;
            var data = sys.GetDiskData(_diskId);
            if (data == null || data.Items.Count == 0 || UniqueStored() != UniqueCount)
            {
                if (!_requestSent || _ticks - _stageTick > 90)
                {
                    _requestSent = true;
                    _stageTick = _ticks;
                    NetworkHandler.SendRequestDiskData(ModContent.GetInstance<Requisition>(), (int)_termId);
                    Log($"driver_{_role}.log", $"request disk data terminal={_termId}");
                }
                return;
            }

            if (CountInt(ItemID.DirtBlock) != 1000 || CountInt(ItemID.StoneBlock) != 600
                || CountInt(ItemID.Wood) != 20 || CountInt(ItemID.Gel) != 20
                || UniqueStored() != UniqueCount)
                return;

            Log($"driver_{_role}.log", $"SYNCED dirt={CountInt(ItemID.DirtBlock)} stone={CountInt(ItemID.StoneBlock)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} unique={UniqueStored()}");
            ReadSetupExtras();
            Log($"driver_{_role}.log", $"EXTRAS_SETUP sell={_sellType} expect={_sellExpect} key={_keyType} chest={_chestX},{_chestY} core={_coreId}@{_coreX},{_coreY} resstorage={_resStorageType}x{_resStorageNeed} resfree={_resFreeType} craft={_resCraftType}x{_resCraftStack} recipe={_resRecipe}");
            File.WriteAllText(ReadyPath(_role), "ready");
            _stage = 1;
            _stageTick = _ticks;
        }

        private void TickActor()
        {
            switch (_stage)
            {
                case 0:
                    SyncInitial();
                    break;

                case 1:
                    if (!File.Exists(ReadyPath("Alice")) || !File.Exists(ReadyPath("Bob")))
                        return;

                    // Deposit 10 Wood like a shift-click: put it in an inventory slot, send the
                    // packet, then empty the client slot.
                    var wood = new Item();
                    wood.SetDefaults(ItemID.Wood);
                    wood.stack = 10;
                    Main.LocalPlayer.inventory[40] = wood;
                    NetworkHandler.SendDepositItem(ModContent.GetInstance<Requisition>(), (int)_termId, Main.LocalPlayer.inventory[40]);
                    Main.LocalPlayer.inventory[40].TurnToAir();
                    _stage = 2;
                    _stageTick = _ticks;
                    Log($"driver_{_role}.log", "SENT deposit Wood x10");
                    break;

                case 2:
                    if (CountInt(ItemID.Wood) == 30 && UniqueStored() == UniqueCount && CountInt(ItemID.DirtBlock) == 1000)
                    {
                        Log($"driver_{_role}.log", $"CHECK deposit_local wood={CountInt(ItemID.Wood)} unique={UniqueStored()}");
                        SetPhase(1);
                        _stage = 3;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor deposit timeout wood={CountInt(ItemID.Wood)} unique={UniqueStored()}");
                    break;

                case 3:
                    if (_ticks - _stageTick < 60) return;
                    _playerDirtBefore = PlayerHas(ItemID.DirtBlock);
                    NetworkHandler.SendWithdrawItem(ModContent.GetInstance<Requisition>(), (int)_termId, ItemID.DirtBlock, 600, 0, false);
                    _stage = 4;
                    _stageTick = _ticks;
                    Log($"driver_{_role}.log", $"SENT withdraw Dirt x600 playerDirtBefore={_playerDirtBefore}");
                    break;

                case 4:
                    if (CountInt(ItemID.DirtBlock) == 400 && PlayerHas(ItemID.DirtBlock) >= _playerDirtBefore + 600)
                    {
                        Log($"driver_{_role}.log", $"CHECK withdraw_local dirt={CountInt(ItemID.DirtBlock)} playerDirt={PlayerHas(ItemID.DirtBlock)}");
                        if (Main.mouseItem != null && Main.mouseItem.type == ItemID.DirtBlock)
                            Main.mouseItem.TurnToAir();
                        SetPhase(2);
                        _stage = 5;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor withdraw timeout dirt={CountInt(ItemID.DirtBlock)} playerDirt={PlayerHas(ItemID.DirtBlock)} before={_playerDirtBefore}");
                    break;

                case 5:
                    if (_ticks - _stageTick < 60) return;
                    _playerTorchBefore = PlayerHas(ItemID.Torch);
                    _torchBaseline = CountInt(ItemID.Torch);
                    NetworkHandler.SendCraftRequest(ModContent.GetInstance<Requisition>(), (int)_termId, ItemID.Torch, 3, true, false, -1);
                    _stage = 6;
                    _stageTick = _ticks;
                    Log($"driver_{_role}.log", $"SENT craft Torch x3 torchBefore={_torchBaseline} playerTorchBefore={_playerTorchBefore}");
                    break;

                case 6:
                    if (CountInt(ItemID.Torch) >= _torchBaseline + 3 && CountInt(ItemID.Wood) == 29 && CountInt(ItemID.Gel) == 19)
                    {
                        Log($"driver_{_role}.log", $"CHECK craft_local torch={CountInt(ItemID.Torch)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)}");
                        SetPhase(3);
                        _stage = 7;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor craft timeout torch={CountInt(ItemID.Torch)} base={_torchBaseline} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)}");
                    break;

                case 7:
                    if (_ticks - _stageTick < 60) return;
                    _playerUniqueBefore = PlayerHas(UniqueType);
                    NetworkHandler.SendWithdrawItem(ModContent.GetInstance<Requisition>(), (int)_termId, UniqueType, 1, 0, false);
                    _stage = 8;
                    _stageTick = _ticks;
                    Log($"driver_{_role}.log", $"SENT withdraw unique x1 playerUniqueBefore={_playerUniqueBefore}");
                    break;

                case 8:
                    if (UniqueStored() == UniqueCount - 1 && PlayerHas(UniqueType) >= _playerUniqueBefore + 1)
                    {
                        Log($"driver_{_role}.log", $"CHECK chunked_unique unique={UniqueStored()} playerUnique={PlayerHas(UniqueType)} dirt={CountInt(ItemID.DirtBlock)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} torch={CountInt(ItemID.Torch)}");
                        SetPhase(4);
                        _stage = 9;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor unique withdraw timeout unique={UniqueStored()} playerUnique={PlayerHas(UniqueType)} before={_playerUniqueBefore}");
                    break;

                case 9:
                    if (_ticks - _stageTick < 30) return;
                    NetworkHandler.SendDefragRequest(ModContent.GetInstance<Requisition>(), (int)_termId);
                    _stage = 10;
                    _stageTick = _ticks;
                    Log($"driver_{_role}.log", $"SENT defrag stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                    break;

                case 10:
                    if (StoneStacks() == 1 && CountInt(ItemID.StoneBlock) == 600)
                    {
                        Log($"driver_{_role}.log", $"CHECK defrag_restack stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                        var stone = new Item();
                        stone.SetDefaults(ItemID.StoneBlock);
                        stone.stack = 10;
                        Main.LocalPlayer.inventory[40] = stone;
                        NetworkHandler.SendDepositItem(ModContent.GetInstance<Requisition>(), (int)_termId, Main.LocalPlayer.inventory[40]);
                        Main.LocalPlayer.inventory[40].TurnToAir();
                        _stage = 11;
                        _stageTick = _ticks;
                        Log($"driver_{_role}.log", "SENT deposit Stone x10");
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor defrag timeout stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                    break;

                case 11:
                    if (CountInt(ItemID.StoneBlock) == 610)
                    {
                        _beforeSnapshot = StorageWorldSystem.Instance.GetDiskData(_diskId);
                        NetworkHandler.SendRequestDiskData(ModContent.GetInstance<Requisition>(), (int)_termId);
                        _stage = 12;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor stone first deposit timeout stone={CountInt(ItemID.StoneBlock)} stacks={StoneStacks()}");
                    break;

                case 12:
                    if (!ReferenceEquals(StorageWorldSystem.Instance.GetDiskData(_diskId), _beforeSnapshot))
                    {
                        if (StoneStacks() == 1 && CountInt(ItemID.StoneBlock) == 610)
                        {
                            Log($"driver_{_role}.log", $"CHECK stack_merge_10 stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                            var stone = new Item();
                            stone.SetDefaults(ItemID.StoneBlock);
                            stone.stack = 12;
                            Main.LocalPlayer.inventory[40] = stone;
                            NetworkHandler.SendDepositItem(ModContent.GetInstance<Requisition>(), (int)_termId, Main.LocalPlayer.inventory[40]);
                            Main.LocalPlayer.inventory[40].TurnToAir();
                            _stage = 13;
                            _stageTick = _ticks;
                            Log($"driver_{_role}.log", "SENT deposit Stone x12");
                        }
                        else
                            Fail($"actor stone fragmented after first deposit stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail("actor stone first snapshot timeout");
                    break;

                case 13:
                    if (CountInt(ItemID.StoneBlock) == 622)
                    {
                        _beforeSnapshot = StorageWorldSystem.Instance.GetDiskData(_diskId);
                        NetworkHandler.SendRequestDiskData(ModContent.GetInstance<Requisition>(), (int)_termId);
                        _stage = 14;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor stone second deposit timeout stone={CountInt(ItemID.StoneBlock)} stacks={StoneStacks()}");
                    break;

                case 14:
                    if (!ReferenceEquals(StorageWorldSystem.Instance.GetDiskData(_diskId), _beforeSnapshot))
                    {
                        if (StoneStacks() == 1 && CountInt(ItemID.StoneBlock) == 622)
                        {
                            Log($"driver_{_role}.log", $"CHECK stack_merge_12 stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                            SetPhase(5);
                            _stage = 15;
                            _stageTick = _ticks;
                        }
                        else
                            Fail($"actor stone fragmented after second deposit stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail("actor stone second snapshot timeout");
                    break;

                case 15:
                    if (_ticks - _stageTick < 60) return;
                    _copperBefore = PlayerCopper();
                    NetworkHandler.SendSellDuplicatesRequest(
                        ModContent.GetInstance<Requisition>(), (int)_termId,
                        new SellOptions(), null);
                    Log($"driver_{_role}.log", $"SENT sell type={_sellType} expect={_sellExpect} copperBefore={_copperBefore}");
                    _stage = 16;
                    _stageTick = _ticks;
                    break;

                case 16:
                    if (CountInt(_sellType) == 1 && PlayerCopper() >= _copperBefore + _sellExpect)
                    {
                        Log($"driver_{_role}.log", $"CHECK sell_local sellType={_sellType} count={CountInt(_sellType)} copper={PlayerCopper()} before={_copperBefore} expect={_sellExpect}");
                        SetPhase(6);
                        _stage = 17;
                        _stageTick = _ticks;
                        _fillTries = 0;
                        _fillCycles = 0;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor sell timeout count={CountInt(_sellType)} copper={PlayerCopper()} before={_copperBefore} expect={_sellExpect}");
                    break;

                case 17:
                    if (_fillTries == 0)
                    {
                        Main.LocalPlayer.position = new Vector2(_coreX * 16f, _coreY * 16f - Main.LocalPlayer.height);
                        Main.LocalPlayer.velocity = Vector2.Zero;
                        _fillTries = 1;
                        _stageTick = _ticks;
                        return;
                    }
                    if (_fillTries == 1)
                    {
                        // Keep the player pinned near the Core while the server learns the position;
                        // no ground tile exists there in this test fixture, so gravity would drop us.
                        Main.LocalPlayer.position = new Vector2(_coreX * 16f, _coreY * 16f - Main.LocalPlayer.height);
                        Main.LocalPlayer.velocity = Vector2.Zero;
                        if (_ticks - _stageTick < 240) return;
                        NetworkHandler.SendFillStationsRequest(
                            ModContent.GetInstance<Requisition>(), _coreId);
                        _fillTries = 2;
                        _stageTick = _ticks;
                        Log($"driver_{_role}.log", $"SENT fill core={_coreId} corePos={_coreX},{_coreY} playerPos={Main.LocalPlayer.position / 16f} furnace={CountInt(ItemID.Furnace)}");
                        return;
                    }
                    if (CountInt(ItemID.Furnace) == 0 && CoreHasItem(_coreId, ItemID.Furnace))
                    {
                        Log($"driver_{_role}.log", $"CHECK fill_local furnaceStorage={CountInt(ItemID.Furnace)} coreHasFurnace={CoreHasItem(_coreId, ItemID.Furnace)}");
                        SetPhase(7);
                        _stage = 18;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 120)
                    {
                        if (_fillCycles < 3)
                        {
                            _fillCycles++;
                            _fillTries = 0;
                            _stageTick = _ticks;
                            Log($"driver_{_role}.log", $"RETRY fill cycle={_fillCycles} furnace={CountInt(ItemID.Furnace)} coreHas={CoreHasItem(_coreId, ItemID.Furnace)} playerPos={Main.LocalPlayer.position / 16f}");
                        }
                        else
                            Fail($"actor fill timeout furnace={CountInt(ItemID.Furnace)} coreHas={CoreHasItem(_coreId, ItemID.Furnace)}");
                    }
                    break;

                case 18:
                    if (_keyWaitTicks < 60)
                    {
                        _keyWaitTicks++;
                        Main.LocalPlayer.position = new Vector2(_chestX * 16f, (_chestY + 2) * 16f);
                        Main.LocalPlayer.velocity = Vector2.Zero;
                        return;
                    }
                    _keyWaitTicks = 0;
                    NetworkHandler.SendNetworkKeyUnlockRequest(
                        ModContent.GetInstance<Requisition>(), _chestX, _chestY);
                    Log($"driver_{_role}.log", $"SENT keyunlock chest={_chestX},{_chestY} key={_keyType} keyCount={CountInt(_keyType)} locked={Chest.IsLocked(_chestX, _chestY)}");
                    _stage = 19;
                    _stageTick = _ticks;
                    break;

                case 19:
                    if (!Chest.IsLocked(_chestX, _chestY) && CountInt(_keyType) == 0)
                    {
                        Log($"driver_{_role}.log", $"CHECK keyunlock_local locked={Chest.IsLocked(_chestX, _chestY)} key={_keyType} keyCount={CountInt(_keyType)}");
                        SetPhase(8);
                        _stage = 20;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor keyunlock timeout locked={Chest.IsLocked(_chestX, _chestY)} keyCount={CountInt(_keyType)}");
                    break;

                case 20:
                    if (_ticks - _stageTick < 30) return;
                    {
                        var overflow = new Item();
                        overflow.SetDefaults(ItemID.SnowBlock);
                        overflow.stack = 7;
                        NetworkHandler.SendOverflowDepositRequest(
                            ModContent.GetInstance<Requisition>(), (int)_termId, overflow);
                        Log($"driver_{_role}.log", $"SENT overflow snow={CountInt(ItemID.SnowBlock)}");
                    }
                    _stage = 21;
                    _stageTick = _ticks;
                    break;

                case 21:
                    if (CountInt(ItemID.SnowBlock) == 7)
                    {
                        Log($"driver_{_role}.log", $"CHECK overflow_local snow={CountInt(ItemID.SnowBlock)}");
                        SetPhase(9);
                        RegisterResearch(_resFreeType);
                        Log($"driver_{_role}.log", $"REGISTER research type={_resFreeType} count={Main.LocalPlayer.creativeTracker.ItemSacrifices.GetSacrificeCount(_resFreeType)}");
                        _stage = 22;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor overflow timeout snow={CountInt(ItemID.SnowBlock)}");
                    break;

                case 22:
                    if (_ticks - _stageTick < 60) return;
                    _researchBefore = PlayerHas(_resFreeType);
                    {
                        var probe = new Item();
                        probe.SetDefaults(_resFreeType);
                        _researchMaxStack = probe.maxStack;
                    }
                    NetworkHandler.SendResearchSpawnRequest(
                        ModContent.GetInstance<Requisition>(), _resFreeType,
                        fullStack: true, toCursor: false);
                    Log($"driver_{_role}.log", $"SENT research_spawn type={_resFreeType} fullStack=true before={_researchBefore} max={_researchMaxStack}");
                    _stage = 23;
                    _stageTick = _ticks;
                    break;

                case 23:
                    if (PlayerHas(_resFreeType) >= _researchBefore + _researchMaxStack)
                    {
                        Log($"driver_{_role}.log", $"CHECK research_spawn_local type={_resFreeType} have={PlayerHas(_resFreeType)} before={_researchBefore} max={_researchMaxStack}");
                        SetPhase(10);
                        _stage = 24;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor research_spawn timeout have={PlayerHas(_resFreeType)} before={_researchBefore} max={_researchMaxStack}");
                    break;

                case 24:
                    if (_ticks - _stageTick < 30) return;
                    NetworkHandler.SendResearchFromStorageRequest(
                        ModContent.GetInstance<Requisition>(), (int)_termId,
                        _resStorageType, 0);
                    Log($"driver_{_role}.log", $"SENT research_storage type={_resStorageType} need={_resStorageNeed} stored={CountInt(_resStorageType)}");
                    _stage = 25;
                    _stageTick = _ticks;
                    break;

                case 25:
                    if (CountInt(_resStorageType) == 0
                        && Main.LocalPlayer.creativeTracker.ItemSacrifices.GetSacrificeCount(_resStorageType) >= _resStorageNeed)
                    {
                        Log($"driver_{_role}.log", $"CHECK research_storage_local type={_resStorageType} stored={CountInt(_resStorageType)} research={Main.LocalPlayer.creativeTracker.ItemSacrifices.GetSacrificeCount(_resStorageType)} need={_resStorageNeed}");
                        SetPhase(11);
                        _stage = 26;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor research_storage timeout stored={CountInt(_resStorageType)} research={Main.LocalPlayer.creativeTracker.ItemSacrifices.GetSacrificeCount(_resStorageType)} need={_resStorageNeed}");
                    break;

                case 26:
                    if (_ticks - _stageTick < 60) return;
                    _craftBefore = CountInt(_resCraftType);
                    NetworkHandler.SendCraftRequest(
                        ModContent.GetInstance<Requisition>(), (int)_termId,
                        _resCraftType, 1, true, false, _resRecipe);
                    Log($"driver_{_role}.log", $"SENT research_craft result={_resCraftType} recipe={_resRecipe} freeIngredient={_resFreeType} before={_craftBefore}");
                    _stage = 27;
                    _stageTick = _ticks;
                    break;

                case 27:
                    if (CountInt(_resCraftType) >= _craftBefore + _resCraftStack)
                    {
                        Log($"driver_{_role}.log", $"CHECK research_craft_local result={_resCraftType} count={CountInt(_resCraftType)} before={_craftBefore} stack={_resCraftStack}");
                        SetPhase(12);
                        _stage = 28;
                        _stageTick = _ticks;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail($"actor research_craft timeout result={_resCraftType} count={CountInt(_resCraftType)} before={_craftBefore} stack={_resCraftStack}");
                    break;

                case 28:
                    if (File.Exists(DonePath("Bob")))
                    {
                        Log($"driver_{_role}.log", "ACTOR DONE");
                        File.WriteAllText(ResultPath(_role), "RESULT PASS");
                        _stage = 29;
                    }
                    else if (_ticks - _stageTick > 300)
                        Fail("actor timeout waiting observer done");
                    break;
            }
        }

        private void TickObserver()
        {
            if (_stage == 0)
            {
                SyncInitial();
                return;
            }

            _phase = File.Exists(PhaseFile) ? File.ReadAllText(PhaseFile).Trim() : "0";
            int phase = 0;
            int.TryParse(_phase, out phase);

            // The observer must be near the Core/chest to receive their tile-entity/tile updates
            // (Terraria syncs tile entities with loaded sections). Move there and let the section
            // load before judging the phase.
            if (phase >= 6 && !_bobCoreVisited)
            {
                _bobCoreVisited = true;
                Main.LocalPlayer.position = new Vector2(_coreX * 16f, _coreY * 16f - Main.LocalPlayer.height);
                Main.LocalPlayer.velocity = Vector2.Zero;
                _observedPhase = phase;
                _observedPhaseTick = _ticks;
            }
            if (phase >= 6 && phase < 8)
            {
                Main.LocalPlayer.position = new Vector2(_coreX * 16f, _coreY * 16f - Main.LocalPlayer.height);
                Main.LocalPlayer.velocity = Vector2.Zero;
            }
            if (phase >= 8 && _bobCoreVisited && !_bobChestVisited)
            {
                _bobChestVisited = true;
                Main.LocalPlayer.position = new Vector2(_chestX * 16f, (_chestY + 2) * 16f);
                Main.LocalPlayer.velocity = Vector2.Zero;
                _observedPhase = phase;
                _observedPhaseTick = _ticks;
                return;
            }
            if (phase >= 8 && phase < 9)
            {
                Main.LocalPlayer.position = new Vector2(_chestX * 16f, (_chestY + 2) * 16f);
                Main.LocalPlayer.velocity = Vector2.Zero;
            }

            // Let the other client's packets (storage deltas, Core sync, tile square) arrive
            // before judging the phase; the writing client only knows its own copy is updated.
            if (phase != _observedPhase)
            {
                _observedPhase = phase;
                _observedPhaseTick = _ticks;
                return;
            }
            if (_ticks - _observedPhaseTick < 30)
                return;

            if (phase >= 1 && !_checked1)
            {
                _checked1 = true;
                if (CountInt(ItemID.Wood) == 30 && CountInt(ItemID.DirtBlock) == 1000 && UniqueStored() == UniqueCount)
                    Log($"driver_{_role}.log", $"CHECK observer_deposit wood={CountInt(ItemID.Wood)} dirt={CountInt(ItemID.DirtBlock)} unique={UniqueStored()}");
                else
                    Fail($"observer deposit mismatch wood={CountInt(ItemID.Wood)} dirt={CountInt(ItemID.DirtBlock)} unique={UniqueStored()}");
            }
            if (phase >= 2 && !_checked2)
            {
                _checked2 = true;
                if (CountInt(ItemID.DirtBlock) == 400 && CountInt(ItemID.Wood) == 30 && UniqueStored() == UniqueCount)
                    Log($"driver_{_role}.log", $"CHECK observer_withdraw dirt={CountInt(ItemID.DirtBlock)} wood={CountInt(ItemID.Wood)} unique={UniqueStored()}");
                else
                    Fail($"observer withdraw mismatch dirt={CountInt(ItemID.DirtBlock)} wood={CountInt(ItemID.Wood)} unique={UniqueStored()}");
            }
            if (phase >= 3 && !_checked3)
            {
                _checked3 = true;
                if (CountInt(ItemID.Torch) == 3 && CountInt(ItemID.Wood) == 29 && CountInt(ItemID.Gel) == 19 && UniqueStored() == UniqueCount)
                    Log($"driver_{_role}.log", $"CHECK observer_craft torch={CountInt(ItemID.Torch)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} unique={UniqueStored()}");
                else
                    Fail($"observer craft mismatch torch={CountInt(ItemID.Torch)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} unique={UniqueStored()}");
            }
            if (phase >= 4 && !_checked4)
            {
                _checked4 = true;
                if (UniqueStored() == UniqueCount - 1 && CountInt(ItemID.DirtBlock) == 400
                    && CountInt(ItemID.Wood) == 29 && CountInt(ItemID.Gel) == 19 && CountInt(ItemID.Torch) == 3)
                    Log($"driver_{_role}.log", $"CHECK observer_chunked_unique unique={UniqueStored()} dirt={CountInt(ItemID.DirtBlock)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} torch={CountInt(ItemID.Torch)}");
                else
                    Fail($"observer chunked_unique mismatch unique={UniqueStored()} dirt={CountInt(ItemID.DirtBlock)} wood={CountInt(ItemID.Wood)} gel={CountInt(ItemID.Gel)} torch={CountInt(ItemID.Torch)}");
            }
            if (phase >= 5 && !_checked5)
            {
                _checked5 = true;
                if (StoneStacks() == 1 && CountInt(ItemID.StoneBlock) == 622)
                    Log($"driver_{_role}.log", $"CHECK observer_stone_stacking stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                else
                    Fail($"observer stone stacking mismatch stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
            }
            if (phase >= 6 && !_checked6)
            {
                _checked6 = true;
                if (CountInt(_sellType) == 1)
                    Log($"driver_{_role}.log", $"CHECK observer_sell type={_sellType} count={CountInt(_sellType)}");
                else
                    Fail($"observer sell mismatch type={_sellType} count={CountInt(_sellType)}");
            }
            if (phase >= 7 && !_checked7)
            {
                _checked7 = true;
                if (CountInt(ItemID.Furnace) == 0 && CoreHasItem(_coreId, ItemID.Furnace))
                    Log($"driver_{_role}.log", $"CHECK observer_fill furnaceStorage={CountInt(ItemID.Furnace)} coreHasFurnace={CoreHasItem(_coreId, ItemID.Furnace)}");
                else
                    Fail($"observer fill mismatch furnaceStorage={CountInt(ItemID.Furnace)} coreHasFurnace={CoreHasItem(_coreId, ItemID.Furnace)}");
            }
            if (phase >= 8 && !_checked8)
            {
                _checked8 = true;
                if (!Chest.IsLocked(_chestX, _chestY) && CountInt(_keyType) == 0)
                    Log($"driver_{_role}.log", $"CHECK observer_keyunlock locked={Chest.IsLocked(_chestX, _chestY)} key={_keyType} keyCount={CountInt(_keyType)}");
                else
                    Fail($"observer keyunlock mismatch locked={Chest.IsLocked(_chestX, _chestY)} keyCount={CountInt(_keyType)}");
            }
            if (phase >= 9 && !_checked9)
            {
                _checked9 = true;
                if (CountInt(ItemID.SnowBlock) == 7)
                    Log($"driver_{_role}.log", $"CHECK observer_overflow snow={CountInt(ItemID.SnowBlock)}");
                else
                    Fail($"observer overflow mismatch snow={CountInt(ItemID.SnowBlock)}");
            }
            if (phase >= 10 && !_checked10)
            {
                _checked10 = true;
                Log($"driver_{_role}.log", "CHECK observer_research_spawn (personal result acknowledged)");
            }
            if (phase >= 11 && !_checked11)
            {
                _checked11 = true;
                if (CountInt(_resStorageType) == 0)
                    Log($"driver_{_role}.log", $"CHECK observer_research_storage type={_resStorageType} stored={CountInt(_resStorageType)}");
                else
                    Fail($"observer research_storage mismatch type={_resStorageType} stored={CountInt(_resStorageType)}");
            }
            if (phase >= 12 && !_checked12)
            {
                _checked12 = true;
                if (CountInt(_resCraftType) >= _resCraftStack)
                {
                    Log($"driver_{_role}.log", $"CHECK observer_research_craft result={_resCraftType} count={CountInt(_resCraftType)} stack={_resCraftStack}");
                    Log($"driver_{_role}.log", "OBSERVER DONE");
                    File.WriteAllText(ResultPath(_role), "RESULT PASS");
                    File.WriteAllText(DonePath(_role), "done");
                    _stage = 2;
                }
                else
                    Fail($"observer research_craft mismatch result={_resCraftType} count={CountInt(_resCraftType)} stack={_resCraftStack}");
            }
        }
    }
}
