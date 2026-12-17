# Changesets

Every pull request that changes what the package ships adds a file here (`.changeset/<topic>.md`). Its
text becomes the changelog entry for developers of games. See `CONTRIBUTING.md`.

```md
---
'com.itkamianets.3d-unity-net': patch
---

`NetSession.StartGame` no longer drops the seed when the host passes zero.
```

`patch` for fixes, `minor` for new API. A breaking change is a `minor` while the package is `0.x` (and
needs a `BREAKING.md` section); `major` only for `1.0.0` or later. Run it with
`npm run changeset --prefix .release` after `npm ci --prefix .release`, or write the file by hand.
