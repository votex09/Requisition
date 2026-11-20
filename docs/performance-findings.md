# Performance findings (2026-11-20)

Baseline captured with `dotnet run --project Tests -c Release` (the shipped game runs optimised
IL, so Release is the realistic build). The suite's `HotPathBenchmarks` are the source of truth;
this records what the run showed and what changed.

## Hot paths already optimised and guarded (no action needed)

- **Crafting search keystroke** (`FilterRecipes`): parses the search once and uses the pre-parsed
  `ItemSearchHelper.Matches(type, mode, query)` overload; `ItemSearchHelper.Parse` uses the
  ordinal `char` `StartsWith`. A `#`/`@` keystroke allocates ~128 B, not the ~450-570 KB the
  old per-item `Substring` made. Guarded by the search benchmark.
- **`SyncFilteredRecipesIncremental`**: reuses one scratch `Dictionary` + `Clear()` (0 B/call)
  instead of a fresh pre-sized one (was a ~400 KB LOH allocation at 14k recipes). Guarded.
- **Defragment**: the `(type, prefix)` merge index cuts the freeze at the supported maximum
  (40 disks x 2048) from ~257-532 ms to ~27-38 ms. Guarded (see calibration note below).
- **`ModStateMatches`**: compares tag values directly (0 B) instead of wrapping each blob in a
  fresh `TagCompound` (432 B); the shared-tag case short-circuits on `ReferenceEquals`.

## Fixed this pass

- **Defrag speedup floor was build-flaky.** The two ratio checks passed in Debug (~28x) but
  FAILED in Release (~9-14x) against a 15x floor calibrated from a single Debug run. Lowered
  both to 6x - under the worst Release measurement with margin, still ~6x clear of a regression
  to the linear rescan (~1x). Suite is now 872/0 in both Debug and Release (was 870/2 in Release).

## Merged Extras code: no per-frame cost

- The Utilities (Sell) panel calls `DuplicateSellService.Execute` only on the button press, not
  in `DrawSelf`; the draw only wraps a cached report string.
- The remote tooltip (`RemoteTerminalTooltip.ModifyTooltips`) runs on hover and only sums
  `UsedStacks`/`MaxStacks` per disk - no per-item scan.
- Smart overflow runs on pickup; network-key unlock on right-click. All per-action.

## Known per-action cost, acceptable but worth watching

`DuplicateSellService.CollectCandidates` and `StationAutoPopulateService` call `stored.ToItem()`
for every stack on every disk (to read `maxStack`, `createTile`, category flags). On a full
network (40 x 2048 = ~82k stacks) that is ~82k `ToItem()` calls per button press - tens of ms,
fine for a click but the dominant cost of those paths. If a sell or fill ever feels slow, the fix
is to pre-filter on the stored stack (a cached maxStack-by-type lookup to skip stackables) before
`ToItem()`. Not done now: it is a per-action path already within budget, and the real `ToItem`
cost cannot be measured in the headless suite, so the win could not be verified before shipping.

## Not covered by the headless suite

Anything needing `Item`/`DiskData`/`Recipe` (the sell/auto-populate scans, the crafting panel
plumbing) runs only in-game. Those paths are exercised by Ky's in-game tests, not the benchmark.
