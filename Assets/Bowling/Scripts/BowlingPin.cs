using UnityEngine;

namespace QuestBowling
{
    public sealed class BowlingPin : MonoBehaviour
    {
        public Rigidbody Body { get; private set; }
        public Vector3 Home { get; private set; }

        public void Initialize(Vector3 position)
        {
            Home = position;
            Body = GetComponent<Rigidbody>();
            Body.mass = 1.5f;
            Body.drag = 0.06f;
            Body.angularDrag = 0.15f;
            Body.centerOfMass = new Vector3(0, 0.19f, 0);
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
        }

        public bool IsDown => Vector3.Dot(transform.up, Vector3.up) < 0.75f
            || Vector3.Distance(transform.position, Home) > 0.32f;

        public void ResetPin()
        {
            gameObject.SetActive(false);
            Body.isKinematic = true;
            transform.SetPositionAndRotation(Home, Quaternion.identity);
            Body.position = Home;
            Body.rotation = Quaternion.identity;
            gameObject.SetActive(true);
            Body.isKinematic = false;
            Body.velocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.Sleep();
        }
    }
}
