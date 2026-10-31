# 3d-unity-net

A small multiplayer layer over Netcode for GameObjects for games that build their scenes in code. No prefabs, no spawned network objects: each game keeps its own scene and uses a few messages.

### Logic

`NetSession` is the one object a game talks to (`NetSession.Ensure()`; set `GameId`, `GameVersion`, `MaxPlayers`, `LocalName`).

- **Hosting and joining:** `HostDirect()` opens a game on this machine and `JoinDirect("192.168.1.5")` joins it (port 7777). `HostOnlineAsync()` and `JoinOnlineAsync(code)` do the same through Unity Relay with a short code, so no port has to be opened. Online play needs the Unity project linked to a Unity Cloud project; without it the call fails with a plain message and direct play still works.
- **The host is the authority.** Other players talk only to the host, which passes things on. `IsAuthority` is true offline and on the host, so single-player code needs no change: computer riders, enemies, spawns and score belong to whoever has it.
- **Roster:** `Players` (name, colour, ready), `SetReady`, `AllReady`, `StartGame(scene, seed)` (closes the game to newcomers and tells everyone to load the scene with a shared seed). `RosterChanged`, `GameStarted`, `Disconnected`, `PlayerLeft`.
- **Joining is checked:** same game id and same major.minor version, not full, not started.
- **Events:** `Send(name, payload)` / `On(name, handler)`; a client's event reaches the host, which raises it and passes it on. `SendTo` is for the host to one player.
- **Poses:** `PublishPose(NetPose)` a few times a second; others read `TryGetPose(id)` and show it with `RemoteBody` (eases to the newest pose).
- **Entities:** the host calls `PublishEntities(list)` about ten times a second for what it simulates (enemies, computer riders); clients read `Entities` or `EntityUpdated` and `EntityGone`. The ids are the game's own.

Offline, all of these do nothing.

### Status

v0.1: direct and Relay hosting, roster, ready, start, events, poses, entities. 21 unit tests and 3 loopback play tests (host and client in one process: join, ready, start, events, poses, 40 entities in two batches, refusal of a full game, no host).

### Roadmap

- Reconnect after a short drop.
- Late join into a running game.
- Time sync for races.
