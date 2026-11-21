# Manual test guide — F2 (atomic backups) & F3 (content-keyed favorites)

Both fixes touch live Terraria types (`ModSystem` file I/O and `Recipe`/`Item`), so neither
is covered by the pure `Tests` suite. This is the in-game procedure to verify them by hand.

- Branch: `fix/core-audit-2026-11`
- Commits: **F2** `fd76a1b` (atomic backup write), **F3** `d95d2e4` (favorites keyed by content)
- Full write-up of each defect: [`core-audit-2026-11.md`](core-audit-2026-11.md)

## Build & install the test build

1. Copy the working tree into your tModLoader `ModSources/` folder (e.g.
   `~/.local/share/Steam/steamapps/common/tModLoader/ModSources/TerraStorage/`).
2. Build Requisition in-game (tModLoader → Mods → Build+Reload) or with
   `dotnet build Requisition.csproj -p:BuildMon=true`.
3. Enable Requisition, load a single-player world.

Useful paths (single player):

| What | Where |
| --- | --- |
| Backups for a world | `<saves>/Worlds/<WorldName>_Requisition/backup_0.dat` (`_1`, `_2`) |
| Recipe dump | `<saves>/ts_recipe_dump.txt` (from `/tsdump`) |
| Character file (favorites live here) | `<saves>/Players/<name>.plr` |

In-game commands used below:

- `tsrestore list` — list backup slots + timestamps (server console or `/tsrestore list`).
- `tsrestore <0|1|2>` — restore a slot immediately; prints "Restore failed" on a corrupt file.
- `/tsdump` (stand next to a Terminal) — dump every recipe index → output + ingredients.

---

## F2 — atomic backup write

**What changed:** `Flush` writes `backup_0.dat.tmp`, then `File.Move(..., overwrite: true)`.
A crash or failed write mid-flush leaves the previous `backup_0.dat` intact instead of a
truncated file. Backups rotate on world load (0→1→2); slot 0 is rewritten live every ~10 s
while storage is dirty, and on world unload.

### F2-T1 — backups still work (happy path) — always run

1. Load a world with a few disks holding items.
2. Change storage (insert/remove an item) so slot 0 is marked dirty.
3. Wait ~10 s (or exit to menu — unload flushes).
4. `tsrestore list`.

**Expected:** slot 0 shows a fresh timestamp; slots 1/2 age normally across world loads.
`tsrestore 0` reports a successful restore and Drive Bay reflects the backup.

### F2-T2 — no stray `.tmp` after a normal flush — always run

1. Trigger a flush (F2-T1 step 2-3).
2. List the backup directory.

**Expected:** only `backup_0.dat` (and rotated `_1`/`_2`). No `backup_0.dat.tmp` remains —
it is moved into place, not left behind.

### F2-T3 — a leftover partial `.tmp` is ignored — deterministic

This proves the `.tmp` is never read back as a backup (paths match `backup_N.dat` only).

1. Close the game.
2. In the backup dir, drop a garbage temp file:
   `head -c 200 /dev/urandom > "<saves>/Worlds/<WorldName>_Requisition/backup_0.dat.tmp"`
3. Launch, load the world.
4. `tsrestore list`, then `tsrestore 0`.

**Expected:** no load error; slot 0 shows the real backup's timestamp (not the `.tmp`);
`tsrestore 0` restores cleanly. Trigger a flush (F2-T1) — the `.tmp` is overwritten then
moved away, leaving no leftover.

### F2-T4 — a failed write leaves `backup_0.dat` intact — deterministic

Forces the write to fail and confirms the live backup is never the file being written.

1. Get a known-good slot 0 (note disk/item counts, `tsrestore list` timestamp).
2. Close the game. Make the backup dir read-only:
   `chmod a-w "<saves>/Worlds/<WorldName>_Requisition"`
3. Launch, change storage (dirty slot 0), wait ~10 s so a flush is attempted and fails
   (a `[Requisition] BackupSystem.Flush:` warning is logged).
4. Exit, restore write permission: `chmod u+w "<saves>/Worlds/<WorldName>_Requisition"`.
5. Launch, `tsrestore 0`.

**Expected:** `backup_0.dat` still holds the **pre-change** content and restores cleanly —
the failed flush never truncated it. (Old code truncated slot 0 first, so a failed write
here would have destroyed it.)

### F2-T5 — real crash mid-write — optional / probabilistic stress

The true crash window is a few milliseconds, so this is a stress test, not a gate.

1. Build a large network (many disks, many item types) so the write is slower.
2. Note slot 0 content via `tsrestore 0` into a scratch check.
3. Change storage, then hard-kill the game (`kill -9`, or Alt+F4) repeatedly across many
   trials, aiming at the ~10 s flush.
4. After each restart, `tsrestore list` and `tsrestore 0`.

**Expected:** slot 0 always parses (restore never reports "Restore failed"). Over enough
trials the old code would eventually leave a zero-length/partial `backup_0.dat`; the new
code should never. If you can't reproduce a kill inside the window, F2-T3/T4 are the
authoritative checks.

---

## F3 — favorites keyed by recipe content

**What changed:** favorites persist a stable key (output item + sorted ingredients, each
named by mod+name and stack) instead of a `Main.recipe[]` index, and resolve keys back to
current indices on load. A favorite whose recipe is gone drops out instead of aliasing a
neighbour. Old `favRecipeIdx` saves still load via a fallback.

Favorite recipes by **Alt+click** in the Encyclopedia, the Crafting Tree, or the Favorites
panel.

### F3-T1 — favorites persist across reload (same mod set) — always run

1. Favorite ~5 distinctive recipes (note each output item's name).
2. Save & quit, reload the world.

**Expected:** the same 5 recipes are favorited, correct outputs starred, in the Favorites
panel and Encyclopedia. (Same mod set → indices are stable, so this is the happy path, not
the fix itself.)

### F3-T2 — favorites survive recipe reordering — the actual fix

Needs the recipe list to shift. Easiest: toggle a mod that adds/removes recipes, or move one
in load order.

1. In mod set A, favorite ~5 distinctive recipes; note their output names.
2. `/tsdump` → open `ts_recipe_dump.txt`, note the recipe indices of your favorites.
3. Disable (or enable) a recipe-adding mod, or reorder load order. Reload the world.
4. `/tsdump` again → confirm the indices of those same outputs moved.
5. Open the Favorites panel / Encyclopedia.

**Expected:** your favorites still show the **same output items**, even though their recipe
indices changed. With the old index storage they would alias whatever recipe now sits at the
old index (wrong item starred, wrong ingredient rows).

### F3-T3 — a favorite whose recipe vanished drops out

1. Favorite a recipe that comes from a specific optional mod.
2. Disable that mod, reload.

**Expected:** that one favorite is simply gone (not re-pointed at another recipe). All other
favorites intact. No errors.

### F3-T4 — old index saves still load — needs a pre-fix character

Only testable if you have a character saved on the previous build (v0.5.20), which wrote
`favRecipeIdx` and no keys.

1. On the previous build, favorite some recipes, save & quit.
2. Load that character on this build (same mod set).

**Expected:** the favorites appear (fallback path reads the raw indices). If you have no
pre-fix character, this path is verified by code review only — note it as such.

### F3-T5 — known behavior change (informational)

Two recipes with an identical output **and** identical ingredients now share a single
favorite (first matching index wins). This is rare and the recipes are functionally the
same; confirm it only if you specifically expect them tracked apart.

---

## Results log

| ID | Test | Result (pass/fail/blocked) | Notes |
| --- | --- | --- | --- |
| F2-T1 | backups work | | |
| F2-T2 | no stray .tmp | | |
| F2-T3 | leftover .tmp ignored | | |
| F2-T4 | failed write keeps backup | | |
| F2-T5 | crash mid-write (stress) | | |
| F3-T1 | persist across reload | | |
| F3-T2 | survive reordering | | |
| F3-T3 | vanished recipe drops out | | |
| F3-T4 | old index save loads | | |
| F3-T5 | identical-recipe sharing | | |
