using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ITKamianets.Engine.Net.Tests
{
	public class NetTests
	{
		[Test]
		public void Builds_of_the_same_game_and_major_minor_can_play_together()
		{
			Assert.IsTrue(NetRules.Compatible("hippodrome", "0.3.0", "hippodrome", "0.3.4"));
			Assert.IsFalse(NetRules.Compatible("hippodrome", "0.3.0", "hippodrome", "0.4.0"));
			Assert.IsFalse(NetRules.Compatible("hippodrome", "0.3.0", "arena", "0.3.0"));
			Assert.IsTrue(NetRules.Compatible("a", "v1.2.0", "a", "1.2.9"));
		}

		[TestCase("192.168.1.5", true, "192.168.1.5", 7777)]
		[TestCase("192.168.1.5:9000", true, "192.168.1.5", 9000)]
		[TestCase("  host.local  ", true, "host.local", 7777)]
		[TestCase("", false, "", 7777)]
		[TestCase("1.2.3.4:0", false, "", 7777)]
		[TestCase("1.2.3.4:abc", false, "", 7777)]
		[TestCase("two words", false, "", 7777)]
		[TestCase("[::1]:9000", true, "::1", 9000)]
		[TestCase("[fe80::1]", true, "fe80::1", 7777)]
		[TestCase("::1", true, "::1", 7777)]
		[TestCase("[::1]:0", false, "", 7777)]
		[TestCase("[::1]x", false, "", 7777)]
		[TestCase("[]:7777", false, "", 7777)]
		public void Addresses_are_read(string text, bool ok, string address, int port)
		{
			Assert.AreEqual(ok, NetRules.TryParseAddress(text, NetSession.DefaultPort, out var a, out var p));
			if (!ok) return;
			Assert.AreEqual(address, a);
			Assert.AreEqual(port, p);
		}

		[TestCase("net.gone", true)]
		[TestCase("net.anything", true)]
		[TestCase("Net.gone", false)]
		[TestCase("host.score", false)]
		[TestCase("chat", false)]
		[TestCase(null, false)]
		public void Session_events_are_reserved(string name, bool reserved)
		{
			Assert.AreEqual(reserved, NetRules.IsReservedEvent(name));
		}

		[Test]
		public void Players_missing_from_the_new_roster_have_left()
		{
			var a = new NetPlayer { Id = 0 };
			var b = new NetPlayer { Id = 1 };
			var c = new NetPlayer { Id = 2 };
			var left = NetRules.Departed(new[] { a, b, c }, new[] { a, new NetPlayer { Id = 2 } });
			Assert.AreEqual(1, left.Count);
			Assert.AreSame(b, left[0]);
			Assert.AreEqual(0, NetRules.Departed(new[] { a }, new[] { a, b }).Count);
			Assert.AreEqual(1, NetRules.Departed(new[] { a }, null).Count);
		}

		[Test]
		public void Writers_fit_long_event_payloads()
		{
			var payload = new string('x', 40000);
			var size = 8 + NetRules.StringSize("big") + NetRules.StringSize(payload) + 16;
			using (var writer = new FastBufferWriter(size, Allocator.Temp, size))
			{
				writer.WriteValueSafe(0UL);
				writer.WriteValueSafe("big");
				writer.WriteValueSafe(payload);
				Assert.LessOrEqual(writer.Length, size);
			}
		}

		[Test]
		public void A_pose_survives_the_wire()
		{
			var pose = new NetPose { Position = new Vector3(1f, 2f, 3f), Yaw = 90f, Speed = 7.5f, State = 4, A = 0.25f, B = -1f };
			using (var writer = new FastBufferWriter(128, Allocator.Temp))
			{
				pose.Write(writer);
				using (var reader = new FastBufferReader(writer, Allocator.Temp))
				{
					var read = NetPose.Read(reader);
					Assert.AreEqual(pose.Position, read.Position);
					Assert.AreEqual(pose.Yaw, read.Yaw);
					Assert.AreEqual(pose.Speed, read.Speed);
					Assert.AreEqual(pose.State, read.State);
					Assert.AreEqual(pose.A, read.A);
					Assert.AreEqual(pose.B, read.B);
				}
			}
		}

		[Test]
		public void An_entity_survives_the_wire()
		{
			var entity = new NetEntity { Id = 9, Kind = 2, Position = new Vector3(-4f, 0f, 8f), Yaw = 15f, Value = 40f, State = 1 };
			using (var writer = new FastBufferWriter(128, Allocator.Temp))
			{
				entity.Write(writer);
				using (var reader = new FastBufferReader(writer, Allocator.Temp))
				{
					var read = NetEntity.Read(reader);
					Assert.AreEqual(entity.Id, read.Id);
					Assert.AreEqual(entity.Kind, read.Kind);
					Assert.AreEqual(entity.Position, read.Position);
					Assert.AreEqual(entity.Value, read.Value);
					Assert.AreEqual(entity.State, read.State);
				}
			}
		}

		[Test]
		public void Offline_everything_is_quiet_and_the_machine_is_the_authority()
		{
			var net = NetSession.Ensure();
			net.Leave();
			Assert.AreEqual(NetMode.Offline, net.Mode);
			Assert.IsTrue(net.IsAuthority);
			Assert.IsFalse(net.IsOnline);
			Assert.DoesNotThrow(() =>
			{
				net.Send("anything", "x");
				net.PublishPose(new NetPose());
				net.PublishEntities(new[] { new NetEntity() });
			});
			Object.DestroyImmediate(net.gameObject);
		}
	}
}
