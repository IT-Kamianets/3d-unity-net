# Changelog

All notable changes to this package are documented in this file. Since 0.2.0 the entries are written by
[Changesets](https://github.com/changesets/changesets) when the release pull request is merged; do not edit
the new sections by hand. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.0.0/) and
the package adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## 0.2.0

Fixes from the November 2026 code review:

- The host drops client events named `net.*`; clients accept them only from the host. `net.gone` cannot be forged by a client.
- Clients raise `PlayerLeft` and drop the leaver's pose when the roster shrinks.
- A removed entity is not brought back by a late snapshot (`GoneSeconds`).
- Leaving while an online host or join is still being made closes the Relay session; a second host or join is refused while one runs; services are checked through `UnityServices.State`.
- The host notices its game dying (`OnServerStopped`, `OnTransportFailure`, returning from pause). The session leaves and destroys its own NetworkManager on destroy.
- Message writers are sized from the data; the host's own name is cleaned; `Started` is set once the start is sent. `[ipv6]:port` addresses are read.
- Engine dependencies are declared in `package.json`, so a registry resolves the whole tree.

## 0.1.0

- `NetSession`: direct and Relay hosting, joining with a version check, roster, ready, start, events, poses, entities.
- `RemoteBody`: eases a shown object toward the last pose or entity state.
