using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ITKamianets.Engine.Net
{
	/// <summary>
	/// One multiplayer session: who is in it, and the messages between them. A game asks for it with <see cref="Ensure"/>,
	/// fills in <see cref="GameId"/>, <see cref="GameVersion"/> and <see cref="MaxPlayers"/>, and then hosts or joins.
	/// <para>
	/// The host is the authority. Every other player talks only to the host, and the host passes things on. Nothing is spawned
	/// over the network: each game builds its own scene and uses <see cref="Send"/> (events), <see cref="PublishPose"/> (where a
	/// player is) and <see cref="PublishEntities"/> (what the host simulates). Offline, every one of these does nothing and
	/// <see cref="IsAuthority"/> is true, so a game's single-player code path needs no changes.
	/// </para>
	/// </summary>
	public sealed class NetSession : MonoBehaviour
	{
		public const ushort DefaultPort = 7777;
		public const int EntityBatch = 28;

		const string ChannelRoster = "net.roster";
		const string ChannelReady = "net.ready";
		const string ChannelStart = "net.start";
		const string ChannelEvent = "net.evt";
		const string ChannelPose = "net.pose";
		const string ChannelEntities = "net.ents";

		static NetSession _instance;

		static bool _creatingDetached;

		public static NetSession Instance => _instance != null ? _instance : Ensure();

		/// <summary>A session that is not the shared one and owns its own Netcode manager. Only for tests that run a host and a client in one process.</summary>
		public static NetSession CreateDetached()
		{
			_creatingDetached = true;
			try
			{
				var go = new GameObject("NetSession (detached)");
				if (Application.isPlaying) DontDestroyOnLoad(go);
				return go.AddComponent<NetSession>();
			}
			finally
			{
				_creatingDetached = false;
			}
		}

		bool _detached;

		public static NetSession Ensure()
		{
			if (_instance != null) return _instance;
			var existing = FindAnyObjectByType<NetSession>();
			if (existing != null)
			{
				_instance = existing;
				return existing;
			}

			var go = new GameObject("NetSession");
			if (Application.isPlaying) DontDestroyOnLoad(go);
			_instance = go.AddComponent<NetSession>();
			return _instance;
		}

		/// <summary>The game's id (for example <c>hippodrome</c>). Players of different games cannot join each other.</summary>
		public string GameId = "game";
		public string GameVersion = "0.1.0";
		public int MaxPlayers = 4;

		public string LocalName = "Player";
		public int LocalColour;

		public NetMode Mode { get; private set; } = NetMode.Offline;
		public bool IsOnline => Mode != NetMode.Offline;
		public bool IsHost => Mode == NetMode.Host;
		public bool IsClient => Mode == NetMode.Client;
		/// <summary>True when this machine decides the rules: offline or hosting. Computer riders, enemies and score belong to it.</summary>
		public bool IsAuthority => Mode != NetMode.Client;
		public bool Connecting { get; private set; }
		/// <summary>True once the host has started the game; nobody new can join then.</summary>
		public bool Started { get; private set; }
		/// <summary>What the host tells friends to type: <c>ip:port</c> for a direct game or the online code.</summary>
		public string JoinCode { get; private set; } = "";
		public bool ViaRelay { get; private set; }
		public string LastError { get; private set; } = "";
		public ulong LocalId => Mode == NetMode.Offline || _manager == null ? 0UL : _manager.LocalClientId;
		public int Seed { get; private set; }
		public string StartScene { get; private set; } = "";

		readonly List<NetPlayer> _players = new List<NetPlayer>();
		readonly Dictionary<ulong, NetHello> _pending = new Dictionary<ulong, NetHello>();
		readonly Dictionary<string, List<Action<ulong, string>>> _handlers = new Dictionary<string, List<Action<ulong, string>>>();
		readonly Dictionary<ulong, NetPose> _poses = new Dictionary<ulong, NetPose>();
		readonly Dictionary<int, NetEntity> _entities = new Dictionary<int, NetEntity>();
		// Entities the host removed, with the time. Late unreliable snapshots for them are ignored for a while.
		readonly Dictionary<int, float> _gone = new Dictionary<int, float>();
		/// <summary>Seconds a removed entity id stays removed on clients, so a snapshot that was already on its way does not bring it back.</summary>
		public const float GoneSeconds = 2f;

		NetworkManager _manager;
		UnityTransport _transport;
		bool _handlersRegistered;
		bool _ownsManager;
		bool _leaving;

		public IReadOnlyList<NetPlayer> Players => _players;
		public IReadOnlyDictionary<ulong, NetPose> Poses => _poses;
		public IReadOnlyDictionary<int, NetEntity> Entities => _entities;

		/// <summary>The roster changed: someone joined, left, renamed or got ready.</summary>
		public event Action RosterChanged;
		/// <summary>The host started the game. The argument is the scene to load.</summary>
		public event Action<string> GameStarted;
		/// <summary>The connection ended or never came up. The argument says why.</summary>
		public event Action<string> Disconnected;
		/// <summary>Someone other than this machine left while the game is running.</summary>
		public event Action<NetPlayer> PlayerLeft;
		/// <summary>An entity snapshot arrived from the host.</summary>
		public event Action<NetEntity> EntityUpdated;
		public event Action<int> EntityGone;

		void Awake()
		{
			if (_creatingDetached)
			{
				_detached = true;
				return;
			}
			if (_instance != null && _instance != this)
			{
				Destroy(gameObject);
				return;
			}
			_instance = this;
			if (Application.isPlaying) DontDestroyOnLoad(gameObject);
		}

		void OnDestroy()
		{
			// Close the game and take the Netcode manager this session made with it, so nothing keeps running in the background.
			if (Mode != NetMode.Offline) Leave();
			if (_manager != null && _ownsManager && _manager.gameObject != null) Destroy(_manager.gameObject);
			_manager = null;
			_transport = null;
			if (_instance == this) _instance = null;
		}

		void OnApplicationPause(bool paused)
		{
			// A phone that slept may have lost the connection without a callback: check it on the way back.
			if (!paused) CheckAlive();
		}

		void CheckAlive()
		{
			if (Mode == NetMode.Offline || Connecting || _leaving) return;
			if (_manager == null || !_manager.IsListening) Fail(Mode == NetMode.Host ? "The game stopped." : "The connection was lost.");
		}

		public NetPlayer Find(ulong id)
		{
			foreach (var player in _players)
				if (player.Id == id) return player;
			return null;
		}

		public NetPlayer Local => Find(LocalId);

		// ---------------------------------------------------------------- hosting and joining

		/// <summary>Opens a game on this machine that others reach by its address. Returns false and sets <see cref="LastError"/> if it cannot.</summary>
		public bool HostDirect(ushort port = DefaultPort)
		{
			if (!Begin()) return false;
			if (!PrepareManager()) return false;

			_transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
			_manager.NetworkConfig.ConnectionData = Hello();
			Mode = NetMode.Host;
			if (!_manager.StartHost())
			{
				Fail("Could not open the game on port " + port + ".");
				return false;
			}

			JoinCode = LocalAddress() + ":" + port;
			ViaRelay = false;
			StartedAsHost();
			return true;
		}

		/// <summary>Joins a game by the address the host shows (<c>192.168.1.5</c> or <c>192.168.1.5:7777</c>).</summary>
		public bool JoinDirect(string address)
		{
			if (!NetRules.TryParseAddress(address, DefaultPort, out var ip, out var port))
			{
				LastError = "That address does not look right.";
				return false;
			}
			if (!Begin()) return false;
			if (!PrepareManager()) return false;

			_transport.SetConnectionData(ip, port);
			_manager.NetworkConfig.ConnectionData = Hello();
			Mode = NetMode.Client;
			Connecting = true;
			ViaRelay = false;
			JoinCode = ip + ":" + port;
			if (!_manager.StartClient())
			{
				Fail("Could not start connecting.");
				return false;
			}
			return true;
		}

		/// <summary>Online host: marks this machine as the host before the session is created, so the first callbacks find it ready.</summary>
		internal void BeginOnlineHost()
		{
			Mode = NetMode.Host;
			ViaRelay = true;
			StartedAsHost();
		}

		internal void BeginOnlineJoin(string code)
		{
			Mode = NetMode.Client;
			Connecting = true;
			ViaRelay = true;
			JoinCode = code;
		}

		internal void SetCode(string code)
		{
			JoinCode = code;
			RosterChanged?.Invoke();
		}

		/// <summary>Opens a game that friends join by a short code, through Unity Relay.</summary>
		public System.Threading.Tasks.Task<bool> HostOnlineAsync() => NetOnline.HostAsync(this);

		/// <summary>Joins a game by the short code the host shows.</summary>
		public System.Threading.Tasks.Task<bool> JoinOnlineAsync(string code) => NetOnline.JoinAsync(this, code);

		/// <summary>The manager an online session drives. Created and configured here so Relay and direct play share one setup.</summary>
		internal NetworkManager PrepareOnlineManager()
		{
			if (!Begin()) return null;
			if (!PrepareManager()) return null;
			_manager.NetworkConfig.ConnectionData = Hello();
			return _manager;
		}

		internal void Abort(string reason)
		{
			Fail(reason);
		}

		bool Begin()
		{
			if (Mode != NetMode.Offline) Leave();
			LastError = "";
			Started = false;
			_players.Clear();
			_pending.Clear();
			_poses.Clear();
			_entities.Clear();
			_gone.Clear();
			return true;
		}

		void StartedAsHost()
		{
			_players.Clear();
			_players.Add(new NetPlayer { Id = NetworkManager.ServerClientId, Name = CleanName(LocalName, NetworkManager.ServerClientId), Colour = LocalColour, Ready = false });
			Connecting = false;
			RosterChanged?.Invoke();
		}

		bool PrepareManager()
		{
			if (_manager == null)
			{
				_manager = _detached ? null : NetworkManager.Singleton;
				if (_manager == null)
				{
					var go = new GameObject("NetworkManager");
					go.SetActive(false);
					if (Application.isPlaying) DontDestroyOnLoad(go);
					_transport = go.AddComponent<UnityTransport>();
					_manager = go.AddComponent<NetworkManager>();
					_ownsManager = true;
					_manager.NetworkConfig = new NetworkConfig
					{
						NetworkTransport = _transport,
						ConnectionApproval = true,
						EnableSceneManagement = false,
						TickRate = 30,
					};
					go.SetActive(true);
				}
				else
				{
					_transport = _manager.GetComponent<UnityTransport>();
				}
			}

			if (_transport == null)
			{
				Fail("No transport.");
				return false;
			}

			_transport.MaxConnectAttempts = 5;
			_transport.ConnectTimeoutMS = 1000;

			_manager.ConnectionApprovalCallback = Approve;
			_manager.OnClientConnectedCallback -= OnConnected;
			_manager.OnClientDisconnectCallback -= OnDisconnected;
			_manager.OnClientConnectedCallback += OnConnected;
			_manager.OnClientDisconnectCallback += OnDisconnected;
			_manager.OnServerStarted -= RegisterHandlers;
			_manager.OnClientStarted -= RegisterHandlers;
			_manager.OnServerStarted += RegisterHandlers;
			_manager.OnClientStarted += RegisterHandlers;
			_manager.OnServerStopped -= OnServerStopped;
			_manager.OnServerStopped += OnServerStopped;
			_manager.OnTransportFailure -= OnTransportFailure;
			_manager.OnTransportFailure += OnTransportFailure;
			return true;
		}

		void OnServerStopped(bool wasHost)
		{
			// Leave() shuts the server down on purpose; anything else means the hosted game died under us.
			if (_leaving || Mode != NetMode.Host) return;
			Fail("The game stopped.");
		}

		void OnTransportFailure()
		{
			if (_leaving || Mode == NetMode.Offline) return;
			Fail(Mode == NetMode.Host ? "The game stopped: the network failed." : "The connection was lost.");
		}

		byte[] Hello()
		{
			var hello = new NetHello { game = GameId, version = GameVersion, name = LocalName, colour = LocalColour };
			return System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(hello));
		}

		/// <summary>Leaves the session (or closes it, for the host) and goes back to single player.</summary>
		public void Leave()
		{
			var wasOnline = Mode != NetMode.Offline;
			_leaving = true;
			try
			{
				if (_manager != null)
				{
					_manager.OnClientConnectedCallback -= OnConnected;
					_manager.OnClientDisconnectCallback -= OnDisconnected;
					_manager.OnServerStopped -= OnServerStopped;
					_manager.OnTransportFailure -= OnTransportFailure;
					if (_manager.IsListening) _manager.Shutdown();
				}
			}
			finally
			{
				_leaving = false;
			}

			NetOnline.Close();
			_handlersRegistered = false;
			Mode = NetMode.Offline;
			Connecting = false;
			Started = false;
			JoinCode = "";
			_players.Clear();
			_pending.Clear();
			_poses.Clear();
			_entities.Clear();
			_gone.Clear();
			if (wasOnline) RosterChanged?.Invoke();
		}

		void Fail(string message)
		{
			Leave();
			LastError = message;
			Disconnected?.Invoke(message);
		}

		// ---------------------------------------------------------------- connection callbacks

		void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
		{
			response.CreatePlayerObject = false;
			response.Approved = false;

			// The host's own connection comes through here too.
			if (request.ClientNetworkId == NetworkManager.ServerClientId)
			{
				response.Approved = true;
				return;
			}

			NetHello hello = null;
			try
			{
				hello = JsonUtility.FromJson<NetHello>(System.Text.Encoding.UTF8.GetString(request.Payload));
			}
			catch (Exception)
			{
				// Falls through to the refusal below.
			}

			if (hello == null || !NetRules.Compatible(hello.game, hello.version, GameId, GameVersion))
				response.Reason = "This is a different game or version.";
			else if (Started)
				response.Reason = "The game has already started.";
			else if (_players.Count >= MaxPlayers)
				response.Reason = "The game is full.";
			else
			{
				response.Approved = true;
				_pending[request.ClientNetworkId] = hello;
			}
		}

		void OnConnected(ulong id)
		{
			if (Mode == NetMode.Host)
			{
				if (id == NetworkManager.ServerClientId) return;
				_pending.TryGetValue(id, out var hello);
				_pending.Remove(id);
				if (Find(id) == null)
					_players.Add(new NetPlayer { Id = id, Name = CleanName(hello?.name, id), Colour = hello != null ? hello.colour : (int)id });
				SendRoster();
				RosterChanged?.Invoke();
			}
			else if (Mode == NetMode.Client && id == _manager.LocalClientId)
			{
				Connecting = false;
				RosterChanged?.Invoke();
			}
		}

		void OnDisconnected(ulong id)
		{
			if (_manager == null) return;

			if (Mode == NetMode.Host)
			{
				_pending.Remove(id);
				var player = Find(id);
				if (player == null) return;
				_players.Remove(player);
				_poses.Remove(id);
				SendRoster();
				RosterChanged?.Invoke();
				PlayerLeft?.Invoke(player);
				return;
			}

			if (Mode == NetMode.Client)
			{
				var reason = _manager.DisconnectReason;
				var message = !string.IsNullOrEmpty(reason) ? reason : Connecting ? "Could not reach the host." : "The host closed the game.";
				Fail(message);
			}
		}

		static string CleanName(string name, ulong id)
		{
			if (string.IsNullOrWhiteSpace(name)) return "Player " + (id + 1);
			name = name.Trim();
			return name.Length > 16 ? name.Substring(0, 16) : name;
		}

		// ---------------------------------------------------------------- roster, ready, start

		/// <summary>Tells the host this player is, or is not, ready. The host's own flag is set directly.</summary>
		public void SetReady(bool ready)
		{
			if (Mode == NetMode.Host)
			{
				var me = Local;
				if (me == null) return;
				me.Ready = ready;
				SendRoster();
				RosterChanged?.Invoke();
			}
			else if (Mode == NetMode.Client)
			{
				using (var writer = new FastBufferWriter(8, Allocator.Temp))
				{
					writer.WriteValueSafe(ready);
					_manager.CustomMessagingManager.SendNamedMessage(ChannelReady, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
				}
			}
		}

		public bool AllReady
		{
			get
			{
				if (_players.Count == 0) return false;
				foreach (var player in _players)
					if (player.Id != NetworkManager.ServerClientId && !player.Ready) return false;
				return true;
			}
		}

		/// <summary>Host only: closes the game to newcomers and tells everyone to load <paramref name="scene"/> with a shared random seed.</summary>
		public void StartGame(string scene, int seed = 0)
		{
			if (Mode != NetMode.Host || !CanSend()) return;
			scene = scene ?? "";
			var chosen = seed != 0 ? seed : UnityEngine.Random.Range(1, int.MaxValue);
			var size = NetRules.StringSize(scene) + 16;
			using (var writer = new FastBufferWriter(size, Allocator.Temp, size))
			{
				writer.WriteValueSafe(scene);
				writer.WriteValueSafe(chosen);
				_manager.CustomMessagingManager.SendNamedMessageToAll(ChannelStart, writer, NetworkDelivery.ReliableSequenced);
			}
			// Only once the start is on its way: a failed send leaves the lobby open.
			Seed = chosen;
			StartScene = scene;
			Started = true;
			GameStarted?.Invoke(scene);
		}

		void SendRoster()
		{
			if (Mode != NetMode.Host || _manager == null || !_manager.IsListening) return;
			var size = 16;
			foreach (var player in _players) size += 8 + NetRules.StringSize(player.Name) + 4 + 1;
			using (var writer = new FastBufferWriter(size, Allocator.Temp, size))
			{
				writer.WriteValueSafe(_players.Count);
				foreach (var player in _players)
				{
					writer.WriteValueSafe(player.Id);
					writer.WriteValueSafe(player.Name);
					writer.WriteValueSafe(player.Colour);
					writer.WriteValueSafe(player.Ready);
				}
				_manager.CustomMessagingManager.SendNamedMessageToAll(ChannelRoster, writer, NetworkDelivery.ReliableSequenced);
			}
		}

		// ---------------------------------------------------------------- messages

		void RegisterHandlers()
		{
			if (_handlersRegistered || _manager == null || _manager.CustomMessagingManager == null) return;
			_handlersRegistered = true;
			var messages = _manager.CustomMessagingManager;
			messages.RegisterNamedMessageHandler(ChannelRoster, OnRoster);
			messages.RegisterNamedMessageHandler(ChannelReady, OnReady);
			messages.RegisterNamedMessageHandler(ChannelStart, OnStart);
			messages.RegisterNamedMessageHandler(ChannelEvent, OnEvent);
			messages.RegisterNamedMessageHandler(ChannelPose, OnPose);
			messages.RegisterNamedMessageHandler(ChannelEntities, OnEntities);
		}

		void OnRoster(ulong sender, FastBufferReader reader)
		{
			if (Mode != NetMode.Client) return;
			reader.ReadValueSafe(out int count);
			var before = new List<NetPlayer>(_players);
			_players.Clear();
			for (var i = 0; i < count; i++)
			{
				var player = new NetPlayer();
				reader.ReadValueSafe(out player.Id);
				reader.ReadValueSafe(out player.Name);
				reader.ReadValueSafe(out player.Colour);
				reader.ReadValueSafe(out player.Ready);
				_players.Add(player);
			}

			// Clients learn who left from the roster: drop their poses and tell the game, as the host does.
			var left = new List<NetPlayer>();
			foreach (var player in NetRules.Departed(before, _players))
			{
				if (player.Id == LocalId) continue;
				_poses.Remove(player.Id);
				left.Add(player);
			}
			RosterChanged?.Invoke();
			foreach (var player in left) PlayerLeft?.Invoke(player);
		}

		void OnReady(ulong sender, FastBufferReader reader)
		{
			if (Mode != NetMode.Host) return;
			reader.ReadValueSafe(out bool ready);
			var player = Find(sender);
			if (player == null) return;
			player.Ready = ready;
			SendRoster();
			RosterChanged?.Invoke();
		}

		void OnStart(ulong sender, FastBufferReader reader)
		{
			if (Mode != NetMode.Client) return;
			reader.ReadValueSafe(out string scene);
			reader.ReadValueSafe(out int seed);
			Seed = seed;
			StartScene = scene;
			Started = true;
			GameStarted?.Invoke(scene);
		}

		// Events: any player to the host, and the host on to everyone else.

		/// <summary>Listens for a named game event. The handler gets the sender's id and the payload string.</summary>
		public void On(string eventName, Action<ulong, string> handler)
		{
			if (!_handlers.TryGetValue(eventName, out var list)) _handlers[eventName] = list = new List<Action<ulong, string>>();
			list.Add(handler);
		}

		public void Off(string eventName, Action<ulong, string> handler)
		{
			if (_handlers.TryGetValue(eventName, out var list)) list.Remove(handler);
		}

		/// <summary>
		/// Sends a named event. From a client it goes to the host, which raises it and, unless <paramref name="toHostOnly"/>,
		/// passes it on to the other clients. From the host it goes to every client. Offline it does nothing.
		/// </summary>
		public void Send(string eventName, string payload = "", bool toHostOnly = false)
		{
			if (!CanSend()) return;
			if (Mode == NetMode.Host && toHostOnly) return;
			WriteEvent(LocalId, eventName, payload, Mode == NetMode.Host ? (ulong?)null : NetworkManager.ServerClientId, ulong.MaxValue);
		}

		/// <summary>Sends an event to one player only. Host only.</summary>
		public void SendTo(ulong player, string eventName, string payload = "")
		{
			if (Mode != NetMode.Host || !CanSend() || player == NetworkManager.ServerClientId) return;
			WriteEvent(LocalId, eventName, payload, player, ulong.MaxValue);
		}

		void WriteEvent(ulong origin, string eventName, string payload, ulong? target, ulong except)
		{
			// Sized from the data: a long payload no longer overflows a fixed maximum.
			var size = 8 + NetRules.StringSize(eventName) + NetRules.StringSize(payload) + 16;
			using (var writer = new FastBufferWriter(size, Allocator.Temp, size))
			{
				writer.WriteValueSafe(origin);
				writer.WriteValueSafe(eventName ?? "");
				writer.WriteValueSafe(payload ?? "");
				var messages = _manager.CustomMessagingManager;
				if (target.HasValue)
				{
					messages.SendNamedMessage(ChannelEvent, target.Value, writer, NetworkDelivery.ReliableFragmentedSequenced);
					return;
				}
				foreach (var id in _manager.ConnectedClientsIds)
					if (id != NetworkManager.ServerClientId && id != except)
						messages.SendNamedMessage(ChannelEvent, id, writer, NetworkDelivery.ReliableFragmentedSequenced);
			}
		}

		void OnEvent(ulong sender, FastBufferReader reader)
		{
			reader.ReadValueSafe(out ulong origin);
			reader.ReadValueSafe(out string eventName);
			reader.ReadValueSafe(out string payload);

			eventName = eventName ?? "";
			if (Mode == NetMode.Host)
			{
				// Events named net.* belong to the session itself (net.gone removes entities). Only the host sends them.
				if (NetRules.IsReservedEvent(eventName))
				{
					Debug.LogWarning("[Net] Dropped reserved event " + eventName + " from player " + sender + ".");
					return;
				}
				// A client's event: the host raises it and tells the other clients. The id is the client's, not the relay's.
				origin = sender;
				Raise(origin, eventName, payload);
				if (!eventName.StartsWith("host."))
					WriteEvent(origin, eventName, payload, null, sender);
				return;
			}

			// Clients hear everything through the host. A reserved event relayed for another player is never genuine.
			if (NetRules.IsReservedEvent(eventName) && (sender != NetworkManager.ServerClientId || origin != NetworkManager.ServerClientId)) return;
			Raise(origin, eventName, payload);
		}

		void Raise(ulong origin, string eventName, string payload)
		{
			if (!_handlers.TryGetValue(eventName, out var list)) return;
			for (var i = 0; i < list.Count; i++) list[i]?.Invoke(origin, payload);
		}

		// Poses: every player publishes their own; everyone else reads them.

		/// <summary>Publishes where this player is. Call a few times a second. Others read it with <see cref="TryGetPose"/>.</summary>
		public void PublishPose(NetPose pose)
		{
			if (!CanSend()) return;
			WritePose(LocalId, pose, Mode == NetMode.Host ? (ulong?)null : NetworkManager.ServerClientId, ulong.MaxValue);
		}

		void WritePose(ulong origin, NetPose pose, ulong? target, ulong except)
		{
			using (var writer = new FastBufferWriter(64, Allocator.Temp, 256))
			{
				writer.WriteValueSafe(origin);
				pose.Write(writer);
				var messages = _manager.CustomMessagingManager;
				if (target.HasValue)
				{
					messages.SendNamedMessage(ChannelPose, target.Value, writer, NetworkDelivery.UnreliableSequenced);
					return;
				}
				foreach (var id in _manager.ConnectedClientsIds)
					if (id != NetworkManager.ServerClientId && id != except)
						messages.SendNamedMessage(ChannelPose, id, writer, NetworkDelivery.UnreliableSequenced);
			}
		}

		void OnPose(ulong sender, FastBufferReader reader)
		{
			reader.ReadValueSafe(out ulong origin);
			var pose = NetPose.Read(reader);
			if (Mode == NetMode.Host)
			{
				origin = sender;
				_poses[origin] = pose;
				WritePose(origin, pose, null, sender);
			}
			else
			{
				if (origin == LocalId) return;
				_poses[origin] = pose;
			}
		}

		public bool TryGetPose(ulong player, out NetPose pose) => _poses.TryGetValue(player, out pose);

		// Entities: the host publishes what it simulates.

		/// <summary>Host only: sends the current state of what the host simulates. Call about ten times a second.</summary>
		public void PublishEntities(IReadOnlyList<NetEntity> entities)
		{
			if (Mode != NetMode.Host || !CanSend() || entities == null || entities.Count == 0) return;
			var messages = _manager.CustomMessagingManager;
			for (var start = 0; start < entities.Count; start += EntityBatch)
			{
				var count = Mathf.Min(EntityBatch, entities.Count - start);
				using (var writer = new FastBufferWriter(4 + count * 40, Allocator.Temp))
				{
					writer.WriteValueSafe(count);
					for (var i = 0; i < count; i++) entities[start + i].Write(writer);
					foreach (var id in _manager.ConnectedClientsIds)
						if (id != NetworkManager.ServerClientId)
							messages.SendNamedMessage(ChannelEntities, id, writer, NetworkDelivery.UnreliableSequenced);
				}
			}
		}

		void OnEntities(ulong sender, FastBufferReader reader)
		{
			if (Mode != NetMode.Client) return;
			reader.ReadValueSafe(out int count);
			var now = Time.unscaledTime;
			for (var i = 0; i < count; i++)
			{
				var entity = NetEntity.Read(reader);
				if (_gone.TryGetValue(entity.Id, out var removedAt))
				{
					if (now - removedAt < GoneSeconds) continue;
					_gone.Remove(entity.Id);
				}
				_entities[entity.Id] = entity;
				EntityUpdated?.Invoke(entity);
			}
		}

		/// <summary>Host only: tells every client that an entity no longer exists (an enemy died, a pickup was taken).</summary>
		public void RemoveEntity(int id)
		{
			if (Mode != NetMode.Host) return;
			_entities.Remove(id);
			Send("net.gone", id.ToString());
		}

		void Start()
		{
			On("net.gone", (origin, payload) =>
			{
				if (Mode == NetMode.Client && origin == NetworkManager.ServerClientId && int.TryParse(payload, out var id))
				{
					_entities.Remove(id);
					_gone[id] = Time.unscaledTime;
					EntityGone?.Invoke(id);
				}
			});
		}

		bool CanSend() => Mode != NetMode.Offline && _manager != null && _manager.IsListening && _handlersRegistered && !Connecting;

		/// <summary>The address friends on the same network can reach this machine at.</summary>
		public static string LocalAddress()
		{
			try
			{
				using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
				{
					socket.Connect("8.8.8.8", 65530);
					if (socket.LocalEndPoint is IPEndPoint endPoint) return endPoint.Address.ToString();
				}
			}
			catch (Exception)
			{
				// No route out: fall back to the host name lookup.
			}

			try
			{
				foreach (var address in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
					if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address)) return address.ToString();
			}
			catch (Exception)
			{
				// Nothing found.
			}
			return "127.0.0.1";
		}
	}
}
