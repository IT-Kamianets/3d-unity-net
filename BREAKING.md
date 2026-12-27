# Breaking changes

What games must change when they move to a new version of this package. Newest first. While the package is
`0.x`, a breaking change is a `minor` bump; list it here in the same pull request.

## 0.3.0

Needs Unity 6000.7 or newer. Upgrade the project first, or stay on the previous tag. No API was removed.

## 0.2.0

None that games must act on beyond the dependency note: engine dependencies are now declared in `package.json`.
Behaviour that tightened: client events named `net.*` are dropped by the host (`net.*` is reserved for the
session), and a removed entity id is ignored on clients for two seconds, so do not reuse an id at once.

## 0.1.0

First release; nothing to migrate.
