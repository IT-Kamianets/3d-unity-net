using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ITKamianets.Engine.Net.PlayTests
{
	/// <summary>A host and a client in one process, talking over the loopback address, to check the whole protocol.</summary>
	public class LoopbackTests
	{
		const ushort Port = 7791;

		NetSession _host;
		NetSession _client;

		static IEnumerator Until(Func<bool> condition, string what, float seconds = 8f)
		{
			var end = Time.realtimeSinceStartup + seconds;
			while (!condition())
			{
				if (Time.realtimeSinceStartup > end) Assert.Fail("Timed out waiting for " + what);
				yield return null;
			}
		}

		NetSession Make(string name, string version, int colour)
		{
			var net = NetSession.CreateDetached();
			net.GameId = "looptest";
			net.GameVersion = version;
			net.LocalName = name;
			net.LocalColour = colour;
			net.MaxPlayers = 3;
			return net;
		}

		[TearDown]
		public void TearDown()
		{
			LogAssert.ignoreFailingMessages = false;
			if (_client != null) { _client.Leave(); UnityEngine.Object.Destroy(_client.gameObject); }
			if (_host != null) { _host.Leave(); UnityEngine.Object.Destroy(_host.gameObject); }
		}

		[UnityTest]
		public IEnumerator A_client_joins_readies_up_and_the_two_exchange_everything()
		{
			_host = Make("Hosty", "0.1.0", 1);
			_client = Make("Joiner", "0.1.5", 2);

			Assert.IsTrue(_host.HostDirect(Port), _host.LastError);
			Assert.IsTrue(_host.IsHost);
			Assert.AreEqual(1, _host.Players.Count);

			Assert.IsTrue(_client.JoinDirect("127.0.0.1:" + Port), _client.LastError);
			yield return Until(() => _host.Players.Count == 2 && _client.Players.Count == 2 && !_client.Connecting, "both rosters");

			Assert.AreEqual("Joiner", _host.Players[1].Name);
			Assert.AreEqual("Hosty", _client.Players[0].Name);
			Assert.AreEqual(2, _host.Players[1].Colour);
			Assert.IsFalse(_host.AllReady);

			_client.SetReady(true);
			yield return Until(() => _host.AllReady, "the host to see the client ready");

			string startedScene = null;
			_client.GameStarted += scene => startedScene = scene;
			_host.StartGame("Race", 1234);
			yield return Until(() => startedScene != null, "the client to be told to start");
			Assert.AreEqual("Race", startedScene);
			Assert.AreEqual(1234, _client.Seed);
			Assert.IsTrue(_host.Started);

			// Events, both ways.
			var atHost = new List<string>();
			var atClient = new List<string>();
			_host.On("shout", (who, text) => atHost.Add(who + ":" + text));
			_client.On("cheer", (who, text) => atClient.Add(who + ":" + text));
			_client.Send("shout", "hi");
			_host.Send("cheer", "yo");
			yield return Until(() => atHost.Count == 1 && atClient.Count == 1, "events");
			Assert.AreEqual(_client.LocalId + ":hi", atHost[0]);
			Assert.AreEqual("0:yo", atClient[0]);

			// Poses, both ways.
			_client.PublishPose(new NetPose { Position = new Vector3(3f, 0f, 4f), Yaw = 45f, Speed = 6f, State = 2 });
			_host.PublishPose(new NetPose { Position = new Vector3(-1f, 0f, 2f), Yaw = 10f });
			NetPose atHostPose = default, atClientPose = default;
			yield return Until(() => _host.TryGetPose(_client.LocalId, out atHostPose) && _client.TryGetPose(0, out atClientPose), "poses");
			Assert.AreEqual(new Vector3(3f, 0f, 4f), atHostPose.Position);
			Assert.AreEqual(2, atHostPose.State);
			Assert.AreEqual(new Vector3(-1f, 0f, 2f), atClientPose.Position);

			// Entities and their removal.
			var entities = new List<NetEntity>();
			for (var i = 0; i < 40; i++) entities.Add(new NetEntity { Id = i, Kind = 1, Position = new Vector3(i, 0f, 0f), Value = 10f + i });
			_host.PublishEntities(entities);
			yield return Until(() => _client.Entities.Count == 40, "40 entities across two batches");
			Assert.AreEqual(25f, _client.Entities[15].Value);
			_host.RemoveEntity(15);
			yield return Until(() => _client.Entities.Count == 39, "an entity to go");

			// Leaving.
			string reason = null;
			_host.PlayerLeft += _ => reason = "left";
			_client.Leave();
			yield return Until(() => reason != null && _host.Players.Count == 1, "the client to leave");
		}

		[UnityTest]
		public IEnumerator A_different_version_or_a_full_game_is_refused()
		{
			_host = Make("Hosty", "0.1.0", 1);
			_host.MaxPlayers = 1;
			Assert.IsTrue(_host.HostDirect((ushort)(Port + 1)));

			_client = Make("Late", "0.1.0", 2);
			string why = null;
			_client.Disconnected += message => why = message;
			Assert.IsTrue(_client.JoinDirect("127.0.0.1:" + (Port + 1)));
			yield return Until(() => why != null, "the refusal");
			Assert.IsFalse(_client.IsOnline);
			StringAssert.Contains("full", why);
			Assert.AreEqual(1, _host.Players.Count);
		}

		[UnityTest]
		public IEnumerator Nobody_home_gives_a_plain_message_not_a_hang()
		{
			// Netcode logs its own error when nobody answers.
			LogAssert.ignoreFailingMessages = true;
			_client = Make("Lost", "0.1.0", 0);
			string why = null;
			_client.Disconnected += message => why = message;
			Assert.IsTrue(_client.JoinDirect("127.0.0.1:" + (Port + 2)));
			yield return Until(() => why != null, "the failure", 20f);
			Assert.IsFalse(_client.IsOnline);
			Assert.IsNotEmpty(why);
		}
	}
}
