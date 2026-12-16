# Multiplayer end-to-end test

`run-mp-test.sh` builds a temporary test copy of Requisition with `MPTestDriver.cs` compiled
into it, starts a dedicated tModLoader server, connects two real tModLoader clients over
loopback, and verifies both clients track the shared storage correctly.

It exercises:

1. Chunked full-disk sync of a large disk (300 unique stacks with large mod data).
2. A pooled-item deposit while a large unique list is unchanged (must stay a small delta).
3. A 600-unit withdrawal across two 500-unit stacks on the same disk.
4. A successful craft, including ingredient/output sync on both clients.
5. A unique-item withdrawal whose delta exceeds the packet limit (falls back to chunked full sync).
6. Defragment merging pre-fragmented duplicate stacks within one disk.
7. Depositing the same item at two different times (10 then 12 Stone) stays one stack.
8. Sell Duplicates: the server removes the spare copies, pays the coins to the requesting client, and both clients see the result.
9. Fill Stations: the Crafting Core pulls a missing station (Furnace) from storage and both clients receive the Core update.
10. Unlock Chests From Storage: a locked chest near the Core is unlocked and its key extracted from the network, synced to both clients.
11. Smart Overflow: a server-authoritative overflow deposit lands in storage and both clients see it.
12. Research sync and duplication (Journey gate exercised): client research state reaches the server and the server grants a full stack.
13. Research from storage: the server extracts the remaining copies and the client's research progress updates.
14. Research as free ingredients: a recipe whose only ingredient is researched (and absent from storage) crafts server-side.

Run from the repository root:

```bash
Tests/Multiplayer/run-mp-test.sh
```

Requirements:

- tModLoader installed (default path can be overridden with `TML_DIR`)
- tModLoader save directory containing at least two `.plr` files (override with
  `TML_SAVE_DIR`, or pass `MPTEST_PLAYER_A` and `MPTEST_PLAYER_B`)
- `gamescope` for headless client windows
- a free TCP port `7777`

The script creates a fresh small world by default. Set `MPTEST_WORLD=/path/to/World.wld` to
copy an existing world instead (faster, but it must not already have blocks near the test
offset; the driver clears world storage and places its own network far from spawn). Set
`MPTEST_DIR` to keep artifacts in a known directory; otherwise a temporary directory is
created. The script exits non-zero and dumps driver/server/client logs on failure.
