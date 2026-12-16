using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerraStorage.Common;
using TerraStorage.Content.Items;
using TerraStorage.Content.Tiles;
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
                $"terminal={termId}\nbay={bayId}\ncore={coreId}\ndisk={diskId}\nspawn={sx},{sy}\n");
            Log("driver_server.log", $"SETUP terminal={termId} bay={bayId} core={coreId} disk={diskId} stacks={data.UsedStacks} unique={data.Items.Count(s => s.IsUnique)} {recipeInfo}");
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
        private int _playerDirtBefore, _playerTorchBefore, _playerUniqueBefore;
        private int _torchBaseline;
        private string _phase = "0";
        private DiskData _beforeSnapshot;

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
                foreach (var p in Main.player)
                {
                    if (p == null || !p.active) continue;
                    any = true;
                    if (p.inventory[0].IsAir || p.inventory[0].ModItem is not RemoteTerminal)
                    {
                        var rt = new Item();
                        rt.SetDefaults(ModContent.ItemType<RemoteTerminal>());
                        rt.stack = 1;
                        p.inventory[0] = rt;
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
                    if (File.Exists(DonePath("Bob")))
                    {
                        Log($"driver_{_role}.log", "ACTOR DONE");
                        File.WriteAllText(ResultPath(_role), "RESULT PASS");
                        _stage = 16;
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
                {
                    Log($"driver_{_role}.log", $"CHECK observer_stone_stacking stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
                    Log($"driver_{_role}.log", "OBSERVER DONE");
                    File.WriteAllText(ResultPath(_role), "RESULT PASS");
                    File.WriteAllText(DonePath(_role), "done");
                    _stage = 2;
                }
                else
                    Fail($"observer stone stacking mismatch stoneStacks={StoneStacks()} stone={CountInt(ItemID.StoneBlock)}");
            }
        }
    }
}
