using UnityEngine;

namespace ITKamianets.Engine.Net
{
	/// <summary>
	/// Shows another player (or a host-simulated thing) on this machine: eases the object toward the last pose or entity
	/// state it received, so a few updates a second look smooth. Put it on a plain object; the game decides what it looks like.
	/// </summary>
	public sealed class RemoteBody : MonoBehaviour
	{
		/// <summary>Seconds it takes to close most of the gap to the newest position.</summary>
		public float Smoothing = 0.12f;
		/// <summary>A jump further than this many metres is a teleport (a respawn), not something to glide through.</summary>
		public float SnapDistance = 12f;
		public Vector3 Velocity { get; private set; }
		public float Speed { get; private set; }
		public int State { get; private set; }
		public float A { get; private set; }
		public float B { get; private set; }

		Vector3 _target;
		float _targetYaw;
		bool _hasTarget;
		Vector3 _last;

		public void Apply(NetPose pose)
		{
			Apply(pose.Position, pose.Yaw, pose.Speed, pose.State, pose.A, pose.B);
		}

		public void Apply(NetEntity entity)
		{
			Apply(entity.Position, entity.Yaw, 0f, entity.State, entity.Value, 0f);
		}

		public void Apply(Vector3 position, float yaw, float speed, int state, float a, float b)
		{
			_target = position;
			_targetYaw = yaw;
			Speed = speed;
			State = state;
			A = a;
			B = b;
			if (!_hasTarget || (transform.position - position).sqrMagnitude > SnapDistance * SnapDistance)
			{
				transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
				_last = position;
			}
			_hasTarget = true;
		}

		void Update()
		{
			if (!_hasTarget) return;
			var blend = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, Smoothing));
			transform.position = Vector3.Lerp(transform.position, _target, blend);
			var yaw = Mathf.LerpAngle(transform.eulerAngles.y, _targetYaw, blend);
			transform.rotation = Quaternion.Euler(0f, yaw, 0f);
			Velocity = Time.deltaTime > 0f ? (transform.position - _last) / Time.deltaTime : Vector3.zero;
			_last = transform.position;
		}
	}
}
