using UnityEngine;

namespace QuestBowling
{
    public sealed class BowlingBall : MonoBehaviour
    {
        public const float Radius = 0.115f;
        public Rigidbody Body { get; private set; }
        public bool IsHeld => hand != null;
        Transform hand;

        public void Initialize()
        {
            Body = GetComponent<Rigidbody>();
            Body.mass = 5f;
            Body.drag = 0.015f;
            Body.angularDrag = 0.02f;
            Body.maxAngularVelocity = 90;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
        }

        public void Dock(Vector3 position)
        {
            hand = null;
            if (!Body.isKinematic)
            {
                Body.velocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            Body.detectCollisions = true;
            Body.position = position;
            Body.rotation = Quaternion.identity;
            transform.SetPositionAndRotation(position, Quaternion.identity);
        }

        public void Grab(Transform target)
        {
            hand = target;
            Body.isKinematic = true;
            Body.detectCollisions = false;
            FollowHand();
        }

        public void FollowHand()
        {
            if (hand == null) return;
            transform.SetPositionAndRotation(hand.position + hand.forward * 0.07f, hand.rotation);
        }

        public void Release(Vector3 velocity, Vector3 spin)
        {
            FollowHand();
            hand = null;
            // Avoid starting the solver inside the floor after a very low throw.
            var position = transform.position;
            position.y = Mathf.Max(position.y, Radius + 0.015f);
            transform.position = position;
            Body.position = position;
            Body.rotation = transform.rotation;
            Body.detectCollisions = true;
            Body.isKinematic = false;
            Body.velocity = Vector3.ClampMagnitude(velocity, 14f);
            Body.angularVelocity = Vector3.ClampMagnitude(spin, 70f);
            Body.WakeUp();
        }
    }
}
