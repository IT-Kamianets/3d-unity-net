# Contributing

## Local setup

1. Clone the repository (or embed it in a Unity project: clone it into `Packages/com.itkamianets.3d-unity-net`).
2. Open the project in Unity 6000.6. Run the tests in Window > General > Test Runner (EditMode and PlayMode).
3. `npm ci --prefix .release` (Node.js 24) installs the release toolchain. It lives in the hidden `.release`
   folder, so Unity and the package manifest never see it.

## Scripts

- `node .release/check-package.mjs`: `package.json` is valid and every visible file and folder has its `.meta`
  (and no `.meta` is orphaned). No Unity needed. CI runs it.
- `node .release/release.mjs --dry-run`: the version in `package.json` has a `CHANGELOG.md` section; shows the tag
  and release notes a release would create. Changes nothing.
- `npm run changeset --prefix .release`: add a changeset interactively (or write the file by hand).

## From pull request to release

1. **Branch** from `master` (`fix/<topic>`, `feat/<topic>`). Never commit or push `master`.
2. **Change and test in Unity.** CI cannot compile C# or run the tests (no Unity license).
3. **Add a changeset** (`.changeset/<topic>.md`): the package name, the bump and a summary for game developers.
   A pull request that changes only docs, CI, tests or tooling needs none (`--empty` if CI asks).
   A breaking change also updates `BREAKING.md`.
4. **Open the pull request** and fill in the template. The title is a conventional commit (`fix: ...`).
5. **CI** checks the changeset, `package.json`, the `.meta` files and the release dry run.
6. **Review and merge** (squash). The changesets wait on `master`.
7. **Release pull request.** The Release workflow opens or updates "chore(release): publish": the version bump in
   `package.json` and the new `CHANGELOG.md` section.
8. **Release.** Merging it creates the tag `v<version>` on the merged commit and a GitHub release with that
   section as notes. Games update the tag in their `Packages/manifest.json`.

## Versions

`patch` for fixes, `minor` for new API (and for breaking changes while `0.x`), `major` from `1.0.0`. The tag is
always `v<version>` and always points at a commit whose `package.json` has that version: games pin these tags as
git URLs, so never retag, move or delete one.

## Rules for files

- Every visible file or folder in the package (anything not starting with a dot) needs a `.meta` file with a
  unique guid, committed with it. Unity creates them; create new C# files in Unity.
- Hidden names (`.github`, `.changeset`, `.release`) are ignored by Unity and need no `.meta`.
- Nothing from Node (`node_modules`, lock files) may live outside `.release`.
