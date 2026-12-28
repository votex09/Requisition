# Releasing

**Rule: `master` always equals the mod that is live on the Steam Workshop — nothing
more, nothing less.** Whatever a subscriber downloads should be reproducible from
`master` at its tip.

## What that means in practice

- `master` advances **only** when a build is shipped to the Workshop. A commit lands on
  `master` at the moment it becomes the live version, not before.
- In-progress work lives on **side branches** (`feat/…`, `fix/…`) and merges into `master`
  **only at release time**. Never merge a feature into `master` while it is still
  unreleased — that would make `master` ahead of live.
- Each release is tagged `vX.Y.Z` (lightweight tag on the `master` commit), matching the
  `build.txt` version. Existing tags: `v0.5.2`, `v0.5.12`, `v0.5.20`, `v0.6.0`.

## Release checklist

1. **Land the change on `master`.** Merge the finished branch(es) into `master`
   (or fast-forward). `master` now holds the code about to go live.
2. **Bump the version** in `build.txt` (`version = X.Y.Z`). Patch bump for fixes, minor
   for features.
3. **Add a `CHANGELOG.md` entry** under `## [X.Y.Z]` in the existing user-facing voice
   (plain prose, no jargon — describe the player-visible effect, not the code).
4. **Localisation.** If the release adds config fields or UI strings, add them to
   `Localization/en-US_Mods.TerraStorage.hjson` (real Label + Tooltip) and the matching
   commented placeholders in `Localization/ru-RU_Mods.TerraStorage.hjson`. tML
   auto-generates stubs on build; replace them with real text.
5. **Verify** before shipping: the mod compiles clean against `tModLoader.dll` and the
   `Tests/` suite passes.
6. **Commit** the bump + changelog + l10n as `votex09` (Conventional Commits).
7. **Tag** the release commit: `git tag vX.Y.Z`.
8. **Build + upload** in tML from `master`: Mod Sources → Requisition → Build+Reload →
   Upload Workshop. The Workshop now matches `master`.
9. **Push** so GitHub matches live: `git push origin master && git push origin vX.Y.Z`.

## Notes

- The Workshop upload is packaged locally by tML and pushed to Steam; it does **not**
  require the git push. The git push only syncs GitHub's `master` to the live state.
- The agent commits as `votex09` but does not push (a guard blocks `git push`); the human
  owner pushes `master` and the tag.
- After shipping, resume feature work on its side branch; `master` stays frozen at the
  live release until the next ship.
