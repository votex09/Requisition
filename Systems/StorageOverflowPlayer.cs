using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using TerraStorage.Content.Items;
using TerraStorage.Content.Tiles;
using TerraStorage.Helpers;
using TerraStorage.Common;

namespace TerraStorage.Systems
{
    // Smart Overflow: when your inventory is full, picked-up items go to your storage network
    // instead of staying on the ground - a void bag that empties into Requisition. The network is
    // whichever Terminal(s) a Remote Terminal in your inventory is bound to.
    //
    // Feature contributed by FallenStar (github.com/FallenStar08), merged from the standalone
    // Requisition Extras addon. Gated by EnableSmartOverflow. In multiplayer the client predicts
    // room from its mirrored disk data and sends the overflow amount to the server; the server
    // resolves the network and inserts it authoritatively, returning anything that did not fit.
    public class StorageOverflowPlayer : ModPlayer
    {
        private readonly List<(int terminalId, List<Guid> diskIds)> _networks = new();
        private List<Point16> _cur = new();
        private List<Point16> _last = new();
        private bool _dirty = true;
        private bool _handlingPickup;
        private uint _lastFullMsg;
        private const uint FULL_MSG_COOLDOWN = 5400; // ~90s

        // Per-item-type cache of "can the bound networks take this?", refreshed on a short timer.
        // ItemSpace/GrabStyle run for every ground item every frame, and HasRoomFor walks each disk's
        // stacks, so we must not call it per frame. The TTL trades a fraction-of-a-second-stale answer
        // for a bounded cost. Cleared on world enter and bounded in size so it cannot grow without end.
        private readonly Dictionary<int, (uint at, bool ok)> _acceptCache = new();
        private const uint ACCEPT_TTL = 20; // frames (~0.33s)
        private const int ACCEPT_CACHE_MAX = 512;

        private bool Enabled =>
            RequisitionConfig.Instance?.EnableSmartOverflow == true
            && Main.netMode != NetmodeID.Server;

        public bool HasActiveStorage => Enabled && _networks.Count > 0;

        // Whether overflow is active AND the bound networks can actually take this item. The pickup
        // suction (StorageOverflowGlobalItem) must gate on this, not just HasActiveStorage: when the
        // network is full, claiming space we cannot fill leaves items hovering at the player's feet
        // forever (OnPickup cannot store them, so they are never removed).
        public bool CanAccept(Item item)
        {
            if (!HasActiveStorage || item == null || item.IsAir)
                return false;

            uint now = Main.GameUpdateCount;
            if (_acceptCache.TryGetValue(item.type, out var e) && now - e.at < ACCEPT_TTL)
                return e.ok;

            bool ok = false;
            foreach (var network in _networks)
            {
                if (StorageWorldSystem.Instance?.HasRoomFor(network.diskIds, item) == true)
                {
                    ok = true;
                    break;
                }
            }
            if (_acceptCache.Count > ACCEPT_CACHE_MAX)
                _acceptCache.Clear();
            _acceptCache[item.type] = (now, ok);
            return ok;
        }

        public override void OnEnterWorld()
        {
            _dirty = true;
            _acceptCache.Clear();
        }

        public override void PostUpdate()
        {
            if (Player.whoAmI != Main.myPlayer)
                return;

            if (!Enabled)
            {
                if (_networks.Count != 0)
                    _networks.Clear();
                return;
            }

            _cur.Clear();
            CollectBoundPositions(Player, _cur);

            if (_dirty || !SamePositions(_cur, _last))
            {
                RebuildNetworks(Player);
                (_last, _cur) = (_cur, _last);
                _dirty = false;
            }
        }

        private static void CollectBoundPositions(Player player, List<Point16> into)
        {
            for (int i = 0; i < player.inventory.Length; i++)
                AddRemote(player.inventory[i], into);
            AddRemote(Main.mouseItem, into);
            AddRemote(player.trashItem, into);
        }

        private static void AddRemote(Item item, List<Point16> into)
        {
            if (item != null && !item.IsAir && item.ModItem is RemoteTerminal remote
                && remote.FindBoundTerminal() is TerminalEntity terminal)
                into.Add(terminal.Position);
        }

        private static bool SamePositions(List<Point16> a, List<Point16> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        private void RebuildNetworks(Player player)
        {
            _networks.Clear();
            var seen = new HashSet<Point16>();
            foreach (var pos in _cur)
            {
                if (!seen.Add(pos))
                    continue;
                if (!TileEntity.ByPosition.TryGetValue(pos, out var entity) || entity is not TerminalEntity terminal)
                    continue;
                var diskIds = StorageNetwork.GetAllConnectedDiskIds(pos);
                if (diskIds is { Count: > 0 })
                    _networks.Add((terminal.ID, diskIds));
            }
        }

        private (int terminalId, List<Guid> diskIds) FindAcceptingNetwork(Item item)
        {
            foreach (var network in _networks)
                if (StorageWorldSystem.Instance?.HasRoomFor(network.diskIds, item) == true)
                    return network;
            return default;
        }

        public override bool OnPickup(Item item)
        {
            if (!HasActiveStorage || item.IsAir || _handlingPickup || IsInstantPickup(item))
                return true;

            _handlingPickup = true;
            try
            {
                // Try the inventory first; whatever does not fit is what we overflow.
                Item leftover = Player.GetItem(
                    Player.whoAmI, item, GetItemSettings.PickupItemFromWorld);

                if (leftover.stack > 0)
                {
                    if (Main.netMode == NetmodeID.MultiplayerClient)
                    {
                        var network = FindAcceptingNetwork(leftover);
                        if (network.diskIds != null)
                        {
                            NetworkHandler.SendOverflowDepositRequest(
                                ModLoader.GetMod("TerraStorage"), network.terminalId, leftover);
                            leftover.TurnToAir();
                        }
                        else if (Main.GameUpdateCount - _lastFullMsg > FULL_MSG_COOLDOWN)
                        {
                            Main.NewText("Storage network is full!", Color.OrangeRed);
                            _lastFullMsg = Main.GameUpdateCount;
                        }
                    }
                    else
                    {
                        bool stored = DepositAll(leftover);
                        if (!stored
                            && Main.GameUpdateCount - _lastFullMsg > FULL_MSG_COOLDOWN)
                        {
                            Main.NewText("Storage network is full!", Color.OrangeRed);
                            _lastFullMsg = Main.GameUpdateCount;
                        }
                        else if (stored)
                        {
                            SoundEngine.PlaySound(SoundID.Grab);
                        }
                    }
                }

                if (leftover.stack <= 0)
                {
                    leftover.TurnToAir();
                    return false; // fully handled: item goes to storage
                }

                // Only part of the stack was placed (inventory filled up) and the network could not
                // take the rest. Player.GetItem copied into the inventory without touching the world
                // item, so `item` still holds the FULL stack. Returning true lets vanilla pick it up
                // again - which would duplicate the units we already moved. Trim the world item to the
                // remainder we could not place, so vanilla re-picks-up only that (and it stays, since
                // the inventory is now full).
                item.stack = leftover.stack;
                return true;
            }
            finally
            {
                _handlingPickup = false;
            }
        }

        // Server response for an overflow deposit. Anything that did not fit is returned to the
        // client and delivered without ever overwriting a cursor stack or discarding a leftover.
        internal void HandleOverflowResult(int itemType, int offered, int stored, Item leftover)
        {
            if (stored > 0)
            {
                var sample = new Item();
                sample.SetDefaults(itemType);
                PopupText.NewText(PopupTextContext.ItemPickupToVoidContainer, sample, stored);
                _acceptCache.Remove(itemType);
                SoundEngine.PlaySound(SoundID.Grab);
            }

            if (leftover != null && !leftover.IsAir)
                NetworkHandler.DeliverItemToLocalPlayer(leftover, preferInventory: true);

            if (stored <= 0)
            {
                if (Main.GameUpdateCount - _lastFullMsg > FULL_MSG_COOLDOWN)
                {
                    Main.NewText("Storage network is full!", Color.OrangeRed);
                    _lastFullMsg = Main.GameUpdateCount;
                }
                _acceptCache[itemType] = (Main.GameUpdateCount, false);
            }
        }

        // Deposits item into each bound network until it is gone. Returns true if all stored.
        private bool DepositAll(Item item)
        {
            int start = item.stack;
            foreach (var network in _networks)
            {
                if (item.stack <= 0)
                    break;
                item.stack = StorageWorldSystem.Instance.InsertItem(network.diskIds, item);
            }

            if (item.stack < start)
            {
                PopupText.NewText(PopupTextContext.ItemPickupToVoidContainer, item,
                    start - item.stack);
                // Space just opened up; drop the cached "cannot accept" so the next pickup of this
                // type re-checks immediately instead of waiting for the TTL.
                _acceptCache.Remove(item.type);
            }
            return item.stack <= 0;
        }

        // Coins, hearts, mana stars and similar go straight to the inventory, never to storage.
        private static bool IsInstantPickup(Item item)
            => (item.type > ItemID.None && item.type < ItemID.Count && ItemID.Sets.IsAPickup[item.type])
               || item.maxStack <= 0;
    }
}
