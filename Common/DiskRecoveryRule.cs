using System;

namespace TerraStorage.Common
{
    // The decisions behind disk recovery, kept free of Terraria so they can be tested. Recovery moves
    // a lost disk's stored data onto a replacement disk item by remapping its GUID. The replacement
    // must be blank: recovery gives it a brand-new GUID holding the recovered data, so anything the
    // replacement already pointed at would be stranded under a GUID no item refers to any more - a
    // phantom in world storage that the recovery list then shows as a recoverable disk with no disk.
    public static class DiskRecoveryRule
    {
        // Whether the replacement disk may receive the recovered data. A disk is blank exactly when it
        // has no GUID yet (Guid.Empty): the moment it is registered it owns a DiskData entry, and
        // recovery onto it would orphan that entry. The UI asks for a blank disk; this is that rule.
        public static bool ReplacementMayReceive(Guid replacementDiskId)
            => replacementDiskId == Guid.Empty;
    }
}
