using System;
using Unity.Netcode;
using UnityEngine;

namespace ITKamianets.Engine.Net
{
	public enum NetMode
	{
		Offline,
		Host,
		Client,
	}

	/// <summary>One person in a game session. <see cref="Id"/> is the Netcode client id (0 is always the host).</summary>
	public sealed class NetPlayer
	{
		public ulong Id;
		public string Name = "Player";
		public int Colour;
		public bool Ready;
	}

	/// <summary>
	/// Where a player is, published by the player that owns it a few times a second and shown by everyone else.
	/// <see cref="State"/>, <see cref="A"/> and <see cref="B"/> are the game's own: an animation state, a stamina, a health.
	/// </summary>
	public struct NetPose
	{
		public Vector3 Position;
		public float Yaw;
		public float Speed;
		public int State;
		public float A;
		public float B;

		public void Write(FastBufferWriter writer)
		{
			writer.WriteValueSafe(Position);
			writer.WriteValueSafe(Yaw);
			writer.WriteValueSafe(Speed);
			writer.WriteValueSafe(State);
			writer.WriteValueSafe(A);
			writer.WriteValueSafe(B);
		}

		public static NetPose Read(FastBufferReader reader)
		{
			var pose = new NetPose();
			reader.ReadValueSafe(out pose.Position);
			reader.ReadValueSafe(out pose.Yaw);
			reader.ReadValueSafe(out pose.Speed);
			reader.ReadValueSafe(out pose.State);
			reader.ReadValueSafe(out pose.A);
			reader.ReadValueSafe(out pose.B);
			return pose;
		}
	}

	/// <summary>
	/// Something the host simulates and everyone else only shows: an enemy, a horse driven by the computer, a pickup.
	/// The id is the game's own and must be the same on every machine for the same thing.
	/// </summary>
	public struct NetEntity
	{
		public int Id;
		/// <summary>What it is, so a client that has not seen it before knows what to build.</summary>
		public int Kind;
		public Vector3 Position;
		public float Yaw;
		/// <summary>Health or another single number the game wants to show.</summary>
		public float Value;
		public int State;

		public void Write(FastBufferWriter writer)
		{
			writer.WriteValueSafe(Id);
			writer.WriteValueSafe(Kind);
			writer.WriteValueSafe(Position);
			writer.WriteValueSafe(Yaw);
			writer.WriteValueSafe(Value);
			writer.WriteValueSafe(State);
		}

		public static NetEntity Read(FastBufferReader reader)
		{
			var entity = new NetEntity();
			reader.ReadValueSafe(out entity.Id);
			reader.ReadValueSafe(out entity.Kind);
			reader.ReadValueSafe(out entity.Position);
			reader.ReadValueSafe(out entity.Yaw);
			reader.ReadValueSafe(out entity.Value);
			reader.ReadValueSafe(out entity.State);
			return entity;
		}
	}

	/// <summary>What a joining player tells the host. Compared on the host before anybody is let in.</summary>
	[Serializable]
	public sealed class NetHello
	{
		public string game;
		public string version;
		public string name;
		public int colour;
	}

	public static class NetRules
	{
		/// <summary>Two builds can play together when they are the same game and the same major.minor version.</summary>
		public static bool Compatible(string gameA, string versionA, string gameB, string versionB)
		{
			if (!string.Equals(gameA, gameB, StringComparison.Ordinal)) return false;
			return MajorMinor(versionA) == MajorMinor(versionB);
		}

		public static string MajorMinor(string version)
		{
			if (string.IsNullOrEmpty(version)) return "";
			var parts = version.Trim().TrimStart('v', 'V').Split('.');
			return parts.Length >= 2 ? parts[0] + "." + parts[1] : parts[0];
		}

		/// <summary>Reads "host", "host:port" or "[ipv6]:port" into an address and a port.</summary>
		public static bool TryParseAddress(string text, ushort defaultPort, out string address, out ushort port)
		{
			address = "";
			port = defaultPort;
			if (string.IsNullOrWhiteSpace(text)) return false;
			var s = text.Trim();
			var colon = s.LastIndexOf(':');
			if (colon > 0 && s.IndexOf(':') == colon)
			{
				if (!ushort.TryParse(s.Substring(colon + 1), out port) || port == 0) return false;
				s = s.Substring(0, colon);
			}
			if (s.Length == 0 || s.IndexOf(' ') >= 0) return false;
			address = s;
			return true;
		}
	}
}
