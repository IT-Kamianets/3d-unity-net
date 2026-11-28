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
		// Bumped by every Close. A host or join that finishes after it belongs to a game the player already left.
		static int _attempt;
		static bool _busy;

		public static string Describe(Exception exception)
		{
			var text = exception?.Message ?? "";
			if (text.Contains("project") && text.Contains("ID")) return "Online play needs this game linked to a Unity Cloud project.";
			if (text.Contains("session") && text.Contains("not found")) return "No game with that code.";
			return string.IsNullOrEmpty(text) ? "Online play is not available." : text;
		}

		static async Task EnsureSignedIn()
		{
			// Ask the services themselves: a static flag goes stale when Domain Reload is off or initialisation failed half way.
			if (UnityServices.State == ServicesInitializationState.Uninitialized) await UnityServices.InitializeAsync();
			while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
			if (UnityServices.State != ServicesInitializationState.Initialized) throw new InvalidOperationException("Online play is not available.");
			if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
		}

		/// <summary>Opens an online game. On success <see cref="NetSession.JoinCode"/> holds the code to share.</summary>
		public static async Task<bool> HostAsync(NetSession net)
		{
			if (_busy) return false;
			_busy = true;
			var attempt = ++_attempt;
			try
			{
				await EnsureSignedIn();
				if (attempt != _attempt) return false;
				if (net.PrepareOnlineManager() == null) return false;
				attempt = _attempt;
				net.BeginOnlineHost();

				var options = new SessionOptions { MaxPlayers = net.MaxPlayers }.WithRelayNetwork();
				var session = await MultiplayerService.Instance.CreateSessionAsync(options);
				if (attempt != _attempt)
				{
					// The player left while the session was being made: close it instead of leaving it open on Relay.
					Discard(session);
					return false;
				}
				_session = session;
				net.SetCode(session.Code);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogWarning("[Net] Online host failed: " + exception.Message);
				if (attempt == _attempt) net.Abort(Describe(exception));
				return false;
			}
			finally
			{
				_busy = false;
			}
		}

		/// <summary>Joins an online game by the code the host shows.</summary>
		public static async Task<bool> JoinAsync(NetSession net, string code)
		{
			if (_busy) return false;
			_busy = true;
			var attempt = ++_attempt;
			try
			{
				code = (code ?? "").Trim().ToUpperInvariant();
				if (code.Length == 0)
				{
					net.Abort("Type the code first.");
					return false;
				}

				await EnsureSignedIn();
				if (attempt != _attempt) return false;
				if (net.PrepareOnlineManager() == null) return false;
				attempt = _attempt;
				net.BeginOnlineJoin(code);

				var session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
				if (attempt != _attempt)
				{
					Discard(session);
					return false;
				}
				_session = session;
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogWarning("[Net] Online join failed: " + exception.Message);
				if (attempt == _attempt) net.Abort(Describe(exception));
				return false;
			}
			finally
			{
				_busy = false;
			}
		}

		/// <summary>True while an online host or join is on its way. A second one is refused until it finishes.</summary>
		public static bool Busy => _busy;

		/// <summary>Leaves or closes the online session, if there is one.</summary>
		public static void Close()
		{
			_attempt++;
			var session = _session;
			_session = null;
			Discard(session);
		}

		static async void Discard(ISession session)
		{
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
