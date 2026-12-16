using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent.Creative;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using TerraStorage.Common;
using TerraStorage.Content.Items;
using TerraStorage.Content.Tiles;
using TerraStorage.Content.UI.Extras;
using TerraStorage.Helpers;

namespace TerraStorage.Systems
{
    //Identifies the type of a Requisition multiplayer packet.
    public enum PacketType : byte
    {
        SyncDiskInsert,
        SyncDiskRemove,
        DepositItem,
        WithdrawItem,
        CraftRequest,
        SyncDriveBay,
        SyncStationInsert,
        SyncStationRemove,
        SyncDiskData,
        RequestDiskData,
        ArchiveDiskRequest,
        ArchiveDiskResult,
        WithdrawItemResult,
        WithdrawItemByModData,
        WithdrawItemByFullItemTag,
        SyncRemoveDiskData,
        RestoreDiskRequest,
        UpgradeDiskRequest,
        DefragRequest,

        // ─── Delta Sync (Predictive Mode) ────────────────────
        //Server → all clients: item-level delta for a single disk.
        DeltaDiskData,
        //Server → requesting client: success/failure for a storage operation.
        OperationResponse,
        //Client → server: request full resync for a specific disk (seq gap detected).
        RequestFullDiskSync,

        //Server → client: give an item directly to the client's inventory (used when storage is full).
        GiveItemToClient,

        //Client → server: quick-stack inventory items into a nearby terminal's disk network.
        QuickStackToStorage,
        //Server → client: slot updates after a quick-stack operation.
        QuickStackResult,

        //Server → client: chunked disk data for disks that exceed the 65 KB packet limit.
        SyncDiskDataChunked,

        //Client → server: deposit one item into the network of the Terminal at a given tile
        //position. Server resolves the network and range-checks the player (the not-open trust
        //model, mirroring QuickStackToStorage). Appended last to keep existing byte values stable.
        DepositItemAtPosition,

        //Server → client: full Crafting Core slot contents, sent to correct a refused station insert.
        SyncCraftingCore,

        //Server → requester: a craft actually executed, so the client can give success feedback
        //(the request being sent only proves the packet left, not that the craft happened).
        CraftCompleted,

        // ─── Extras (all server-authoritative) ─────────────────────────
        SellDuplicatesRequest,
        SellDuplicatesResult,
        OverflowDepositRequest,
        OverflowDepositResult,
        FillStationsRequest,
        FillStationsResult,
        NetworkKeyUnlockRequest,
        NetworkKeyUnlockResult,
        ResearchSync,
        ResearchSpawnRequest,
        ResearchSpawnResult,
        ResearchFromStorageRequest,
        ResearchFromStorageResult,
    }

    // Sends and receives all Requisition network packets.
    // On the server, most handlers also relay the packet to all other clients
    // (the standard tModLoader server-relay pattern).
    public static class NetworkHandler
    {
        public static void HandlePacket(Mod mod, BinaryReader reader, int whoAmI)
        {
            var type = (PacketType)reader.ReadByte();

            switch (type)
            {
                case PacketType.SyncDiskInsert:
                    HandleSyncDiskInsert(mod, reader, whoAmI);
                    break;
                case PacketType.SyncDiskRemove:
                    HandleSyncDiskRemove(mod, reader, whoAmI);
                    break;
                case PacketType.DepositItem:
                    HandleDepositItem(mod, reader, whoAmI);
                    break;
                case PacketType.WithdrawItem:
                    HandleWithdrawItem(mod, reader, whoAmI);
                    break;
                case PacketType.CraftRequest:
                    HandleCraftRequest(mod, reader, whoAmI);
                    break;
                case PacketType.SyncDriveBay:
                    HandleSyncDriveBay(mod, reader, whoAmI);
                    break;
                case PacketType.SyncStationInsert:
                    HandleSyncStationInsert(mod, reader, whoAmI);
                    break;
                case PacketType.SyncStationRemove:
                    HandleSyncStationRemove(mod, reader, whoAmI);
                    break;
                case PacketType.SyncDiskData:
                    HandleSyncDiskData(reader);
                    break;
                case PacketType.RequestDiskData:
                    HandleRequestDiskData(mod, reader, whoAmI);
                    break;
                case PacketType.ArchiveDiskRequest:
                    HandleArchiveDiskRequest(mod, reader, whoAmI);
                    break;
                case PacketType.ArchiveDiskResult:
                    HandleArchiveDiskResult(reader);
                    break;
                case PacketType.WithdrawItemResult:
                    HandleWithdrawItemResult(reader);
                    break;
                case PacketType.WithdrawItemByModData:
                    HandleWithdrawItemByModData(mod, reader, whoAmI);
                    break;
                case PacketType.WithdrawItemByFullItemTag:
                    HandleWithdrawItemByFullItemTag(mod, reader, whoAmI);
                    break;
                case PacketType.SyncRemoveDiskData:
                    HandleSyncRemoveDiskData(reader);
                    break;
                case PacketType.RestoreDiskRequest:
                    HandleRestoreDiskRequest(mod, reader, whoAmI);
                    break;
                case PacketType.UpgradeDiskRequest:
                    HandleUpgradeDiskRequest(mod, reader, whoAmI);
                    break;
                case PacketType.DefragRequest:
                    HandleDefragRequest(mod, reader, whoAmI);
                    break;
                case PacketType.DeltaDiskData:
                    HandleDeltaDiskData(reader);
                    break;
                case PacketType.OperationResponse:
                    HandleOperationResponse(reader);
                    break;
                case PacketType.RequestFullDiskSync:
                    HandleRequestFullDiskSync(mod, reader, whoAmI);
                    break;
                case PacketType.GiveItemToClient:
                    HandleGiveItemToClient(reader);
                    break;
                case PacketType.QuickStackToStorage:
                    HandleQuickStackToStorage(mod, reader, whoAmI);
                    break;
                case PacketType.QuickStackResult:
                    HandleQuickStackResult(reader);
                    break;
                case PacketType.SyncDiskDataChunked:
                    HandleSyncDiskDataChunked(reader);
                    break;
                case PacketType.DepositItemAtPosition:
                    HandleDepositItemAtPosition(mod, reader, whoAmI);
                    break;
                case PacketType.SyncCraftingCore:
                    HandleSyncCraftingCore(reader);
                    break;
                case PacketType.CraftCompleted:
                    HandleCraftCompleted(reader);
                    break;
                case PacketType.SellDuplicatesRequest:
                    HandleSellDuplicatesRequest(mod, reader, whoAmI);
                    break;
                case PacketType.SellDuplicatesResult:
                    HandleSellDuplicatesResult(reader);
                    break;
                case PacketType.OverflowDepositRequest:
                    HandleOverflowDepositRequest(mod, reader, whoAmI);
                    break;
                case PacketType.OverflowDepositResult:
                    HandleOverflowDepositResult(reader);
                    break;
                case PacketType.FillStationsRequest:
                    HandleFillStationsRequest(mod, reader, whoAmI);
                    break;
                case PacketType.FillStationsResult:
                    HandleFillStationsResult(reader);
                    break;
                case PacketType.NetworkKeyUnlockRequest:
                    HandleNetworkKeyUnlockRequest(mod, reader, whoAmI);
                    break;
                case PacketType.NetworkKeyUnlockResult:
                    HandleNetworkKeyUnlockResult(reader);
                    break;
                case PacketType.ResearchSync:
                    HandleResearchSync(reader, whoAmI);
                    break;
                case PacketType.ResearchSpawnRequest:
                    HandleResearchSpawnRequest(mod, reader, whoAmI);
                    break;
                case PacketType.ResearchSpawnResult:
                    HandleResearchSpawnResult(reader);
                    break;
                case PacketType.ResearchFromStorageRequest:
                    HandleResearchFromStorageRequest(mod, reader, whoAmI);
                    break;
                case PacketType.ResearchFromStorageResult:
                    HandleResearchFromStorageResult(reader);
                    break;
            }
        }

        // ─── Disk Slot Sync (Drive Bays) ────────────────────────────

        public static void SendSyncDiskInsert(Mod mod, int entityId, int slot, Item diskItem)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncDiskInsert);
            packet.Write(entityId);
            packet.Write(slot);
            ItemIO.Send(diskItem, packet, true);
            packet.Send();
        }

        // routeToInventory says where the server should put the disk it takes out: the inventory
        // (shift-click) or the cursor (plain click). The client no longer takes it itself, because a
        // refusal then has to choose between two copies of one disk and a slot the server still
        // considers full.
        public static void SendSyncDiskRemove(Mod mod, int entityId, int slot,
            bool routeToInventory = true)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncDiskRemove);
            packet.Write(entityId);
            packet.Write(slot);
            packet.Write(routeToInventory);
            packet.Send();
        }

        private static void HandleSyncDiskInsert(Mod mod, BinaryReader reader, int whoAmI)
        {
            int entityId = reader.ReadInt32();
            int slot = reader.ReadInt32();
            var item = ItemIO.Receive(reader, true);

            // Fixed-size array, index off the wire — see HandleSyncDiskRemove.
            if (slot < 0 || slot >= DriveBayEntity.DiskSlotCount)
                return;

            DriveBayEntity sbe = null;
            if (Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity)
                && entity is DriveBayEntity blockEntity)
            {
                sbe = blockEntity;
                if (Main.netMode == NetmodeID.Server)
                {
                    // The Drive Bay UI closes itself beyond this distance and is the only thing
                    // that sends this packet, so requiring it costs no legitimate player anything.
                    if (!SenderIsAtBlock(whoAmI, sbe.Position))
                    {
                        RefuseInsert(mod, whoAmI, sbe, item, StorageOperationFailure.NotAtDriveBay);
                        return;
                    }

                    // The GUID on this item came off the wire, and every client is told every
                    // disk's GUID, so naming one proves nothing about whose disk it is.
                    var insertedDisk = item.ModItem as StorageDiskBase;
                    if (insertedDisk != null && !SenderMayClaimDisk(whoAmI, insertedDisk.DiskId))
                    {
                        RefuseInsert(mod, whoAmI, sbe, item, StorageOperationFailure.DiskClaimRefused);
                        return;
                    }

                    // InsertDisk assigns the GUID and registers the disk in StorageWorldSystem
                    // so clients can retrieve disk data by the correct GUID via RequestDiskData.
                    if (!sbe.InsertDisk(item, slot))
                    {
                        // The slot filled before this packet arrived.
                        RefuseInsert(mod, whoAmI, sbe, item, StorageOperationFailure.DriveBaySlotUnavailable);
                        return;
                    }
                }
                else
                {
                    // Clients receive the GUID-bearing item directly from the server.
                    sbe.DiskSlots[slot] = item;
                    sbe.RefreshVisualState(sbe.IsConnected);
                }
            }

            if (Main.netMode == NetmodeID.Server)
            {
                // Relay to ALL clients including the original sender so every client receives
                // the server-registered GUID for this disk.
                Item slotItem = sbe?.DiskSlots[slot] ?? item;
                var packet = mod.GetPacket();
                packet.Write((byte)PacketType.SyncDiskInsert);
                packet.Write(entityId);
                packet.Write(slot);
                ItemIO.Send(slotItem, packet, true);
                packet.Send(-1, -1);
            }
        }

        private static void HandleSyncDiskRemove(Mod mod, BinaryReader reader, int whoAmI)
        {
            int entityId = reader.ReadInt32();
            int slot = reader.ReadInt32();
            bool routeToInventory = reader.ReadBoolean();

            // The slot index comes off the wire. DiskSlots is a fixed array, so an out-of-range
            // value throws rather than doing anything useful.
            if (slot < 0 || slot >= DriveBayEntity.DiskSlotCount
                || !Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity)
                || entity is not DriveBayEntity sbe)
                return;

            sbe.EnsureSlotsInitialized();

            if (Main.netMode != NetmodeID.Server)
            {
                // The relay. The sender is included in it, because it no longer clears its own slot.
                sbe.DiskSlots[slot] = new Item();
                sbe.DiskSlots[slot].TurnToAir();
                sbe.RefreshVisualState(sbe.IsConnected);
                return;
            }

            // Clearing a bay slot destroys the disk item while its stored contents live on orphaned.
            // Refusing costs the sender nothing: it still has no copy of the disk, because only the
            // server ever takes one out.
            if (!SenderIsAtBlock(whoAmI, sbe.Position))
            {
                SendSyncDriveBay(mod, sbe, whoAmI);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NotAtDriveBay);
                return;
            }

            var removedDisk = sbe.DiskSlots[slot];
            if (removedDisk == null || removedDisk.IsAir)
                return;

            var removedDiskId = GetDiskIdInSlot(sbe, slot);

            sbe.DiskSlots[slot] = new Item();
            sbe.DiskSlots[slot].TurnToAir();

            DropOrphanedDiskData(removedDiskId);
            SendReturnItemToClient(mod, whoAmI, removedDisk, routeToInventory);

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncDiskRemove);
            packet.Write(entityId);
            packet.Write(slot);
            packet.Write(routeToInventory);
            packet.Send(-1, -1);
        }

        private static Guid GetDiskIdInSlot(DriveBayEntity bay, int slot)
        {
            var slotItem = bay.DiskSlots[slot];
            if (slotItem == null || slotItem.IsAir || slotItem.ModItem is not StorageDiskBase disk)
                return Guid.Empty;

            return disk.DiskId;
        }

        // A disk that leaves a bay holding nothing leaves an entry behind that nothing will ever
        // remove, and every storage operation snapshots every entry — so a forged insert/remove
        // loop grew a per-operation cost as well as the world save. An empty entry is safe to drop:
        // it is a GUID and a tier, and the tier is re-read off the disk item on the next insert.
        // Internal because singleplayer takes a disk out of a bay without a packet, so the UI calls
        // this directly. Left only on the server path, empty entries accumulated in a singleplayer
        // world until the next load purged them.
        internal static void DropOrphanedDiskData(Guid diskId)
        {
            if (diskId == Guid.Empty)
                return;

            bool anotherBayHoldsDisk = IsDiskGuidInAnyDriveBay(diskId);
            StorageWorldSystem.Instance?.PruneEmptyDiskData(diskId, anotherBayHoldsDisk);
        }

        private static bool IsDiskGuidInAnyDriveBay(Guid diskId)
        {
            foreach (var kvp in TileEntity.ByID)
            {
                if (kvp.Value is not DriveBayEntity bay)
                    continue;

                foreach (var slotItem in bay.DiskSlots)
                {
                    if (slotItem != null && !slotItem.IsAir
                        && slotItem.ModItem is StorageDiskBase bayDisk && bayDisk.DiskId == diskId)
                        return true;
                }
            }

            return false;
        }

        // ─── Station Slot Sync (CraftingCore) ───────────────────────────

        public static void SendSyncStationInsert(Mod mod, int entityId, int slot, Item stationItem)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncStationInsert);
            packet.Write(entityId);
            packet.Write(slot);
            ItemIO.Send(stationItem, packet, true);
            packet.Send();
        }

        // routeToInventory says where the server should put the station it takes out, the same as
        // SendSyncDiskRemove. The client no longer takes the item itself: two players clicking the
        // same slot each kept a copy, because the server cleared the slot without asking whether it
        // still held anything.
        public static void SendSyncStationRemove(Mod mod, int entityId, int slot,
            bool routeToInventory = true)
        {
            if (Main.netMode == NetmodeID.SinglePlayer)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncStationRemove);
            packet.Write(entityId);
            packet.Write(slot);
            packet.Write(routeToInventory);
            packet.Send();
        }

        private static void HandleSyncStationInsert(Mod mod, BinaryReader reader, int whoAmI)
        {
            int entityId = reader.ReadInt32();
            int slot = reader.ReadInt32();
            var item = ItemIO.Receive(reader, true);

            // Fixed-size array, index off the wire — the same guard the disk slots carry.
            if (slot < 0 || slot >= CraftingCoreEntity.StationSlotCount)
                return;

            Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity);
            var cce = entity as CraftingCoreEntity;

            if (Main.netMode != NetmodeID.Server)
            {
                if (cce != null)
                {
                    cce.EnsureSlotsInitialized();
                    cce.StationSlots[slot] = item;
                }
                return;
            }

            // The sender has already moved the item into its own copy of the core, so every refusal
            // below hands it back. Overwriting an occupied slot used to destroy whatever another
            // player had put there a moment earlier.
            if (cce == null)
            {
                RefuseStationInsert(mod, whoAmI, null, item, StorageOperationFailure.CraftingCoreNotFound);
                return;
            }

            if (!SenderIsAtBlock(whoAmI, cce.Position))
            {
                RefuseStationInsert(mod, whoAmI, cce, item, StorageOperationFailure.NotAtCraftingCore);
                return;
            }

            cce.EnsureSlotsInitialized();
            if (!cce.InsertStation(item, slot))
            {
                RefuseStationInsert(mod, whoAmI, cce, item, StorageOperationFailure.CraftingCoreSlotUnavailable);
                return;
            }

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncStationInsert);
            packet.Write(entityId);
            packet.Write(slot);
            ItemIO.Send(cce.StationSlots[slot], packet, true);
            packet.Send(-1, whoAmI);
        }

        private static void HandleSyncStationRemove(Mod mod, BinaryReader reader, int whoAmI)
        {
            int entityId = reader.ReadInt32();
            int slot = reader.ReadInt32();
            bool routeToInventory = reader.ReadBoolean();

            // Fixed-size array, index off the wire — see HandleSyncStationInsert.
            if (slot < 0 || slot >= CraftingCoreEntity.StationSlotCount
                || !Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity)
                || entity is not CraftingCoreEntity cce)
                return;

            cce.EnsureSlotsInitialized();

            if (Main.netMode != NetmodeID.Server)
            {
                // The relay. The sender is included in it, because it no longer clears its own slot.
                cce.StationSlots[slot] = new Item();
                cce.StationSlots[slot].TurnToAir();
                return;
            }

            if (!SenderIsAtBlock(whoAmI, cce.Position))
            {
                SendSyncCraftingCore(mod, cce, whoAmI);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NotAtCraftingCore);
                return;
            }

            // Already empty: another player's removal got here first, and that player has the item.
            var removed = cce.RemoveStation(slot);
            if (removed.IsAir)
                return;

            SendReturnItemToClient(mod, whoAmI, removed, routeToInventory);

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncStationRemove);
            packet.Write(entityId);
            packet.Write(slot);
            packet.Write(routeToInventory);
            packet.Send(-1, -1);
        }

        // Turn away a station insert without costing the sender the item. Mirrors RefuseInsert:
        // correct the sender's copy of the core, say why, and hand the item back - but only an item
        // that could have been a station, so a forged packet cannot be used to conjure anything else.
        private static void RefuseStationInsert(Mod mod, int toClient, CraftingCoreEntity core, Item item,
            StorageOperationFailure failure)
        {
            if (core != null)
                SendSyncCraftingCore(mod, core, toClient);

            RefuseOperation(mod, toClient, failure);

            if (!CraftingCoreEntity.IsValidStation(item))
                return;

            SendReturnItemToClient(mod, toClient, item);
        }

        public static void SendSyncCraftingCore(Mod mod, CraftingCoreEntity core, int toClient = -1)
        {
            if (Main.netMode != NetmodeID.Server) return;
            core.EnsureSlotsInitialized();
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncCraftingCore);
            packet.Write(core.ID);
            for (int i = 0; i < CraftingCoreEntity.StationSlotCount; i++)
                ItemIO.Send(core.StationSlots[i] ?? new Item(), packet, true);
            packet.Send(toClient);
        }

        private static void HandleSyncCraftingCore(BinaryReader reader)
        {
            // Server → client only, for the same reason as HandleSyncDriveBay.
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int entityId = reader.ReadInt32();
            var items = new Item[CraftingCoreEntity.StationSlotCount];
            for (int i = 0; i < items.Length; i++)
                items[i] = ItemIO.Receive(reader, true);

            // Written into the existing entity rather than replacing it, so an open Crafting Core
            // panel holding a reference to it sees the correction.
            if (Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity)
                && entity is CraftingCoreEntity cce)
            {
                cce.EnsureSlotsInitialized();
                for (int i = 0; i < items.Length; i++)
                    cce.StationSlots[i] = items[i];
            }
        }

        // ─── Storage Item Operations ────────────────────────────────────

        public static void SendDepositItem(Mod mod, int terminalEntityId, Item item)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.DepositItem);
            packet.Write(terminalEntityId);
            ItemIO.Send(item, packet, true);
            packet.Send();
        }

        public static void SendWithdrawItem(Mod mod, int terminalEntityId, int itemType, int count, int prefix, bool shift = false)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.WithdrawItem);
            packet.Write(terminalEntityId);
            packet.Write(itemType);
            packet.Write(count);
            packet.Write(prefix);
            packet.Write(shift);
            packet.Send();
        }

        public static void SendWithdrawItemByModData(Mod mod, int terminalEntityId, TagCompound modData, bool shift = false)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.WithdrawItemByModData);
            packet.Write(terminalEntityId);
            TagIO.Write(modData, packet);
            packet.Write(shift);
            packet.Send();
        }

        public static void SendWithdrawItemByFullItemTag(Mod mod, int terminalEntityId, TagCompound fullItemTag, bool shift = false)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.WithdrawItemByFullItemTag);
            packet.Write(terminalEntityId);
            TagIO.Write(fullItemTag, packet);
            packet.Write(shift);
            packet.Send();
        }

        private static void HandleWithdrawItemByFullItemTag(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            var fullItemTag = TagIO.Read(reader);
            bool shift = reader.ReadBoolean();

            if (Main.netMode != NetmodeID.Server)
                return;

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
                return;

            DBG($"HandleWithdrawItemByFullItemTag: from={whoAmI} terminal={terminalEntityId} disks=[{string.Join(", ", diskIds.Select(g => g.ToString()[..8]))}]");
            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);
            var extracted = StorageWorldSystem.Instance.ExtractItemWithFullItemTag(diskIds, fullItemTag);
            DBG($"  ExtractItemWithFullItemTag result: type={extracted.type} stack={extracted.stack} isAir={extracted.IsAir}");

            var resultPacket = mod.GetPacket();
            resultPacket.Write((byte)PacketType.WithdrawItemResult);
            ItemIO.Send(extracted, resultPacket, true);
            resultPacket.Write(shift);
            resultPacket.Send(whoAmI);

            var withdrawFailure = extracted.IsAir
                ? StorageOperationFailure.NothingWithdrawn
                : StorageOperationFailure.None;
            EndTrackingAndRespond(mod, whoAmI, withdrawFailure, diskIds);
        }

        private static void HandleWithdrawItemByModData(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            var modData = TagIO.Read(reader);
            bool shift = reader.ReadBoolean();

            if (Main.netMode != NetmodeID.Server)
                return;

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
                return;

            DBG($"HandleWithdrawItemByModData: from={whoAmI} terminal={terminalEntityId} disks=[{string.Join(", ", diskIds.Select(g => g.ToString()[..8]))}]");
            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);
            var extracted = StorageWorldSystem.Instance.ExtractItemWithModData(diskIds, modData);
            DBG($"  ExtractItemWithModData result: type={extracted.type} stack={extracted.stack} isAir={extracted.IsAir}");

            var resultPacket = mod.GetPacket();
            resultPacket.Write((byte)PacketType.WithdrawItemResult);
            ItemIO.Send(extracted, resultPacket, true);
            resultPacket.Write(shift);
            resultPacket.Send(whoAmI);

            var withdrawFailure = extracted.IsAir
                ? StorageOperationFailure.NothingWithdrawn
                : StorageOperationFailure.None;
            EndTrackingAndRespond(mod, whoAmI, withdrawFailure, diskIds);
        }

        private static void HandleDepositItem(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            var item = ItemIO.Receive(reader, true);

            if (Main.netMode != NetmodeID.Server)
                return;

            // The client emptied the slot or the cursor before sending (StoragePlayerSystem's
            // shift-click deposit and TerminalUIState's cursor deposit both do), so a refusal that
            // kept the item would destroy it. Returned before the reason is sent, because
            // TryResolveOperableTerminal has already spoken by the time it returns false.
            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
            {
                SendReturnItemToClient(mod, whoAmI, item);
                return;
            }

            DBG($"HandleDepositItem: from={whoAmI} item={item.type}x{item.stack} terminal={terminalEntityId}");
            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);
            int leftover = StorageWorldSystem.Instance.InsertItem(diskIds, item);
            DBG($"  InsertItem result: leftover={leftover}");

            // Built before item.stack is overwritten with the leftover below.
            var outcome = new DepositOutcome(item.stack, leftover);

            if (outcome.NeedsReturn)
            {
                item.stack = outcome.Leftover;
                SendReturnItemToClient(mod, whoAmI, item);
            }

            var depositFailure = outcome.AnyDeposited
                ? StorageOperationFailure.None
                : StorageOperationFailure.NothingDeposited;
            EndTrackingAndRespond(mod, whoAmI, depositFailure, diskIds);
        }

        // Client → server: deposit one item into the network of the Terminal at terminalPos.
        // Used for the "nearby, no Terminal open" case — the server (not the client) resolves the
        // network and range-checks the player, so client-sent disk GUIDs are never trusted here.
        public static void SendDepositItemAtPosition(Mod mod, Point16 terminalPos, Item item)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.DepositItemAtPosition);
            packet.Write(terminalPos.X);
            packet.Write(terminalPos.Y);
            ItemIO.Send(item, packet, true);
            packet.Send();
        }

        private static void HandleDepositItemAtPosition(Mod mod, BinaryReader reader, int whoAmI)
        {
            short tx = reader.ReadInt16();
            short ty = reader.ReadInt16();
            var item = ItemIO.Receive(reader, true);

            if (Main.netMode != NetmodeID.Server)
                return;

            var terminalPos = new Point16(tx, ty);

            // Every failure path returns the item to the client so it can never vanish.
            if (!TileEntity.ByPosition.TryGetValue(terminalPos, out var entity) || entity is not TerminalEntity)
            {
                SendReturnItemToClient(mod, whoAmI, item);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoTerminalFound);
                return;
            }

            if (!SenderIsAtBlock(whoAmI, terminalPos))
            {
                SendReturnItemToClient(mod, whoAmI, item);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageInRange);
                return;
            }

            var diskIds = StorageNetwork.GetAllConnectedDiskIds(terminalPos);
            if (diskIds.Count == 0)
            {
                SendReturnItemToClient(mod, whoAmI, item);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageConnected);
                return;
            }

            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);
            int leftover = StorageWorldSystem.Instance.InsertItem(diskIds, item);

            // Built before item.stack becomes the leftover — see HandleDepositItem.
            var outcome = new DepositOutcome(item.stack, leftover);

            if (outcome.NeedsReturn)
            {
                item.stack = outcome.Leftover;
                SendReturnItemToClient(mod, whoAmI, item);
            }

            var depositFailure = outcome.AnyDeposited
                ? StorageOperationFailure.None
                : StorageOperationFailure.NothingDeposited;
            EndTrackingAndRespond(mod, whoAmI, depositFailure, diskIds);
        }

        // Server → client: return an item to the player's inventory with full fidelity (mod data
        // preserved). Used when a deposit is rejected or only partially accepted. Reuses the
        // WithdrawItemResult route (shift=true) so modded items keep their data.
        private static void SendReturnItemToClient(Mod mod, int toClient, Item item,
            bool routeToInventory = true)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.WithdrawItemResult);
            ItemIO.Send(item, packet, true);
            // shift=true routes into the inventory and falls back to the cursor; false puts it
            // straight on the cursor, which is what a plain click on a Drive Bay slot expects.
            packet.Write(routeToInventory);
            packet.Send(toClient);
        }

        private static void HandleWithdrawItem(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            int itemType = reader.ReadInt32();
            int count = reader.ReadInt32();
            int prefix = reader.ReadInt32();
            bool shift = reader.ReadBoolean();

            if (Main.netMode != NetmodeID.Server)
                return;

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
                return;

            DBG($"HandleWithdrawItem: from={whoAmI} type={itemType} count={count} prefix={prefix} terminal={terminalEntityId}");
            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);
            var extracted = StorageWorldSystem.Instance.ExtractItem(diskIds, itemType, count, prefix);
            DBG($"  ExtractItem result: type={extracted.type} stack={extracted.stack} isAir={extracted.IsAir}");

            // Send the extracted item back to the requesting client to place on cursor or in inventory
            var resultPacket = mod.GetPacket();
            resultPacket.Write((byte)PacketType.WithdrawItemResult);
            ItemIO.Send(extracted, resultPacket, true);
            resultPacket.Write(shift);
            resultPacket.Send(whoAmI);

            var withdrawFailure = extracted.IsAir
                ? StorageOperationFailure.NothingWithdrawn
                : StorageOperationFailure.None;
            EndTrackingAndRespond(mod, whoAmI, withdrawFailure, diskIds);
        }

        private static void HandleWithdrawItemResult(BinaryReader reader)
        {
            // Server → client only. Main.LocalPlayer on a dedicated server is the dummy player.
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            var item = ItemIO.Receive(reader, true);
            bool shift = reader.ReadBoolean();

            if (item.IsAir) return;

            DeliverItemToLocalPlayer(item, preferInventory: shift);
        }

        // Puts an item the server handed back into the player's inventory or cursor without ever
        // overwriting an unrelated cursor stack or discarding a leftover. Anything that still does
        // not fit waits in a client-side queue and is retried as room appears, so a withdrawal
        // result arriving while the cursor/inventory is occupied can no longer destroy the item.
        internal static void DeliverItemToLocalPlayer(Item item, bool preferInventory)
        {
            if (item == null || item.IsAir)
                return;

            var player = Main.LocalPlayer;

            if (preferInventory)
            {
                item = player.GetItem(player.whoAmI, item, GetItemSettings.InventoryEntityToPlayerInventorySettings);
                if (!item.IsAir)
                    GiveLeftoverToCursorOrQueue(item);
                return;
            }

            if (Main.mouseItem == null || Main.mouseItem.IsAir)
            {
                Main.mouseItem = item;
                return;
            }

            if (Main.mouseItem.type == item.type && Main.mouseItem.prefix == item.prefix
                && Main.mouseItem.stack < Main.mouseItem.maxStack)
            {
                int canMerge = Math.Min(item.stack, Main.mouseItem.maxStack - Main.mouseItem.stack);
                Main.mouseItem.stack += canMerge;
                item.stack -= canMerge;
                if (item.stack <= 0)
                    return;
            }

            var leftover = player.GetItem(player.whoAmI, item, GetItemSettings.InventoryEntityToPlayerInventorySettings);
            if (leftover != null && !leftover.IsAir)
                QueueUnplacedClientItem(leftover);
        }

        private static void GiveLeftoverToCursorOrQueue(Item item)
        {
            if (item == null || item.IsAir)
                return;

            if (Main.mouseItem == null || Main.mouseItem.IsAir)
            {
                Main.mouseItem = item;
                return;
            }

            if (Main.mouseItem.type == item.type && Main.mouseItem.prefix == item.prefix
                && Main.mouseItem.stack < Main.mouseItem.maxStack)
            {
                int canMerge = Math.Min(item.stack, Main.mouseItem.maxStack - Main.mouseItem.stack);
                Main.mouseItem.stack += canMerge;
                item.stack -= canMerge;
                if (item.stack <= 0)
                    return;
            }

            QueueUnplacedClientItem(item);
        }

        private static readonly List<Item> PendingClientItems = new();

        private static void QueueUnplacedClientItem(Item item)
        {
            if (item != null && !item.IsAir)
                PendingClientItems.Add(item);
        }

        internal static void DeliverPendingClientItems()
        {
            if (Main.netMode != NetmodeID.MultiplayerClient || Main.gameMenu || PendingClientItems.Count == 0)
                return;

            var player = Main.LocalPlayer;
            if (player == null)
                return;

            for (int i = PendingClientItems.Count - 1; i >= 0; i--)
            {
                var item = PendingClientItems[i];
                if (item == null || item.IsAir)
                {
                    PendingClientItems.RemoveAt(i);
                    continue;
                }

                var leftover = player.GetItem(player.whoAmI, item,
                    GetItemSettings.InventoryEntityToPlayerInventorySettings);
                if (leftover == null || leftover.IsAir)
                    PendingClientItems.RemoveAt(i);
                else
                    PendingClientItems[i] = leftover;
            }
        }

        internal static void ClearPendingClientItems()
        {
            if (PendingClientItems.Count > 0)
                PendingClientItems.Clear();
        }

        // ─── Crafting ───────────────────────────────────────────────────

        public static void SendCraftRequest(Mod mod, int terminalEntityId, int recipeItemType,
            int craftAmount, bool cleanCraft, bool craftToInventory, int recipeIndex)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.CraftRequest);
            packet.Write(terminalEntityId);
            packet.Write(recipeItemType);
            packet.Write(recipeIndex);
            packet.Write(craftAmount);
            packet.Write(cleanCraft);
            packet.Write(craftToInventory);
            packet.Send();
        }

        private static void HandleCraftRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            int recipeItemType = reader.ReadInt32();
            int recipeIndex = reader.ReadInt32();
            int craftAmount = reader.ReadInt32();
            bool cleanCraft = reader.ReadBoolean();
            bool craftToInventory = reader.ReadBoolean();

            if (Main.netMode != NetmodeID.Server)
                return;

            var previousResearchHook = RecipeResolver.ResearchedItemTypes;
            RecipeResolver.ResearchedItemTypes = () =>
                RecipeCacheSystem.ResearchedTypesForPlayer(Main.player[whoAmI]);
            try
            {
            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out var terminal, out var diskIds))
                return;

            // Stations and conditions used to travel on this packet, which let a client claim any
            // crafting station in the game and spend the network's materials on a recipe it has no
            // station for. They come from the Crafting Cores around the named Terminal, which is
            // something only the server can establish — the same reason the disk list is gone.
            var (stations, conditions) = StorageNetwork.GetAllStationsAndConditions(terminal.Position);

            // Server re-resolves so existing stock of the target item is ignored — the client
            // explicitly requested new crafts. When the client locked a specific recipe variant
            // (recipeIndex >= 0), force exactly that recipe; otherwise auto-select the best one.
            var plan = recipeIndex >= 0 && recipeIndex < Recipe.numRecipes
                ? RecipeResolver.ResolveRecipe(Main.recipe[recipeIndex], craftAmount, diskIds, stations, conditions)
                : RecipeResolver.ResolveForceCraft(recipeItemType, craftAmount, diskIds, stations, conditions);
            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);

            // Pre-check: block the craft if neither storage nor player inventory has room.
            // This prevents consuming ingredients with nowhere to put the result. The verdict
            // comes from GetCraftFailure so the panel's copy of these guards cannot drift.
            bool planIsFeasible = plan != null && plan.IsFeasible;

            var resultPreview = new Item();
            if (planIsFeasible)
            {
                resultPreview.SetDefaults(plan.FinalItemType);
                resultPreview.stack = plan.FinalItemCount;
            }

            var player = Main.player[whoAmI];
            bool playerHasRoomForResult = planIsFeasible && PlayerHasRoomFor(player, resultPreview);
            bool storageHasRoomForResult = planIsFeasible && !craftToInventory
                && StorageWorldSystem.Instance.HasRoomFor(diskIds, resultPreview);

            var craftFailure = StorageOperationFailures.GetCraftFailure(planIsFeasible,
                craftToInventory, playerHasRoomForResult, storageHasRoomForResult);

            if (StorageOperationFailures.IsSuccess(craftFailure))
            {
                var result = RecipeResolver.ExecutePlan(plan, diskIds, cleanCraft);
                if (result.IsAir)
                {
                    craftFailure = StorageOperationFailure.CraftCostingNoLongerHolds;
                }
                else if (craftToInventory)
                {
                    // Send entire result to client's inventory.
                    SendGiveItemToClient(mod, whoAmI, result);
                }
                else
                {
                    int leftover = StorageWorldSystem.Instance.InsertItem(diskIds, result);
                    if (leftover > 0)
                    {
                        // Storage is full — send the remainder to the client so it
                        // can add it to its own inventory directly. Calling GetItem
                        // server-side does not reliably sync to the client.
                        result.stack = leftover;
                        SendGiveItemToClient(mod, whoAmI, result);
                    }
                }

                SendCraftCompleted(mod, whoAmI);
            }

            EndTrackingAndRespond(mod, whoAmI, craftFailure, diskIds);
            }
            finally
            {
                RecipeResolver.ResearchedItemTypes = previousResearchHook;
            }
        }

        private static void SendCraftCompleted(Mod mod, int toClient)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.CraftCompleted);
            packet.Send(toClient);
        }

        private static void HandleCraftCompleted(BinaryReader reader)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            // Only the server's acknowledgement of an executed craft plays the pickup sound; the
            // request leaving the client is not evidence that the craft happened.
            SoundEngine.PlaySound(SoundID.Grab);
        }

        // ─── DiskData Sync ──────────────────────────────────────────────

        // Client requests DiskData for a set of disk IDs (sent when opening Terminal).
        private static void DBG(string msg)
        {
            var path = Requisition.DebugLogPath;
            if (path == null) return;
            try
            {
                using var fs = new System.IO.FileStream(path, System.IO.FileMode.Append, System.IO.FileAccess.Write, System.IO.FileShare.ReadWrite);
                using var sw = new System.IO.StreamWriter(fs);
                sw.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}][net={Main.netMode}] {msg}");
            }
            catch { /* never let logging crash packet handling */ }
        }

        // The packet names the block whose disks are wanted, not the disk GUIDs. A Drive Bay asks
        // about its own disks; a Terminal asks about its network's. Either way the server serves
        // only what that block actually holds, so a GUID read off someone else's bay traffic cannot
        // be used to dump a disk sitting in a chest.
        public static void SendRequestDiskData(Mod mod, int blockEntityId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            DBG($"SendRequestDiskData: asking about block entity {blockEntityId}");

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.RequestDiskData);
            packet.Write(blockEntityId);
            packet.Send();
        }

        // Deliberately not range-checked. DriveBayEntity.NetReceive asks for every bay it is told
        // about, and a bay need not be anywhere near a Terminal — gating this on proximity would
        // leave distant bays' status lights blank.
        private static void HandleRequestDiskData(Mod mod, BinaryReader reader, int whoAmI)
        {
            int blockEntityId = reader.ReadInt32();

            if (Main.netMode != NetmodeID.Server)
                return;

            if (!TileEntity.ByID.TryGetValue(blockEntityId, out var entity))
                return;

            // GetInsertedDiskIds registers any disk missing from world storage as a side effect,
            // which is what the old EnsureDisksRegistered sweep over every bay in the world existed
            // to do. Naming the block turns that sweep into one lookup.
            List<Guid> diskIds = entity switch
            {
                DriveBayEntity bay => bay.GetInsertedDiskIds(),
                TerminalEntity terminal => StorageNetwork.GetAllConnectedDiskIds(terminal.Position),
                _ => null,
            };

            if (diskIds == null || diskIds.Count == 0)
                return;

            DBG($"HandleRequestDiskData: block {blockEntityId} for whoAmI={whoAmI} holds {diskIds.Count} disks");
            SendDiskDataToClient(mod, diskIds, whoAmI);
        }

        // ─── Chunked Disk Packet Helper ────────────────────────────────

        // Sends a single disk's SyncDiskData, automatically chunking if the
        // serialized payload exceeds tModLoader's 65,535-byte packet limit.
        private static void SendDiskPacket(Mod mod, DiskData data, int seqNum,
            int toClient = -1, int ignoreClient = -1)
        {
            byte[] payload;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                data.WriteNet(bw);
                payload = ms.ToArray();
            }

            // 40 bytes of overhead: PacketType + count + seqNum + tModLoader framing.
            if (payload.Length + 40 <= 65000)
            {
                var packet = mod.GetPacket();
                packet.Write((byte)PacketType.SyncDiskData);
                packet.Write(1); // count
                packet.Write(seqNum);
                packet.BaseStream.Write(payload, 0, payload.Length);
                packet.Send(toClient, ignoreClient);
            }
            else
            {
                // Chunk the payload into pieces that fit in a single packet.
                // Header per chunk: PacketType(1) + diskId(16) + seqNum(4) + chunkIdx(2)
                //                   + totalChunks(2) + dataLength(4) = 29 bytes + tML framing.
                const int chunkDataSize = 50000;
                int totalChunks = (payload.Length + chunkDataSize - 1) / chunkDataSize;
                var diskId = data.DiskId;

                DBG($"SendDiskPacket: disk {diskId.ToString()[..8]} payload={payload.Length} bytes, splitting into {totalChunks} chunks");

                for (int i = 0; i < totalChunks; i++)
                {
                    int offset = i * chunkDataSize;
                    int length = Math.Min(chunkDataSize, payload.Length - offset);

                    var packet = mod.GetPacket();
                    packet.Write((byte)PacketType.SyncDiskDataChunked);
                    packet.Write(diskId.ToByteArray());
                    packet.Write(seqNum);
                    packet.Write((ushort)i);
                    packet.Write((ushort)totalChunks);
                    packet.Write(length);
                    packet.Write(payload, offset, length);
                    packet.Send(toClient, ignoreClient);
                }
            }
        }

        private class ChunkBuffer
        {
            public int SeqNum;
            public ushort TotalChunks;
            public byte[][] Chunks;
            public int Received;
        }

        private static readonly Dictionary<Guid, ChunkBuffer> _chunkBuffers = new();

        private static void HandleSyncDiskDataChunked(BinaryReader reader)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            var diskId = new Guid(reader.ReadBytes(16));
            int seqNum = reader.ReadInt32();
            ushort chunkIndex = reader.ReadUInt16();
            ushort totalChunks = reader.ReadUInt16();
            int dataLength = reader.ReadInt32();

            // ReadBytes allocates the whole length before reading it, so this is the same
            // allocate-from-a-lie shape as a list capacity. The sender writes 50,000-byte chunks.
            if (!WireCount.FitsInOnePacket(dataLength, 1))
                return;

            byte[] data = reader.ReadBytes(dataLength);

            // Checked before the buffer below is sized from totalChunks, not after: the same
            // check-before-you-allocate rule the count bounds exist for.
            if (totalChunks == 0 || chunkIndex >= totalChunks)
                return;

            if (!_chunkBuffers.TryGetValue(diskId, out var buf) || buf.SeqNum != seqNum)
            {
                buf = new ChunkBuffer
                {
                    SeqNum = seqNum,
                    TotalChunks = totalChunks,
                    Chunks = new byte[totalChunks][],
                    Received = 0
                };
                _chunkBuffers[diskId] = buf;
            }

            // The buffer may have been sized by an earlier packet claiming a different total.
            if (chunkIndex >= buf.TotalChunks)
                return;

            // Counting a chunk that already arrived would let a repeat stand in for one still
            // missing, and the reassembly below would then read a null chunk.
            if (buf.Chunks[chunkIndex] != null)
                return;

            buf.Chunks[chunkIndex] = data;
            buf.Received++;

            if (buf.Received == buf.TotalChunks)
            {
                using var ms = new MemoryStream();
                for (int i = 0; i < buf.TotalChunks; i++)
                    ms.Write(buf.Chunks[i], 0, buf.Chunks[i].Length);
                ms.Position = 0;

                using var br = new BinaryReader(ms);
                var diskData = DiskData.ReadNet(br);
                if (diskData == null)
                {
                    _chunkBuffers.Remove(diskId);
                    return;
                }

                var sys = StorageWorldSystem.Instance;
                if (seqNum < sys.GetDiskSeqNum(diskId))
                {
                    _chunkBuffers.Remove(diskId);
                    return;
                }

                sys.ApplyDiskDataFromNetwork(diskData);
                sys.SetDiskSeqNum(diskId, seqNum);

                _chunkBuffers.Remove(diskId);
                RefreshAllDriveBays();
                DBG($"HandleSyncDiskDataChunked: reassembled {totalChunks} chunks for disk {diskId.ToString()[..8]} seq={seqNum}");
            }
            else
            {
                DBG($"HandleSyncDiskDataChunked: buffered chunk {chunkIndex + 1}/{totalChunks} for disk {diskId.ToString()[..8]}");
            }
        }

        // Server sends DiskData for specific disks to a specific client.
        private static void SendDiskDataToClient(Mod mod, List<Guid> diskIds, int toClient)
        {
            var sys = StorageWorldSystem.Instance;
            var dataToSend = new List<DiskData>();
            foreach (var id in diskIds)
            {
                var data = sys.GetDiskData(id);
                DBG($"  SendDiskDataToClient: GetDiskData({id.ToString()[..8]}) = {(data == null ? "NULL" : $"tier={data.Tier} used={data.UsedStacks}")}");
                if (data != null)
                    dataToSend.Add(data);
            }

            DBG($"  SendDiskDataToClient: sending {dataToSend.Count} disks to client {toClient}");

            foreach (var data in dataToSend)
                SendDiskPacket(mod, data, sys.GetDiskSeqNum(data.DiskId), toClient);
        }

        // Broadcasts DiskData for the given disk IDs to all clients.
        public static void BroadcastDiskData(Mod mod, List<Guid> diskIds, int ignoreClient)
        {
            if (Main.netMode != NetmodeID.Server)
                return;

            var sys = StorageWorldSystem.Instance;
            var dataToSend = new List<DiskData>();
            foreach (var id in diskIds)
            {
                var data = sys.GetDiskData(id);
                if (data != null)
                    dataToSend.Add(data);
            }

            if (dataToSend.Count == 0)
                return;

            DBG($"BroadcastDiskData: {dataToSend.Count} disks ignoreClient={ignoreClient}");

            foreach (var data in dataToSend)
                SendDiskPacket(mod, data, sys.GetDiskSeqNum(data.DiskId), -1, ignoreClient);
        }

        private static void HandleSyncDiskData(BinaryReader reader)
        {
            // Server-authoritative state arriving from a client is not a correction, it is a forgery.
            // ApplyDiskDataFromNetwork guards itself, but SetDiskSeqNum and RefreshAllDriveBays below
            // would still run for whatever GUIDs the packet named.
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            try
            {
                int count = reader.ReadInt32();
                int seqNum = reader.ReadInt32();
                var sys = StorageWorldSystem.Instance;
                for (int i = 0; i < count; i++)
                {
                    var data = DiskData.ReadNet(reader);
                    // Break rather than return: the disks already applied still need the refresh.
                    if (data == null)
                        break;

                    // A full snapshot older than what this client already applied must not rewind it.
                    if (seqNum < sys.GetDiskSeqNum(data.DiskId))
                        continue;

                    sys.ApplyDiskDataFromNetwork(data);
                    sys.SetDiskSeqNum(data.DiskId, seqNum);
                }
                RefreshAllDriveBays();
                DBG($"HandleSyncDiskData: applied {count} disk(s) seq={seqNum}");
            }
            catch (Exception ex)
            {
                DBG($"HandleSyncDiskData: EXCEPTION {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void RefreshAllDriveBays()
        {
            foreach (var kvp in TileEntity.ByID)
            {
                if (kvp.Value is DriveBayEntity bay)
                    bay.RefreshVisualState(StorageNetwork.HasTerminalNearby(bay.Position));
            }
        }

        // ─── Full DriveBay Sync ─────────────────────────────────────

        private static void HandleSyncDriveBay(Mod mod, BinaryReader reader, int whoAmI)
        {
            // Server → client only. Without this a client could rewrite all 40 slots of any bay.
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int entityId = reader.ReadInt32();
            if (Terraria.DataStructures.TileEntity.ByID.TryGetValue(entityId, out var entity)
                && entity is DriveBayEntity sbe)
            {
                for (int i = 0; i < DriveBayEntity.DiskSlotCount; i++)
                {
                    sbe.DiskSlots[i] = ItemIO.Receive(reader, true);
                }

                sbe.RefreshVisualState(StorageNetwork.HasTerminalNearby(sbe.Position));
            }
        }

        // ─── Disk Archive ───────────────────────────────────────────────

        // Client requests the server to archive the disk at the given inventory slot.
        // The GUID is included so the server can look it up in StorageWorldSystem without
        // relying on a fully-synced copy of the player's inventory mod data.
        public static void SendArchiveDiskRequest(Mod mod, int slot, Guid diskId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ArchiveDiskRequest);
            packet.Write(slot);
            packet.Write(diskId.ToByteArray());
            packet.Send();
        }

        private static void HandleArchiveDiskRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int slot = reader.ReadInt32();
            var diskId = new Guid(reader.ReadBytes(16));

            if (Main.netMode != NetmodeID.Server)
                return;

            // whoAmI, never an index off the wire: the sender is the only player whose inventory
            // this may read, and an out-of-range value would index Netplay.Clients and throw.
            // The sender's own inventory slot is the authorization here — no network is named, so
            // there is nothing else to check. The GUID must be the one on the disk actually held in
            // that slot: archiving whatever GUID the packet named would hand the sender any disk's
            // contents and erase it for everyone else.
            var player = Main.player[whoAmI];
            if (slot < 0 || slot >= player.inventory.Length
                || player.inventory[slot] is not { IsAir: false } invItem
                || invItem.ModItem is not StorageDiskBase disk
                || disk.DiskId != diskId)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskNotInSlot);
                return;
            }

            // Extract items from world storage and embed them in the disk item.
            var items = StorageWorldSystem.Instance.ArchiveDisk(diskId);
            disk.DiskId = Guid.Empty;
            disk.IsArchived = true;
            disk.ArchivedItems = items;

            // Broadcast the GUID removal to all clients so their _allDiskData stays in sync.
            SendSyncRemoveDiskData(mod, diskId);

            // Send the updated disk item back to the requesting client.
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ArchiveDiskResult);
            packet.Write(slot);
            ItemIO.Send(invItem, packet, true);
            packet.Send(whoAmI);
        }

        public static void SendSyncRemoveDiskData(Mod mod, Guid diskId)
        {
            if (Main.netMode != NetmodeID.Server) return;
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncRemoveDiskData);
            packet.Write(diskId.ToByteArray());
            packet.Send(); // broadcast to all clients
        }

        private static void HandleSyncRemoveDiskData(BinaryReader reader)
        {
            var diskId = new Guid(reader.ReadBytes(16));
            if (Main.netMode != NetmodeID.MultiplayerClient) return;
            StorageWorldSystem.Instance?.RemoveDiskData(diskId);
            StorageWorldSystem.Instance?.RemoveDiskSeqNum(diskId);
        }

        private static void HandleArchiveDiskResult(BinaryReader reader)
        {
            int slot = reader.ReadInt32();
            var item = ItemIO.Receive(reader, true);

            if (Main.netMode == NetmodeID.MultiplayerClient)
                Main.LocalPlayer.inventory[slot] = item;
        }

        // ─── Disk Recovery ──────────────────────────────────────────────

        // Client asks the server to remap oldGuid→newId in StorageWorldSystem
        // (dupe-safe recovery: old GUID is deleted so the original disk becomes empty).
        // repDiskOldId is the replacement disk's previous GUID (Guid.Empty if blank).
        public static void SendRestoreDiskRequest(Mod mod, Guid oldGuid, Guid repDiskOldId, Guid newId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.RestoreDiskRequest);
            packet.Write(oldGuid.ToByteArray());
            packet.Write(repDiskOldId.ToByteArray());
            packet.Write(newId.ToByteArray());
            packet.Send();
        }

        private static void HandleRestoreDiskRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            var oldGuid      = new Guid(reader.ReadBytes(16));
            var repDiskOldId = new Guid(reader.ReadBytes(16));
            var newId        = new Guid(reader.ReadBytes(16));

            if (Main.netMode != NetmodeID.Server) return;

            var sys = StorageWorldSystem.Instance;
            if (sys == null) return;

            // RemapDiskData moves a disk's entire contents to a caller-chosen GUID, so this has to
            // establish two things the packet cannot: that the sender really holds the replacement
            // disk, and that the disk being recovered is genuinely lost. Without the second check a
            // player holding any blank disk could name someone else's live disk and take it.
            if (!PlayerHoldsDisk(whoAmI, repDiskOldId))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskRecoveryRefused);
                return;
            }

            // The recovery list shows every non-empty disk, not only lost ones, so a player may
            // legitimately pick one whose physical disk still exists — as long as it is their own.
            // Remapping a GUID that lives in someone else's inventory or in a Drive Bay is the
            // theft case, and that is what this refuses.
            if (IsDiskGuidInUse(oldGuid) && !PlayerHoldsDisk(whoAmI, oldGuid))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskRecoveryRefused);
                return;
            }

            if (newId == Guid.Empty || sys.GetDiskData(newId) != null)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskRecoveryRefused);
                return;
            }

            // The replacement must be blank. RemapDiskData below moves the recovered disk's data to
            // newId; if the replacement already owned non-empty data it would be stranded under
            // repDiskOldId with no item pointing at it - a phantom disk. A client that skipped the
            // UI check must not be able to orphan data, so the server refuses a non-blank replacement.
            if (repDiskOldId != Guid.Empty)
            {
                var existing = sys.GetDiskData(repDiskOldId);
                if (existing != null && existing.UsedStacks > 0)
                {
                    RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskRecoveryRefused);
                    return;
                }
                if (existing != null)
                {
                    sys.RemoveDiskData(repDiskOldId);
                    SendSyncRemoveDiskData(mod, repDiskOldId);
                }
            }

            sys.RemapDiskData(oldGuid, newId);
            sys.RemoveDiskSeqNum(oldGuid);
            sys.IncrementDiskSeqNum(newId);
            SendSyncRemoveDiskData(mod, oldGuid);
            BroadcastDiskData(mod, new System.Collections.Generic.List<Guid> { newId }, -1);
        }

        // ─── Disk Upgrade ───────────────────────────────────────────────

        // Client asks the server to perform a disk tier upgrade in the given Drive Bay slot.
        public static void SendUpgradeDiskRequest(Mod mod, int terminalEntityId, int bayEntityId,
            int slotIdx, Guid diskId, int optionIdx)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.UpgradeDiskRequest);
            packet.Write(terminalEntityId);
            packet.Write(bayEntityId);
            packet.Write(slotIdx);
            packet.Write(diskId.ToByteArray());
            packet.Write(optionIdx);
            packet.Send();
        }

        private static void HandleUpgradeDiskRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            int bayEntityId      = reader.ReadInt32();
            int slotIdx          = reader.ReadInt32();
            var diskId           = new Guid(reader.ReadBytes(16));
            int optionIdx        = reader.ReadInt32();

            if (Main.netMode != NetmodeID.Server) return;

            var previousResearchHook = RecipeResolver.ResearchedItemTypes;
            RecipeResolver.ResearchedItemTypes = () =>
                RecipeCacheSystem.ResearchedTypesForPlayer(Main.player[whoAmI]);
            try
            {
            // Upgrading is reached from the Terminal's Disks tab, not from the bay, so the sender is
            // authorized against the Terminal — which is also the network the panel counted the
            // materials against. Paying out of the bay's own network, as this used to, spent disks
            // the player was never shown.
            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out var terminal,
                out var networkDiskIds))
                return;

            if (!Terraria.DataStructures.TileEntity.ByID.TryGetValue(bayEntityId, out var entity)
                || entity is not DriveBayEntity bay)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskNotFound);
                return;
            }

            bay.EnsureSlotsInitialized();
            if (slotIdx < 0 || slotIdx >= DriveBayEntity.DiskSlotCount
                || bay.DiskSlots[slotIdx]?.ModItem is not StorageDiskBase disk
                || disk.DiskId != diskId)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DiskNotInSlot);
                return;
            }

            // The bay has to be one the named Terminal actually reaches, or the Terminal check
            // above would authorize an upgrade to a disk in someone else's bay across the world.
            if (!networkDiskIds.Contains(diskId))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.DriveBayNotOnNetwork);
                return;
            }

            var opts = StorageDiskBase.GetUpgradeOptions(disk.Tier);
            if (opts == null || optionIdx < 0 || optionIdx >= opts.Length)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.UpgradeUnavailable);
                return;
            }

            var option   = opts[optionIdx];
            var nextTier = (DiskTier)((int)disk.Tier + 1);
            var sys      = StorageWorldSystem.Instance;

            // Stations and conditions used to come off the wire too — a client could name any
            // station in the game and pay for an upgrade it has no Crafting Core for.
            var (stations, conditions) = StorageNetwork.GetAllStationsAndConditions(terminal.Position);

            sys.BeginModificationTracking(networkDiskIds);

            // Affordability is re-checked here, not trusted from the client: the panel's gate lives
            // on the client only, and storage can change between its check and this packet arriving.
            // TryConsumeMaterials is all-or-nothing, so a shortfall leaves storage untouched.
            if (!RecipeResolver.TryConsumeMaterials(networkDiskIds, option, stations, conditions))
            {
                EndTrackingAndBroadcast(mod);
                RefuseOperation(mod, whoAmI, StorageOperationFailure.MaterialsNoLongerAvailable);
                return;
            }

            // Build upgraded disk item, carry GUID, upgrade tier in world storage.
            var newItem = new Item();
            newItem.SetDefaults(StorageDiskBase.GetItemTypeForTier(nextTier));
            if (newItem.ModItem is StorageDiskBase newDisk)
            {
                newDisk.AssignDiskId(diskId);
                sys.UpgradeDisk(diskId, nextTier);
            }
            bay.DiskSlots[slotIdx] = newItem.Clone();

            // Sync the bay slots and disk data to all clients.
            SendSyncDriveBay(mod, bay);
            EndTrackingAndBroadcast(mod);
            }
            finally
            {
                RecipeResolver.ResearchedItemTypes = previousResearchHook;
            }
        }

        public static void SendSyncDriveBay(Mod mod, DriveBayEntity bay, int toClient = -1)
        {
            if (Main.netMode != NetmodeID.Server) return;
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SyncDriveBay);
            packet.Write(bay.ID);
            for (int i = 0; i < DriveBayEntity.DiskSlotCount; i++)
                ItemIO.Send(bay.DiskSlots[i] ?? new Item(), packet, true);
            packet.Send(toClient);
        }

        // ─── Defragment ─────────────────────────────────────────────────

        public static void SendDefragRequest(Mod mod, int terminalEntityId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.DefragRequest);
            packet.Write(terminalEntityId);
            packet.Send();
        }

        // Defragment moves stacks from later disks into earlier ones, so an arbitrary disk list — in
        // an attacker-chosen order — drained one player's disk into another's. Naming the Terminal
        // instead settles all three of that: the set is the server's, in the server's order, and it
        // cannot repeat a disk, so the quadratic sweep and the self-donor case go with it.
        private static void HandleDefragRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();

            if (Main.netMode != NetmodeID.Server) return;

            var sys = StorageWorldSystem.Instance;
            if (sys == null) return;

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
                return;

            var modified = sys.Defragment(diskIds);
            if (modified.Count == 0)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NothingToDefragment);
                return;
            }

            // Defrag is a rare bulk operation — bump seq nums and broadcast full disk state
            foreach (var id in modified)
                sys.IncrementDiskSeqNum(id);
            BroadcastDiskData(mod, modified, -1);
        }

        // ─── Sync Dispatch ──────────────────────────────────────────────

        // Server → specific client: "put this item in your inventory."
        internal static void SendGiveItemToClient(Mod mod, int toClient, Item item)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.GiveItemToClient);
            // Full ItemIO send: type/stack/prefix alone stripped mod item data and GlobalItem state
            // from crafted results handed straight to the player's inventory.
            ItemIO.Send(item, packet, true);
            packet.Send(toClient);
        }

        // Client-side: server told us to take an item into our inventory.
        private static void HandleGiveItemToClient(BinaryReader reader)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var item = ItemIO.Receive(reader, true);
            if (item.IsAir)
                return;

            DeliverItemToLocalPlayer(item, preferInventory: true);
        }

        // Returns true if the player's main inventory has at least one slot that can accept the item.
        private static bool PlayerHasRoomFor(Player player, Item item)
        {
            for (int i = 0; i < 50; i++)
            {
                var slot = player.inventory[i];
                if (slot.IsAir) return true;
                if (slot.type == item.type && slot.prefix == item.prefix && slot.stack < item.maxStack)
                    return true;
            }
            return false;
        }

        // Ends modification tracking and broadcasts item-level deltas to all clients.
        private static void EndTrackingAndBroadcast(Mod mod)
        {
            var sys = StorageWorldSystem.Instance;
            var (_, deltas, needsFullSync) = sys.EndModificationTrackingWithDeltas();
            if (deltas.Count > 0)
                BroadcastDiskDeltas(mod, deltas);

            BroadcastFullSyncFor(mod, needsFullSync);
        }

        // A disk that changed outside the operation's snapshot has no delta describing it, so the
        // whole disk goes out instead. Correct but heavy, which is the point: an under-scoped
        // BeginModificationTracking costs bandwidth here rather than desynchronising a client.
        private static void BroadcastFullSyncFor(Mod mod, List<Guid> diskIds)
        {
            if (diskIds == null || diskIds.Count == 0)
                return;

            var sys = StorageWorldSystem.Instance;
            foreach (var diskId in diskIds)
            {
                var disk = sys.GetDiskData(diskId);
                if (disk != null)
                    SendDiskPacket(mod, disk, sys.GetDiskSeqNum(diskId));
            }
        }

        // Ends modification tracking, sends OperationResponse to the requester,
        // then broadcasts item-level deltas to all clients.
        // On failure, sends denial + full disk correction packets.
        //
        // Takes the cause rather than a success flag: success is derived from it here and nowhere
        // else, so a caller cannot report a denial that names no reason, or a success that does.
        private static void EndTrackingAndRespond(Mod mod, int toClient,
            StorageOperationFailure failure, List<Guid> requestedDiskIds = null)
        {
            var sys = StorageWorldSystem.Instance;
            var (_, deltas, needsFullSync) = sys.EndModificationTrackingWithDeltas();
            bool success = StorageOperationFailures.IsSuccess(failure);

            if (success && (deltas.Count > 0 || needsFullSync.Count > 0))
            {
                SendOperationResponse(mod, toClient, StorageOperationFailure.None);
                BroadcastDiskDeltas(mod, deltas);
                BroadcastFullSyncFor(mod, needsFullSync);
            }
            else if (!success)
            {
                // Denied: send failure response + full disk corrections
                SendOperationResponse(mod, toClient, failure, requestedDiskIds);
            }
            else
            {
                // Success but no changes (e.g. deposit into a full disk) — still confirm
                SendOperationResponse(mod, toClient, StorageOperationFailure.None);
            }
        }

        // A handler that refuses before it begins modification tracking still owes the client an
        // answer. SendOperationResponse touches no tracking, so these paths respond directly
        // rather than tearing down a tracker that was never started.
        private static void RefuseOperation(Mod mod, int toClient, StorageOperationFailure failure)
        {
            SendOperationResponse(mod, toClient, failure);
        }

        // The one encoding of "may this client act on this network". Every storage packet names the
        // Terminal it was issued from rather than the disks it wants: a disk GUID travels to every
        // client (StorageDiskBase.NetSend sends all 16 bytes) so naming one proves nothing, while
        // the network behind a Terminal is something only the server can resolve. All three
        // refusals answer the sender, and they are the same three HandleDepositItemAtPosition and
        // HandleQuickStackToStorage have always sent for the same three conditions.
        private static bool TryResolveOperableTerminal(Mod mod, int whoAmI, int terminalEntityId,
            out TerminalEntity terminal, out List<Guid> diskIds)
        {
            terminal = null;
            diskIds = null;

            if (!TileEntity.ByID.TryGetValue(terminalEntityId, out var entity)
                || entity is not TerminalEntity namedTerminal)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoTerminalFound);
                return false;
            }

            if (!SenderMayOperateTerminal(whoAmI, namedTerminal))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageInRange);
                return false;
            }

            var connectedDiskIds = StorageNetwork.GetAllConnectedDiskIds(namedTerminal.Position);
            if (connectedDiskIds.Count == 0)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageConnected);
                return false;
            }

            terminal = namedTerminal;
            diskIds = connectedDiskIds;
            return true;
        }

        private static bool SenderMayOperateTerminal(int whoAmI, TerminalEntity terminal)
        {
            bool senderWithinRange = SenderIsAtBlock(whoAmI, terminal.Position);
            bool senderHoldsRemoteTerminal = PlayerHoldsRemoteTerminal(whoAmI);

            return DiskAccess.MayOperateTerminal(senderWithinRange, senderHoldsRemoteTerminal);
        }

        // Measured the way the two UI panels measure it, from the block's stored position rather
        // than its 3x3 centre — see Common/TerminalReach.cs for why the centre was the wrong origin.
        private static bool SenderIsAtBlock(int whoAmI, Point16 blockPosition)
        {
            var player = GetActiveSender(whoAmI);
            if (player == null)
                return false;

            return TerminalReach.IsWithinRange(player.Center.X, player.Center.Y,
                blockPosition.X, blockPosition.Y);
        }

        private static Player GetActiveSender(int whoAmI)
        {
            if (whoAmI < 0 || whoAmI >= Main.player.Length)
                return null;

            var player = Main.player[whoAmI];
            return player != null && player.active ? player : null;
        }

        // The Remote Terminal exists to lift the range rule, so holding one is the second way to be
        // at a Terminal. Which Terminal it is bound to is deliberately not asked: that id is item
        // mod data, and a client writes its own inventory slots to the server, so the stricter
        // question is forgeable at the same cost as this one and refuses nobody it should not.
        private static bool PlayerHoldsRemoteTerminal(int whoAmI)
        {
            var player = GetActiveSender(whoAmI);
            if (player == null)
                return false;

            foreach (var item in player.inventory)
            {
                if (item != null && !item.IsAir && item.ModItem is RemoteTerminal)
                    return true;
            }

            return false;
        }

        // Whether the client that sent a packet may name this disk GUID. Disk GUIDs reach every
        // client (StorageDiskBase.NetSend sends all 16 bytes), so the GUID itself establishes
        // nothing — either no physical disk carries it, or the sender is the one carrying it.
        private static bool SenderMayClaimDisk(int whoAmI, Guid diskId)
        {
            bool diskGuidInUse = IsDiskGuidInUse(diskId);
            bool senderHoldsDisk = PlayerHoldsDisk(whoAmI, diskId);

            return DiskClaim.SenderMayClaim(diskId, diskGuidInUse, senderHoldsDisk);
        }

        // Turn away a disk insert without costing the sender the disk or leaving it believing the
        // insert happened. Both matter: the client puts the disk into its own copy of the bay and
        // empties its cursor before the packet is sent, so a refusal that said nothing would leave
        // that client showing a disk the server does not have, while the disk itself existed nowhere.
        private static void RefuseInsert(Mod mod, int toClient, DriveBayEntity bay, Item item,
            StorageOperationFailure failure)
        {
            if (bay != null)
                SendSyncDriveBay(mod, bay, toClient);

            // The disk coming back and the bay being corrected are what stop the item vanishing;
            // the cause is what stops the player having to guess why. All three travel together so
            // a future refusal cannot pick up two of the three.
            RefuseOperation(mod, toClient, failure);

            // Only ever a Storage Disk. The sender gave one up to send this packet; anything else in
            // that slot was never theirs to be handed back.
            if (item == null || item.IsAir || item.ModItem is not StorageDiskBase)
                return;

            SendReturnItemToClient(mod, toClient, item);
        }

        // True if this player physically holds a Storage Disk carrying that GUID.
        private static bool PlayerHoldsDisk(int whoAmI, Guid diskId)
        {
            if (whoAmI < 0 || whoAmI >= Main.player.Length)
                return false;

            var player = Main.player[whoAmI];
            if (player == null || !player.active)
                return false;

            foreach (var item in player.inventory)
            {
                if (item != null && !item.IsAir
                    && item.ModItem is StorageDiskBase held && held.DiskId == diskId)
                    return true;
            }

            return false;
        }

        // True if some physical disk in the world still carries that GUID — in a Drive Bay slot or
        // in any player's inventory. Recovery only applies to data whose disk is actually lost.
        private static bool IsDiskGuidInUse(Guid diskId)
        {
            if (diskId == Guid.Empty)
                return true;

            if (IsDiskGuidInAnyDriveBay(diskId))
                return true;

            for (int i = 0; i < Main.player.Length; i++)
            {
                if (Main.player[i] != null && Main.player[i].active && PlayerHoldsDisk(i, diskId))
                    return true;
            }

            return false;
        }

        // ─── Delta Sync (Predictive Mode) ──────────────────────────────

        // A delta packet is bounded the same way every other packet is. A disk with a large unique
        // inventory used to put its whole unique list in each delta, which could exceed
        // tModLoader's 65,535-byte packet limit and leave the client stale with no packet at all.
        // Oversized deltas fall back to the already-chunked full disk packet with the same seq.
        private const int MaxDeltaPayloadBytes = 60000;

        // Broadcasts item-level deltas for modified disks to all clients.
        // Called instead of BroadcastDiskData when predictive sync is active. 
        public static void BroadcastDiskDeltas(Mod mod, Dictionary<Guid, DiskDelta> deltas)
        {
            if (Main.netMode != NetmodeID.Server)
                return;

            var sys = StorageWorldSystem.Instance;

            foreach (var kvp in deltas)
            {
                byte[] payload;
                using (var ms = new MemoryStream())
                using (var bw = new BinaryWriter(ms))
                {
                    kvp.Value.WriteNet(bw);
                    bw.Flush();
                    payload = ms.ToArray();
                }

                // Packet type (1) + disk GUID (16) + framing stays under the limit with room.
                if (payload.Length + 21 <= MaxDeltaPayloadBytes)
                {
                    var packet = mod.GetPacket();
                    packet.Write((byte)PacketType.DeltaDiskData);
                    packet.Write(kvp.Key.ToByteArray()); // diskGuid
                    packet.Write(payload);
                    packet.Send(); // broadcast to all clients
                    continue;
                }

                DBG($"BroadcastDiskDeltas: delta for disk {kvp.Key.ToString()[..8]} too large ({payload.Length} bytes), sending full disk seq={kvp.Value.SeqNum}");
                var data = sys?.GetDiskData(kvp.Key);
                if (data != null)
                    SendDiskPacket(mod, data, kvp.Value.SeqNum);
            }
        }

        // Sends an operation response (success/failure) to the requesting client.
        // On failure, also sends full SyncDiskData correction packets for all affected disks.
        public static void SendOperationResponse(Mod mod, int toClient,
            StorageOperationFailure failure, List<Guid> affectedDiskIds = null)
        {
            if (Main.netMode != NetmodeID.Server)
                return;

            bool success = StorageOperationFailures.IsSuccess(failure);

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.OperationResponse);
            packet.Write(success);

            // Appended last and only on a denial, so a success response stays the two bytes it has
            // always been and the cause can never contradict the flag it travels behind.
            if (!success)
                packet.Write((byte)failure);

            packet.Send(toClient);

            // On failure, send full disk state corrections for all affected disks
            if (!success && affectedDiskIds != null)
            {
                var sys = StorageWorldSystem.Instance;
                foreach (var diskId in affectedDiskIds)
                {
                    var data = sys.GetDiskData(diskId);
                    if (data == null) continue;
                    SendDiskPacket(mod, data, sys.GetDiskSeqNum(diskId), toClient);
                }
            }
        }

        private static void HandleDeltaDiskData(BinaryReader reader)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            var diskId = new Guid(reader.ReadBytes(16));
            var delta = DiskDelta.ReadNet(reader);
            var sys = StorageWorldSystem.Instance;

            // Sequence gap check: if the delta's seq is not exactly lastSeen + 1, request full resync
            int lastSeen = sys.GetDiskSeqNum(diskId);
            if (delta.SeqNum <= lastSeen)
            {
                // Duplicate or stale delta; applying it over newer state would rewind the client.
                DBG($"HandleDeltaDiskData: ignored stale delta for disk {diskId.ToString()[..8]} seq={delta.SeqNum}, have {lastSeen}");
                return;
            }
            if (delta.SeqNum != lastSeen + 1)
            {
                DBG($"HandleDeltaDiskData: seq gap for disk {diskId.ToString()[..8]}: expected {lastSeen + 1}, got {delta.SeqNum}. Requesting full sync.");
                SendRequestFullDiskSync(ModContent.GetInstance<Requisition>(), diskId);
                return;
            }

            // Apply the delta to local disk data
            var diskData = sys.GetDiskData(diskId);
            if (diskData == null)
            {
                DBG($"HandleDeltaDiskData: disk {diskId.ToString()[..8]} not found locally, requesting full sync.");
                SendRequestFullDiskSync(ModContent.GetInstance<Requisition>(), diskId);
                return;
            }

            try
            {
                ApplyDeltaToDisk(diskData, delta);
            }
            catch (Exception ex)
            {
                // A malformed/partially applicable delta is repaired from the server's full state
                // rather than left as a silently stale mirror.
                DBG($"HandleDeltaDiskData: apply EXCEPTION {ex.GetType().Name}: {ex.Message}; requesting full sync.");
                SendRequestFullDiskSync(ModContent.GetInstance<Requisition>(), diskId);
                return;
            }

            sys.SetDiskSeqNum(diskId, delta.SeqNum);
            sys.BumpStorageVersion();
            RefreshAllDriveBays();

            DBG($"HandleDeltaDiskData: applied delta seq={delta.SeqNum} to disk {diskId.ToString()[..8]}, {delta.ChangedItems.Count} item changes");
        }

        // Applies a DiskDelta to a local DiskData, modifying item stacks in-place.
        private static void ApplyDeltaToDisk(DiskData disk, DiskDelta delta)
        {
            foreach (var entry in delta.ChangedItems)
            {
                if (entry.NewStack == 0)
                {
                    // Item fully removed — remove all matching stacks
                    disk.Items.RemoveAll(s =>
                        !s.IsUnique && s.ItemType == entry.ItemType && s.PrefixId == entry.PrefixId);
                    continue;
                }

                var matching = new List<StoredItemStack>();
                int currentTotal = 0;
                foreach (var s in disk.Items)
                {
                    if (!s.IsUnique && s.ItemType == entry.ItemType && s.PrefixId == entry.PrefixId)
                    {
                        matching.Add(s);
                        currentTotal += s.Stack;
                    }
                }

                int maxStack = PlainItemCache.Get(entry.ItemType, entry.PrefixId).maxStack;
                if (maxStack < 1) maxStack = 1;

                var counts = new List<int>(matching.Count);
                foreach (var stack in matching)
                    counts.Add(stack.Stack);

                DeltaStackRule.Apply(counts, entry.NewStack, maxStack);

                StoredItemStack template = matching.Count > 0 ? matching[0] : null;
                bool grew = entry.NewStack > currentTotal;

                int shared = Math.Min(counts.Count, matching.Count);
                for (int i = 0; i < shared; i++)
                {
                    matching[i].Stack = counts[i];
                    if (i == 0 && grew && entry.LatestInsertionOrder > 0)
                        matching[i].InsertionOrder = entry.LatestInsertionOrder;
                }

                for (int i = counts.Count; i < matching.Count; i++)
                    disk.Items.Remove(matching[i]);

                for (int i = matching.Count; i < counts.Count; i++)
                {
                    var added = new StoredItemStack
                    {
                        ItemType = entry.ItemType,
                        PrefixId = entry.PrefixId,
                        Stack = counts[i],
                        InsertionOrder = (i == matching.Count && grew && entry.LatestInsertionOrder > 0)
                            ? entry.LatestInsertionOrder
                            : (template?.InsertionOrder ?? 0),
                        ModData = template?.ModData,
                        FullItemTag = template?.FullItemTag
                    };
                    disk.Items.Add(added);
                }
            }

            if (delta.IncludesUniqueItems)
            {
                disk.Items.RemoveAll(s => s.IsUnique);
                disk.Items.AddRange(delta.UniqueItemsAfter);
            }
        }

        private static void HandleOperationResponse(BinaryReader reader)
        {
            // Consumed before the netMode guard, the way every handler in this file consumes its
            // payload before branching. The reader is one stream over the shared connection
            // buffer, so a read this side skips is a byte the next packet inherits.
            bool success = reader.ReadBoolean();

            byte reasonByte = 0;
            var failure = StorageOperationFailure.None;
            if (!success)
            {
                reasonByte = reader.ReadByte();
                failure = StorageOperationFailures.GetFailureFromWireValue(reasonByte);
            }

            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            // On failure, correction packets (SyncDiskData) follow immediately and are
            // handled by HandleSyncDiskData which resets local state.
            DBG($"HandleOperationResponse: success={success} reasonByte={reasonByte} mapped={failure}");

            if (!success)
                StorageOperationReporter.ReportServerDenial(failure);
        }

        public static void SendRequestFullDiskSync(Mod mod, Guid diskId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.RequestFullDiskSync);
            packet.Write(diskId.ToByteArray());
            packet.Send();
        }

        private static void HandleRequestFullDiskSync(Mod mod, BinaryReader reader, int whoAmI)
        {
            var diskId = new Guid(reader.ReadBytes(16));

            if (Main.netMode != NetmodeID.Server) return;

            var sys = StorageWorldSystem.Instance;
            var data = sys.GetDiskData(diskId);
            if (data == null) return;

            // This is the one remaining handler that names a disk by GUID rather than by the block
            // holding it, because a client asks for it after spotting a sequence gap and has only
            // the GUID to go on. Serving it unconditionally hands any disk's whole contents to
            // anyone who names it, which is the read half of the same hole the withdraw handlers
            // had. A disk sitting in a bay is one the client is already told about; one in a chest,
            // a bank or an offline player's inventory is not.
            if (!IsDiskGuidInAnyDriveBay(diskId))
                return;

            // Send full disk state with current sequence number
            int seq = sys.GetDiskSeqNum(diskId);
            SendDiskPacket(mod, data, seq, whoAmI);

            DBG($"HandleRequestFullDiskSync: sent full state for disk {diskId.ToString()[..8]} seq={seq} to client {whoAmI}");
        }

        // ─── Quick Stack ────────────────────────────────────────────────

        public static void SendQuickStackToStorage(Mod mod, Point16 terminalPos, Player player)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            var candidates = new List<(byte slot, Item item)>();
            for (int i = 10; i < 50; i++)
            {
                var item = player.inventory[i];
                if (item.IsAir || item.favorited || item.IsACoin) continue;
                candidates.Add(((byte)i, item));
            }
            if (candidates.Count == 0) return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.QuickStackToStorage);
            packet.Write(terminalPos.X);
            packet.Write(terminalPos.Y);
            packet.Write((byte)candidates.Count);
            foreach (var (slot, item) in candidates)
            {
                packet.Write(slot);
                ItemIO.Send(item, packet, true);
            }
            packet.Send();
        }

        private static void HandleQuickStackToStorage(Mod mod, BinaryReader reader, int whoAmI)
        {
            short tx = reader.ReadInt16();
            short ty = reader.ReadInt16();
            int slotCount = reader.ReadByte();

            var slots = new List<(byte idx, Item item)>(slotCount);
            for (int i = 0; i < slotCount; i++)
            {
                byte idx = reader.ReadByte();
                var item = ItemIO.Receive(reader, true);
                slots.Add((idx, item));
            }

            if (Main.netMode != NetmodeID.Server) return;

            var terminalPos = new Point16(tx, ty);
            if (!TileEntity.ByPosition.TryGetValue(terminalPos, out var entity)
                || entity is not TerminalEntity)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoTerminalFound);
                return;
            }

            // Validate player is within range
            var player = Main.player[whoAmI];
            if (!SenderIsAtBlock(whoAmI, terminalPos))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageInRange);
                return;
            }

            var diskIds = StorageNetwork.GetAllConnectedDiskIds(terminalPos);
            if (diskIds.Count == 0)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageConnected);
                return;
            }

            var existingTypes = StorageWorldSystem.Instance.GetItemCounts(diskIds);

            StorageWorldSystem.Instance.BeginModificationTracking(diskIds);

            var results = new List<(byte slot, int newStack)>();
            bool matchedAnySlot = false;
            bool anyDeposited = false;

            foreach (var (slotIdx, item) in slots)
            {
                if (slotIdx >= player.inventory.Length) continue;

                // Deposit the server's copy of that slot, not the item the packet carried. The
                // packet only says WHICH slot to stack; taking its payload on trust would insert
                // any quantity of any type the network already holds.
                var held = player.inventory[slotIdx];
                if (held == null || held.IsAir) continue;
                if (held.type != item.type) continue;
                if (!existingTypes.ContainsKey(held.type)) continue;

                matchedAnySlot = true;

                // Read the offered count BEFORE the insert, the way HandleDepositItem does: a slot
                // that matched but bounced off a full network still lands in results, so the list's
                // length says only that something was tried, never that anything moved.
                int offered = held.stack;
                int leftover = StorageWorldSystem.Instance.InsertItem(diskIds, held);

                // The server's inventory copy has to reflect what was moved too; otherwise later
                // server-side room checks and quick-stack reads still see the deposited items.
                if (leftover <= 0)
                    held.TurnToAir();
                else
                    held.stack = leftover;

                var outcome = new DepositOutcome(offered, leftover);
                if (outcome.AnyDeposited)
                    anyDeposited = true;

                results.Add((slotIdx, leftover));
            }

            var quickStackFailure = StorageOperationFailures.GetQuickStackFailure(matchedAnySlot, anyDeposited);

            // A slot that matched but bounced off a full network moved nothing, so there is no
            // client state to correct — only a reason to report. This case used to report success
            // and send nothing; sweeping every disk's full contents for it now would turn a
            // spammable button into a resync storm. The nothing-matched case keeps its corrections,
            // which it always sent.
            var disksNeedingCorrection = quickStackFailure == StorageOperationFailure.NothingDeposited
                ? null
                : diskIds;
            EndTrackingAndRespond(mod, whoAmI, quickStackFailure, disksNeedingCorrection);

            if (results.Count > 0)
            {
                var resultPacket = mod.GetPacket();
                resultPacket.Write((byte)PacketType.QuickStackResult);
                resultPacket.Write((byte)results.Count);
                foreach (var (slot, newStack) in results)
                {
                    resultPacket.Write(slot);
                    resultPacket.Write(newStack);
                }
                resultPacket.Send(whoAmI);
            }
        }

        private static void HandleQuickStackResult(BinaryReader reader)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient) return;

            int count = reader.ReadByte();
            var player = Main.LocalPlayer;

            for (int i = 0; i < count; i++)
            {
                byte slotIdx = reader.ReadByte();
                int newStack = reader.ReadInt32();

                if (slotIdx >= 50) continue;

                if (newStack <= 0)
                    player.inventory[slotIdx].TurnToAir();
                else
                    player.inventory[slotIdx].stack = newStack;
            }
        }

        // ─── Extras: Sell Duplicates ────────────────────────────────────

        public static void SendSellDuplicatesRequest(Mod mod, int terminalEntityId, SellOptions options,
            IEnumerable<(int type, int prefix)> favorites)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            options ??= new SellOptions();
            var favList = new List<(int type, int prefix)>();
            if (favorites != null)
                foreach (var fav in favorites)
                {
                    favList.Add(fav);
                    if (favList.Count >= 4096)
                        break;
                }

            byte mask = 0;
            foreach (EquipmentCategory c in options.Included)
            {
                int bit = (int)c;
                if (bit >= 0 && bit < 8)
                    mask |= (byte)(1 << bit);
            }

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SellDuplicatesRequest);
            packet.Write(terminalEntityId);
            packet.Write((byte)options.Mode);
            packet.Write(Math.Clamp(options.KeepCount, 1, 99));
            packet.Write(mask);
            packet.Write((ushort)favList.Count);
            foreach (var (type, prefix) in favList)
            {
                packet.Write(type);
                packet.Write(prefix);
            }
            packet.Send();
        }

        private static void HandleSellDuplicatesRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            byte modeByte = reader.ReadByte();
            int keepCount = reader.ReadInt32();
            byte includeMask = reader.ReadByte();
            ushort favCount = reader.ReadUInt16();

            if (!WireCount.FitsInOnePacket(favCount, 8))
                return;

            var favorites = new HashSet<(int type, int prefix)>();
            for (int i = 0; i < favCount; i++)
                favorites.Add((reader.ReadInt32(), reader.ReadInt32()));

            if (Main.netMode != NetmodeID.Server)
                return;

            if (RequisitionConfig.Instance?.EnableSellDuplicatesTab != true
                || modeByte > (byte)SellMode.ExactMatchesOnly)
            {
                SendSellDuplicatesResult(mod, whoAmI, false, 0, 0);
                return;
            }

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
            {
                SendSellDuplicatesResult(mod, whoAmI, false, 0, 0);
                return;
            }

            var options = new SellOptions
            {
                Mode = (SellMode)modeByte,
                KeepCount = Math.Clamp(keepCount, 1, 99),
            };
            options.Included.Clear();
            foreach (EquipmentCategory c in Enum.GetValues<EquipmentCategory>())
                if ((includeMask & (1 << (int)c)) != 0)
                    options.Included.Add(c);

            var sys = StorageWorldSystem.Instance;
            sys.BeginModificationTracking(diskIds);
            var report = DuplicateSellService.ExecuteAuthoritative(diskIds, options,
                (type, prefix) => favorites.Contains((type, prefix)));

            if (report.ItemsSold > 0)
            {
                sys.BumpStorageVersion();
                BackupSystem.MarkDirty();
            }

            EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);

            if (report.ItemsSold > 0)
                DuplicateSellService.GiveCoinsToClient(mod, whoAmI, report.EarnedCopper);

            SendSellDuplicatesResult(mod, whoAmI, true, report.ItemsSold, report.EarnedCopper);
        }

        private static void SendSellDuplicatesResult(Mod mod, int toClient, bool success,
            int itemsSold, long earnedCopper)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.SellDuplicatesResult);
            packet.Write(success);
            packet.Write(itemsSold);
            packet.Write(earnedCopper);
            packet.Send(toClient);
        }

        private static void HandleSellDuplicatesResult(BinaryReader reader)
        {
            bool success = reader.ReadBoolean();
            int itemsSold = reader.ReadInt32();
            long earnedCopper = reader.ReadInt64();

            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            DuplicateSellService.ApplyServerResult(success, itemsSold, earnedCopper);
        }

        // ─── Extras: Smart Overflow ─────────────────────────────────────

        public static void SendOverflowDepositRequest(Mod mod, int terminalEntityId, Item item)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient || item == null || item.IsAir)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.OverflowDepositRequest);
            packet.Write(terminalEntityId);
            ItemIO.Send(item, packet, true);
            packet.Send();
        }

        private static void HandleOverflowDepositRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            var item = ItemIO.Receive(reader, true);

            if (Main.netMode != NetmodeID.Server)
                return;

            int offered = item?.stack ?? 0;
            if (item == null || item.IsAir || offered <= 0)
                return;
            int originalType = item.type;

            if (RequisitionConfig.Instance?.EnableSmartOverflow != true)
            {
                SendOverflowDepositResult(mod, whoAmI, originalType, offered, 0, item);
                return;
            }

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
            {
                SendOverflowDepositResult(mod, whoAmI, originalType, offered, 0, item);
                return;
            }

            var sys = StorageWorldSystem.Instance;
            sys.BeginModificationTracking(diskIds);
            int leftover = sys.InsertItem(diskIds, item);
            int stored = offered - leftover;

            if (leftover <= 0)
                item.TurnToAir();
            else
                item.stack = leftover;

            var (_, deltas, needsFullSync) = sys.EndModificationTrackingWithDeltas();
            if (deltas.Count > 0)
                BroadcastDiskDeltas(mod, deltas);
            if (needsFullSync.Count > 0)
                BroadcastFullSyncFor(mod, needsFullSync);

            SendOverflowDepositResult(mod, whoAmI, originalType, offered, stored, item);
        }

        private static void SendOverflowDepositResult(Mod mod, int toClient, int itemType,
            int offered, int stored, Item leftover)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.OverflowDepositResult);
            packet.Write(itemType);
            packet.Write(offered);
            packet.Write(stored);
            ItemIO.Send(leftover ?? new Item(), packet, true);
            packet.Send(toClient);
        }

        private static void HandleOverflowDepositResult(BinaryReader reader)
        {
            int itemType = reader.ReadInt32();
            int offered = reader.ReadInt32();
            int stored = reader.ReadInt32();
            var leftover = ItemIO.Receive(reader, true);

            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            Main.LocalPlayer.GetModPlayer<StorageOverflowPlayer>()
                .HandleOverflowResult(itemType, offered, stored, leftover);
        }

        // ─── Extras: Fill Stations from Storage ─────────────────────────

        public static void SendFillStationsRequest(Mod mod, int coreEntityId)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.FillStationsRequest);
            packet.Write(coreEntityId);
            packet.Send();
        }

        private static void HandleFillStationsRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int coreEntityId = reader.ReadInt32();
            if (Main.netMode != NetmodeID.Server)
                return;

            if (!TileEntity.ByID.TryGetValue(coreEntityId, out var entity)
                || entity is not CraftingCoreEntity core)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.CraftingCoreNotFound);
                return;
            }

            if (!SenderIsAtBlock(whoAmI, core.Position))
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NotAtCraftingCore);
                return;
            }

            var player = GetActiveSender(whoAmI);
            if (player == null)
                return;

            var diskIds = StationAutoPopulateService.FindCarriedNetwork(player);
            if (diskIds == null || diskIds.Count == 0)
                diskIds = StationAutoPopulateService.FindNearestTerminalNetwork(core);
            if (diskIds == null || diskIds.Count == 0)
            {
                RefuseOperation(mod, whoAmI, StorageOperationFailure.NoStorageConnected);
                return;
            }

            var sys = StorageWorldSystem.Instance;
            sys.BeginModificationTracking(diskIds);
            int inserted = StationAutoPopulateService.ExecuteForNetwork(core, diskIds);
            SendSyncCraftingCore(mod, core);
            EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.FillStationsResult);
            packet.Write(inserted);
            packet.Send(whoAmI);
        }

        private static void HandleFillStationsResult(BinaryReader reader)
        {
            int inserted = reader.ReadInt32();
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            Main.NewText(inserted > 0
                ? Language.GetTextValue("Mods.TerraStorage.UI.CraftingCore.FillStationsDone", inserted)
                : Language.GetTextValue("Mods.TerraStorage.UI.CraftingCore.FillStationsNone"),
                150, 200, 255);
        }

        // ─── Extras: Unlock Chests from Storage ─────────────────────────

        public static void SendNetworkKeyUnlockRequest(Mod mod, int left, int top)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.NetworkKeyUnlockRequest);
            packet.Write(left);
            packet.Write(top);
            packet.Send();
        }

        private static void HandleNetworkKeyUnlockRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int left = reader.ReadInt32();
            int top = reader.ReadInt32();
            if (Main.netMode != NetmodeID.Server)
                return;

            if (RequisitionConfig.Instance?.EnableNetworkKeyUnlock != true)
                return;

            if (!WorldGen.InWorld(left, top, 2))
                return;

            var tile = Main.tile[left, top];
            if (tile == null)
                return;
            int type = tile.TileType;
            if (!NetworkKeyUnlockGlobalTile.IsContainerType(type)
                || !NetworkKeyUnlockGlobalTile.IsLockedChest(left, top, type))
                return;

            var player = GetActiveSender(whoAmI);
            if (player == null)
                return;

            bool inRange = false;
            for (int dx = 0; dx < 2 && !inRange; dx++)
                for (int dy = 0; dy < 2; dy++)
                    if (player.IsInTileInteractionRange(left + dx, top + dy, TileReachCheckSettings.Simple))
                    {
                        inRange = true;
                        break;
                    }
            if (!inRange)
                return;

            int requiredKey = NetworkKeyUnlockGlobalTile.GetRequiredKey(tile, type);
            if (requiredKey <= ItemID.None || player.HasItem(requiredKey))
                return;

            var diskIds = NetworkKeyUnlockGlobalTile.FindNetworkHoldingKey(player, requiredKey);
            if (diskIds == null)
            {
                SendNetworkKeyUnlockResult(mod, whoAmI, false, requiredKey, left, top);
                return;
            }

            var sys = StorageWorldSystem.Instance;
            sys.BeginModificationTracking(diskIds);
            if (!Chest.Unlock(left, top))
            {
                EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);
                SendNetworkKeyUnlockResult(mod, whoAmI, false, requiredKey, left, top);
                return;
            }

            if (NetworkKeyUnlockGlobalTile.IsKeyConsumed(requiredKey))
                sys.ExtractItem(diskIds, requiredKey, 1);

            EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);
            NetMessage.SendTileSquare(-1, left, top, 2, 2);
            SendNetworkKeyUnlockResult(mod, whoAmI, true, requiredKey, left, top);
        }

        private static void SendNetworkKeyUnlockResult(Mod mod, int toClient, bool success,
            int keyType, int left, int top)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.NetworkKeyUnlockResult);
            packet.Write(success);
            packet.Write(keyType);
            packet.Write(left);
            packet.Write(top);
            packet.Send(toClient);
        }

        private static void HandleNetworkKeyUnlockResult(BinaryReader reader)
        {
            bool success = reader.ReadBoolean();
            int keyType = reader.ReadInt32();
            int left = reader.ReadInt32();
            int top = reader.ReadInt32();

            if (Main.netMode != NetmodeID.MultiplayerClient || !success)
                return;

            if (RequisitionClientConfig.Instance?.EnableChestUnlockMessages == true)
                Main.NewText($"Unlocked with {Lang.GetItemNameValue(keyType)} from storage.",
                    new Color(150, 200, 255));
            SoundEngine.PlaySound(SoundID.Unlock, new Microsoft.Xna.Framework.Vector2((left + 1) * 16f, (top + 1) * 16f));
        }

        // ─── Extras: Research State Sync ────────────────────────────────

        public static void SendResearchSync(Mod mod, IReadOnlyList<int> researchedTypes)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            int count = researchedTypes?.Count ?? 0;
            if (count > ushort.MaxValue || !WireCount.FitsInOnePacket(count, 4))
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ResearchSync);
            packet.Write((ushort)count);
            for (int i = 0; i < count; i++)
                packet.Write(researchedTypes[i]);
            packet.Send();
        }

        private static void HandleResearchSync(BinaryReader reader, int whoAmI)
        {
            int count = reader.ReadUInt16();
            if (!WireCount.FitsInOnePacket(count, 4))
                return;

            var types = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int type = reader.ReadInt32();
                if (type > 0 && type < ItemLoader.ItemCount)
                    types.Add(type);
            }

            if (Main.netMode != NetmodeID.Server)
                return;

            var player = GetActiveSender(whoAmI);
            if (player == null)
                return;

            player.GetModPlayer<StoragePlayerSystem>().ReplaceServerResearchedTypes(types);
        }

        // ─── Extras: Research Duplication ───────────────────────────────

        public static void SendResearchSpawnRequest(Mod mod, int itemType, bool fullStack, bool toCursor)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ResearchSpawnRequest);
            packet.Write(itemType);
            packet.Write(fullStack);
            packet.Write(toCursor);
            packet.Send();
        }

        private static void HandleResearchSpawnRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int itemType = reader.ReadInt32();
            bool fullStack = reader.ReadBoolean();
            bool toCursor = reader.ReadBoolean();

            if (Main.netMode != NetmodeID.Server)
                return;

            var cfg = RequisitionConfig.Instance;
            if (cfg == null || !cfg.EnableResearchDuplication || !Main.GameModeInfo.IsJourneyMode)
            {
                SendResearchSpawnResult(mod, whoAmI, false, toCursor, null);
                return;
            }

            if (itemType <= 0 || itemType >= ItemLoader.ItemCount)
            {
                SendResearchSpawnResult(mod, whoAmI, false, toCursor, null);
                return;
            }

            var player = GetActiveSender(whoAmI);
            if (player == null)
                return;

            var researched = player.GetModPlayer<StoragePlayerSystem>().ServerResearchedTypes;
            var catalog = CreativeItemSacrificesCatalog.Instance;
            if (researched == null || !researched.Contains(itemType)
                || catalog == null
                || !catalog.SacrificeCountNeededByItemId.TryGetValue(itemType, out int needed)
                || needed <= 0)
            {
                SendResearchSpawnResult(mod, whoAmI, false, toCursor, null);
                return;
            }

            var item = new Item();
            item.SetDefaults(itemType);
            if (item.IsAir || item.type != itemType)
            {
                SendResearchSpawnResult(mod, whoAmI, false, toCursor, null);
                return;
            }

            int count = ResearchRule.StackToSpawn(fullStack ? item.maxStack : 1, item.maxStack);
            if (count <= 0)
            {
                SendResearchSpawnResult(mod, whoAmI, false, toCursor, null);
                return;
            }

            item.stack = count;
            SendResearchSpawnResult(mod, whoAmI, true, toCursor, item);
        }

        private static void SendResearchSpawnResult(Mod mod, int toClient, bool success,
            bool toCursor, Item item)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ResearchSpawnResult);
            packet.Write(success);
            packet.Write(toCursor);
            ItemIO.Send(item ?? new Item(), packet, true);
            packet.Send(toClient);
        }

        private static void HandleResearchSpawnResult(BinaryReader reader)
        {
            bool success = reader.ReadBoolean();
            bool toCursor = reader.ReadBoolean();
            var item = ItemIO.Receive(reader, true);

            if (Main.netMode != NetmodeID.MultiplayerClient || !success || item == null || item.IsAir)
                return;

            if (toCursor && (Main.mouseItem == null || Main.mouseItem.IsAir))
                Main.mouseItem = item;
            else
                DeliverItemToLocalPlayer(item, preferInventory: true);
            SoundEngine.PlaySound(SoundID.Grab);
        }

        // ─── Extras: Research from Storage ──────────────────────────────

        public static void SendResearchFromStorageRequest(Mod mod, int terminalEntityId,
            int itemType, int currentCount)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ResearchFromStorageRequest);
            packet.Write(terminalEntityId);
            packet.Write(itemType);
            packet.Write(currentCount);
            packet.Send();
        }

        private static void HandleResearchFromStorageRequest(Mod mod, BinaryReader reader, int whoAmI)
        {
            int terminalEntityId = reader.ReadInt32();
            int itemType = reader.ReadInt32();
            int current = reader.ReadInt32();

            if (Main.netMode != NetmodeID.Server)
                return;

            var cfg = RequisitionConfig.Instance;
            var catalog = CreativeItemSacrificesCatalog.Instance;
            if (cfg == null || !cfg.EnableResearchDuplication || !Main.GameModeInfo.IsJourneyMode
                || catalog == null
                || !catalog.TryGetSacrificeCountCapToUnlockInfiniteItems(itemType, out int needed)
                || needed <= 0 || current < 0 || current >= needed)
            {
                SendResearchFromStorageResult(mod, whoAmI, false, 2, itemType, current);
                return;
            }

            int remaining = ResearchProgressRule.Remaining(current, needed);
            if (remaining <= 0)
            {
                SendResearchFromStorageResult(mod, whoAmI, false, 2, itemType, current);
                return;
            }

            if (!TryResolveOperableTerminal(mod, whoAmI, terminalEntityId, out _, out var diskIds))
            {
                SendResearchFromStorageResult(mod, whoAmI, false, 3, itemType, current);
                return;
            }

            var sys = StorageWorldSystem.Instance;
            if (sys.CountItem(diskIds, itemType) < remaining)
            {
                SendResearchFromStorageResult(mod, whoAmI, false, 1, itemType, current);
                return;
            }

            sys.BeginModificationTracking(diskIds);
            Item extracted = sys.ExtractItem(diskIds, itemType, remaining);
            if (extracted.IsAir || extracted.type != itemType || extracted.stack != remaining)
            {
                if (!extracted.IsAir)
                    sys.InsertItem(diskIds, extracted);
                EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);
                SendResearchFromStorageResult(mod, whoAmI, false, 1, itemType, current);
                return;
            }

            int newCount = Math.Min(needed, current + remaining);
            var player = GetActiveSender(whoAmI);
            player?.GetModPlayer<StoragePlayerSystem>().AddServerResearchedType(itemType);
            EndTrackingAndRespond(mod, whoAmI, StorageOperationFailure.None, diskIds);
            SendResearchFromStorageResult(mod, whoAmI, true, 0, itemType, newCount);
        }

        private static void SendResearchFromStorageResult(Mod mod, int toClient, bool success,
            byte reason, int itemType, int newCount)
        {
            var packet = mod.GetPacket();
            packet.Write((byte)PacketType.ResearchFromStorageResult);
            packet.Write(success);
            packet.Write(reason);
            packet.Write(itemType);
            packet.Write(newCount);
            packet.Send(toClient);
        }

        private static void HandleResearchFromStorageResult(BinaryReader reader)
        {
            bool success = reader.ReadBoolean();
            byte reason = reader.ReadByte();
            int itemType = reader.ReadInt32();
            int newCount = reader.ReadInt32();

            if (Main.netMode != NetmodeID.MultiplayerClient)
                return;

            var sacrifices = Main.LocalPlayer?.creativeTracker?.ItemSacrifices;
            if (success)
            {
                if (sacrifices != null)
                {
                    if (ContentSamples.ItemPersistentIdsByNetIds.TryGetValue(itemType, out string persistentId))
                        sacrifices.SetSacrificeCountDirectly(persistentId, newCount);
                    else
                        sacrifices.RegisterItemSacrifice(itemType,
                            Math.Max(0, newCount - sacrifices.GetSacrificeCount(itemType)));
                }

                SoundEngine.PlaySound(SoundID.Research);
                Main.NewText(Language.GetTextValue("Mods.TerraStorage.UI.Research.Researched",
                    Lang.GetItemNameValue(itemType)), new Color(144, 238, 144));
                ResearchPanel.NotifyServerResearchChanged();
            }
            else if (reason == 1)
            {
                Main.NewText(Language.GetTextValue("Mods.TerraStorage.UI.Research.NotEnough",
                    Lang.GetItemNameValue(itemType)), new Color(255, 165, 0));
            }
        }

    }
}
