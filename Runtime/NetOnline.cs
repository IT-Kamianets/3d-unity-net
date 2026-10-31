using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace ITKamianets.Engine.Net
{
	/// <summary>
	/// Playing through Unity Relay: the host gets a short code, friends type it, and nobody has to open a port.
	/// Needs the Unity project to be linked to a Unity Cloud project (Project Settings, Services) and the internet.
	/// Without that the calls fail with a plain message and direct play by address still works.
	/// </summary>
	public static class NetOnline
	{
		static ISession _session;
		static bool _initialised;

		public static string Describe(Exception exception)
		{
			var text = exception?.Message ?? "";
			if (text.Contains("project") && text.Contains("ID")) return "Online play needs this game linked to a Unity Cloud project.";
			if (text.Contains("session") && text.Contains("not found")) return "No game with that code.";
			return string.IsNullOrEmpty(text) ? "Online play is not available." : text;
		}

		static async Task EnsureSignedIn()
		{
			if (!_initialised)
			{
				await UnityServices.InitializeAsync();
				_initialised = true;
			}
			if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
		}

		/// <summary>Opens an online game. On success <see cref="NetSession.JoinCode"/> holds the code to share.</summary>
		public static async Task<bool> HostAsync(NetSession net)
		{
			try
			{
				await EnsureSignedIn();
				if (net.PrepareOnlineManager() == null) return false;
				net.BeginOnlineHost();

				var options = new SessionOptions { MaxPlayers = net.MaxPlayers }.WithRelayNetwork();
				_session = await MultiplayerService.Instance.CreateSessionAsync(options);
				net.SetCode(_session.Code);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogWarning("[Net] Online host failed: " + exception.Message);
				net.Abort(Describe(exception));
				return false;
			}
		}

		/// <summary>Joins an online game by the code the host shows.</summary>
		public static async Task<bool> JoinAsync(NetSession net, string code)
		{
			try
			{
				code = (code ?? "").Trim().ToUpperInvariant();
				if (code.Length == 0)
				{
					net.Abort("Type the code first.");
					return false;
				}

				await EnsureSignedIn();
				if (net.PrepareOnlineManager() == null) return false;
				net.BeginOnlineJoin(code);

				_session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogWarning("[Net] Online join failed: " + exception.Message);
				net.Abort(Describe(exception));
				return false;
			}
		}

		/// <summary>Leaves or closes the online session, if there is one.</summary>
		public static async void Close()
		{
			var session = _session;
			_session = null;
			if (session == null) return;
			try
			{
				if (session.IsHost && session is IHostSession host) await host.DeleteAsync();
				else await session.LeaveAsync();
			}
			catch (Exception)
			{
				// Already gone; nothing to tidy.
			}
		}
	}
}
