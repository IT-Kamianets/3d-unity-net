# 3d-unity-net: agent guide

`IT-Kamianets/3d-unity-net` is the Unity package `com.itkamianets.3d-unity-net` (UPM, git URL install, never
on npm): the multiplayer layer (Netcode for GameObjects, Unity Relay) of the IT-Kamianets 3D Engine (3D ITKP). Read `AI.md` for the API and traps, then
`CONTRIBUTING.md`. Rule order: workspace `../../AGENTS.md`, `../roadmap.md`, `../../app/AGENTS.md` section 12
(the release discipline of `@wawjs` packages, adapted here), then this file.

## Rules

- **Every change reaches `master` through a pull request.** Branch from `master`; never commit or push `master`.
  Local commits while iterating, a pull request when the work is done. Commit messages are plain conventional
  commits, no AI attribution trailer.
- **A pull request that changes shipped files has a changeset** (`.changeset/<topic>.md`, package
  `com.itkamianets.3d-unity-net`, `patch` or `minor`; never `major` before 1.0.0). Shipped: `Runtime/`,
  `Editor/`, `Samples~/`, `Documentation~/`, `package.json`, `README.md`, `AI.md`, `BREAKING.md`, `LICENSE`.
  Not shipped: `Tests/`, `CHANGELOG.md`, `.github/`, `.changeset/`, `.release/`, `AGENTS.md`, `CONTRIBUTING.md`.
  CI fails without it.
- **Never edit by hand** the `version` in `package.json` or the new sections of `CHANGELOG.md`: the release pull
  request does. **Never create a tag or a GitHub release by hand** and never run `.release/release.mjs` without
  `--dry-run`. The owner merges; agents never merge the feature or the release pull request.
- **Tags are `v<version>` and a tag points at a commit whose `package.json` has that version.** The 3D games pin
  these tags in `Packages/manifest.json`; never move, delete or reformat one.
- **Nothing goes to npm.** No `NPM_TOKEN`, no `npm publish`, no provenance.
- **`.meta` rules.** Unity imports every file and folder that is not hidden, and needs a committed `.meta` for each
  (a unique 32 character hex guid). A new visible file or folder without its `.meta` is ignored by Unity in a
  git install. Names that start with a dot (`.github`, `.changeset`, `.release`) are hidden and need none.
  `node .release/check-package.mjs` checks both directions and the guids; CI runs it. Move or rename a file
  together with its `.meta`.
- **The root `package.json` is the UPM manifest.** Keep it free of `scripts`, `devDependencies` and
  `workspaces`. The Node toolchain (Changesets) is in `.release/package.json`; `node_modules` exists only there.
- **Unity cannot run in CI.** Compile and run the Test Runner in Unity 6000.6 yourself, and say in the pull
  request what you ran. Never claim CI verified C#.
- Code style follows the existing files (tabs, `ITKamianets.Engine.Net` namespace). No em dash in any text.

## How a release happens

1. A feature pull request with its changeset is merged to `master` by the owner.
2. The Release workflow (`.github/workflows/release.yml`, `changesets/action`) opens or updates the pull request
   "chore(release): publish": `.release` runs `changeset version`, which raises `package.json` and prepends the
   new section to `CHANGELOG.md`.
3. The owner merges it. The workflow runs again with no changesets left and runs `.release/release.mjs`: it takes
   the `## <version>` section of `CHANGELOG.md` as notes, creates the tag `v<version>` on the merged commit
   only if absent, pushes it and creates the GitHub release only if absent. A rerun is safe ("Run workflow").
4. Games change the tag in their `Packages/manifest.json`. A new repository needs the setting "Allow GitHub
   Actions to create and approve pull requests" and the workflow permission "Read and write".

## Copying this flow to another Unity package repository

Copy `.release/`, `.changeset/`, `.github/workflows/ci.yml`, `.github/workflows/release.yml`,
`.github/dependabot.yml`, `.github/PULL_REQUEST_TEMPLATE.md`, the `.gitignore` additions and the docs, then change
the repository slug (`.changeset/config.json` `repo`, the `if:` of `release.yml`, the README install URL) and the
package name (the changeset example in `.changeset/README.md`, `AI.md`, `AGENTS.md`). Add the `.meta` files of
the new visible files and fix the order of `CHANGELOG.md` (newest section first).
