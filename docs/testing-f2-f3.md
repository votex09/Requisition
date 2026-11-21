# Testing the backup and favorites fixes

Two fixes to check by hand in a normal single-player world: **backups** and **favorited
recipes**. Use your `testworld` (or any world you play).

Your folders on this machine:

- Backups: `~/.local/share/Terraria/tModLoader/Worlds/testworld_Requisition/`
- Recipes dump: `~/.local/share/Terraria/tModLoader/ts_recipe_dump.txt`

Build the branch first (tModLoader → Mods → Build+Reload), enable Requisition, load the world.

---

## Backups

The fix: when the game saves a backup, it writes a temp file and then swaps it in, so a crash
partway through can't leave you with a half-written, useless backup.

1. **Backups still get made.** Put an item into a disk, then wait about 10 seconds. In chat
   type `/tsrestore list`. You should see slot 0 with a timestamp from a few seconds ago.
2. **Restore works.** Type `/tsrestore 0`. It should say storage was restored, and your Drive
   Bay should match what was in the backup. No "Restore failed" message.
3. **No junk left behind.** Open the backups folder in your file manager. You should see
   `backup_0.dat` (and maybe `backup_1.dat`, `backup_2.dat`). There should be **no**
   `backup_0.dat.tmp` file sitting there — it gets renamed into place, not left around.
4. **A stray temp file is ignored.** Close the game. In the backups folder, make a junk temp
   file:
   ```
   head -c 200 /dev/urandom > ~/.local/share/Terraria/tModLoader/Worlds/testworld_Requisition/backup_0.dat.tmp
   ```
   Start the game, load the world, type `/tsrestore 0`. It should still restore fine and
   ignore the junk `.tmp`. After you make a change and it saves again (step 1), the `.tmp`
   is gone.

You can't easily test the actual "game crashes mid-save" case by hand — it's a window of a
few milliseconds. Steps 3 and 4 are how you confirm the swap is safe without it.

---

## Favorited recipes

The fix: favorites are saved by *what the recipe makes and what it needs*, not by a recipe
number that shifts when your mod list changes.

To favorite a recipe: **Alt+click** it in the Encyclopedia, the Crafting Tree, or the
Favorites panel.

1. **Favorites stick.** Favorite about five recipes you care about. Note what each one makes.
   Save and quit, then load the world again. The same five should still be favorited and
   starred.
2. **Favorites survive a mod change (this is the real test).**
   - Favorite five recipes and write down what each makes.
   - Type `/tsdump` next to your Terminal. Open `ts_recipe_dump.txt` and find your five
     recipes — note their line numbers (recipe indices).
   - Disable (or enable) a mod that adds recipes, or move one up/down in the mod list.
     Reload the game and world.
   - Type `/tsdump` again. Your five recipes are now at *different* line numbers.
   - Open the Favorites panel. They should still be the **same five items**. With the old
     code they'd point at whatever recipe happened to land on the old numbers — wrong items.
3. **A favorite whose recipe is gone just disappears.** Favorite a recipe from an optional
   mod, then disable that mod and reload. That favorite should be quietly gone, not turned
   into some other recipe. The rest of your favorites are untouched.

If you have a character saved on the old version, load it on this build and confirm its
favorites still show up — that checks the old-save path. Otherwise that part is code-review
only.
