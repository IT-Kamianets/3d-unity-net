## What changes for games

<!--
Written for the developers of games that use the package: what they get, what they need to do.
The changeset repeats it in one or two sentences; that text goes into CHANGELOG.md and the GitHub release.
-->

## Migration

<!-- Steps games must take, or "None". A breaking change updates BREAKING.md. -->

None.

## How it was tested

<!-- Unity version, Test Runner (EditMode / PlayMode) result, a scene or game where it was tried. CI does not run Unity. -->

## Checklist

- [ ] A changeset describes the change (`.changeset/<topic>.md`), or this pull request releases nothing (docs, CI, tests only).
- [ ] The code compiles and the tests pass in Unity (CI cannot check it).
- [ ] Every new visible file or folder has its `.meta` (`node .release/check-package.mjs`).
- [ ] `README.md` and `AI.md` are updated where the API changed, and `BREAKING.md` for a breaking change.
