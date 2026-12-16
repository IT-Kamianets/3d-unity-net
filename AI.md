# AI.md: 3d-unity-net (for coding agents)

`com.itkamianets.3d-unity-net` is the multiplayer layer of the IT-Kamianets 3D Engine: a thin wrapper over Netcode
for GameObjects (and Unity Relay through the Multiplayer Services package) for games that build their scenes in
code. No prefabs and no spawned network objects: a game keeps its own scene and exchanges a few messages. It is
product-independent: no game rules. Namespace `ITKamianets.Engine.Net`, assembly `ITKamianets.Engine.Net` (Runtime;
no Editor assembly). Unity 6000.6. Version in `package.json`. Dependencies: `com.unity.netcode.gameobjects`,
`com.unity.services.multiplayer`.

## Public API by file

| File | Public API |
| --- | --- |
| `Runtime/NetSession.cs` | `sealed class NetSession : MonoBehaviour`, the one object a game talks to. Get it with `NetSession.Ensure()` or `NetSession.Instance`; set `GameId`, `GameVersion`, `MaxPlayers`, `LocalName`, `LocalColour`. Hosting and joining: `HostDirect(port = 7777)`, `JoinDirect(address)`, `HostOnlineAsync()`, `JoinOnlineAsync(code)`, `Leave()`. State: `Mode`, `IsOnline`, `IsHost`, `IsClient`, `IsAuthority`, `Connecting`, `Started`, `JoinCode`, `ViaRelay`, `LastError`, `LocalId`, `Seed`, `StartScene`. Roster: `Players`, `Local`, `Find(id)`, `SetReady`, `AllReady`, `StartGame(scene, seed = 0)`; events `RosterChanged`, `GameStarted`, `Disconnected`, `PlayerLeft`. Messages: `Send(name, payload, toHostOnly)`, `SendTo(player, name, payload)`, `On`, `Off`. Poses: `PublishPose`, `TryGetPose`, `Poses`. Entities (host): `PublishEntities`, `RemoveEntity`, `Entities`, events `EntityUpdated`, `EntityGone`. Also `LocalAddress()`, `CreateDetached()` (tests), constants `DefaultPort`, `EntityBatch`, `GoneSeconds`. |
| `Runtime/NetTypes.cs` | `enum NetMode`; `NetPlayer` (`Id`, `Name`, `Colour`, `Ready`); structs `NetPose` (`Position`, `Yaw`, `Speed`, `State`, `A`, `B`) and `NetEntity` (`Id`, `Kind`, `Position`, `Yaw`, `Value`, `State`); `NetHello`; static `NetRules` (`IsReservedEvent`, `StringSize`, `Departed`, `Compatible`, `MajorMinor`, `TryParseAddress`), pure helpers the unit tests cover. |
| `Runtime/NetOnline.cs` | static `NetOnline`: Unity Relay hosting and joining behind `HostOnlineAsync` / `JoinOnlineAsync` (`HostAsync`, `JoinAsync`, `Close`, `Busy`, `Describe`). Call it through `NetSession`. |
| `Runtime/RemoteBody.cs` | `RemoteBody : MonoBehaviour`: eases an object toward the newest `NetPose` or `NetEntity` (`Apply(...)`, `Smoothing`, `SnapDistance`, `Velocity`, `Speed`, `State`, `A`, `B`). |
| `Runtime/ITKamianets.Engine.Net.asmdef` | The Runtime assembly (Netcode, Unity Transport, Collections, Unity Services Core, Authentication, Multiplayer). |
| `Tests/Editor`, `Tests/Runtime` | `NetTests` (pure rules) and `LoopbackTests` (host and client in one process through `CreateDetached`). |

## Usage rules

- The host is the authority. Other players talk only to the host, which passes things on. `IsAuthority` is true
  offline and on the host: put computer riders, enemies, spawns and score behind it so single-player code needs no
  change.
- Offline, `Send`, `PublishPose` and `PublishEntities` do nothing. Do not guard them with `IsOnline` checks.
- Set `GameId`, `GameVersion` and `MaxPlayers` before hosting or joining. A join is refused for another game id, a
  different major.minor version, a full game or a game that has started.
- Events are a name and a string payload (use JSON for more). Client events reach the host, which raises them and
  passes them on; `SendTo` is host only. Subscribe with `On` and unsubscribe with `Off` (in `OnDisable`).
- Poses are for each player's own body, a few times a second; show others with `RemoteBody.Apply`. Entities are
  what the host simulates, about ten times a second; the ids are the game's own.
- Use a game's own `NetSession` fields, never a second `NetworkManager` next to it: the session creates and
  destroys its own.

## Traps

- Event names that start with `net.` are reserved. The host drops them from clients and clients accept them only
  from the host (`NetRules.IsReservedEvent`).
- Online play needs the Unity project linked to a Unity Cloud project and the internet. Without that the call
  fails with a plain message in `LastError` and direct play still works. A second host or join is refused while
  one is being made.
- A removed entity is not brought back by a late snapshot for `GoneSeconds` (2 s): do not reuse an entity id at
  once. `PublishEntities` is sent in batches of `EntityBatch`.
- `CreateDetached()` is only for tests that run a host and a client in one process; games use `Ensure()`.
- Every visible file or folder in this package needs its `.meta` with a unique guid, committed. Create C# files in
  Unity, or copy the guid format by hand and check with `node .release/check-package.mjs`. Never rename a file
  without its `.meta`: references use the guid.

## Verification honesty

CI does not run Unity (no license): C# is not compiled and `Tests/` do not run there. CI checks the changeset,
`package.json`, the `.meta` pairs and the release step. Compile and run the Test Runner (EditMode and PlayMode,
including the loopback tests) in Unity 6000.6 before opening a pull request and say so in it.

## Releasing

Not by hand. Add `.changeset/<topic>.md`; the owner merges; the "chore(release): publish" pull request bumps
`package.json` and writes `CHANGELOG.md`; merging it creates the tag `v<version>` and a GitHub release.
See `AGENTS.md` and `CONTRIBUTING.md`.
