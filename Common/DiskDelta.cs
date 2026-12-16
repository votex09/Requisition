using System;
using System.Collections.Generic;
using System.IO;

namespace TerraStorage.Common
{
    // Represents the item-level changes to a single disk between two points in time.
    // Used by delta sync to send only what changed instead of the entire disk state.
    public class DiskDelta
    {
        //Sequence number for this delta (set by the server on commit).
        public int SeqNum { get; set; }

        // Changed stackable items (no mod data). Each entry is the new total stack count
        // for that item type+prefix on this disk. A NewStack of 0 means the item was fully removed.
        public List<DeltaItemEntry> ChangedItems { get; set; } = new();

        // Complete list of unique (mod-data-bearing) items on this disk after the change.
        // Only meaningful when IncludesUniqueItems is true; ordinary pooled-item operations leave
        // the client's unique stacks untouched instead of re-sending them on every delta.
        public List<StoredItemStack> UniqueItemsAfter { get; set; } = new();

        // Whether UniqueItemsAfter is an authoritative replacement for the disk's unique stacks.
        public bool IncludesUniqueItems { get; set; }

        public void WriteNet(BinaryWriter writer)
        {
            writer.Write(SeqNum);
            writer.Write(ChangedItems.Count);
            foreach (var entry in ChangedItems)
            {
                writer.Write(entry.ItemType);
                writer.Write(entry.PrefixId);
                writer.Write(entry.NewStack);
                writer.Write(entry.LatestInsertionOrder);
            }
            writer.Write(IncludesUniqueItems);
            writer.Write(UniqueItemsAfter.Count);
            foreach (var item in UniqueItemsAfter)
                item.WriteNet(writer);
        }

        public static DiskDelta ReadNet(BinaryReader reader)
        {
            var delta = new DiskDelta
            {
                SeqNum = reader.ReadInt32()
            };

            int changedCount = reader.ReadInt32();
            for (int i = 0; i < changedCount; i++)
            {
                delta.ChangedItems.Add(new DeltaItemEntry
                {
                    ItemType = reader.ReadInt32(),
                    PrefixId = reader.ReadInt32(),
                    NewStack = reader.ReadInt32(),
                    LatestInsertionOrder = reader.ReadInt64()
                });
            }

            delta.IncludesUniqueItems = reader.ReadBoolean();
            int uniqueCount = reader.ReadInt32();
            for (int i = 0; i < uniqueCount; i++)
                delta.UniqueItemsAfter.Add(StoredItemStack.ReadNet(reader));

            return delta;
        }
    }

    // A single item change within a disk delta: the new total count of an item type+prefix.
    public class DeltaItemEntry
    {
        public int ItemType { get; set; }
        public int PrefixId { get; set; }
        //New total stack count on this disk. 0 = item no longer present.
        public int NewStack { get; set; }
        //Newest insertion order among this item's stacks after the change (used when stock grew).
        public long LatestInsertionOrder { get; set; }
    }
}
