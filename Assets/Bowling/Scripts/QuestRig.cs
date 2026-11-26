using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SpatialTracking;
using UnityEngine.XR;

namespace QuestBowling
{
    public sealed class QuestRig : MonoBehaviour
    {
        sealed class Hand
        {
            public XRNode Node;
            public Transform Visual;
            public InputDevice Device;
            public bool Grip, Primary, Secondary, Tracked;
            public Vector3 PreviousPosition, Velocity, Spin;
            public readonly Vector3[] Samples = new Vector3[5];
            public int SampleIndex, SampleCount;
        }

        BowlingGame game;
        Transform trackingSpace;
        Camera head;
        Hand left, right, held;
        readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        XRInputSubsystem inputSubsystem;
        bool centered, originConfigured;
        float nextSubsystemCheck, desktopAim, desktopCharge;
        public Camera Head => head;
        public bool VRActive => XRSettings.isDeviceActive;

        public void Initialize(BowlingGame owner, Material leftMaterial, Material rightMaterial)
        {
            game = owner;
            trackingSpace = new GameObject("Tracking space").transform;
            trackingSpace.SetParent(transform, false);
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(trackingSpace, false);
            head = cameraObject.AddComponent<Camera>();
            head.nearClipPlane = 0.05f;
            head.farClipPlane = 40;
            head.clearFlags = CameraClearFlags.SolidColor;
            head.backgroundColor = new Color(0.018f, 0.028f, 0.05f);
            head.fieldOfView = 65;
            cameraObject.AddComponent<AudioListener>();
            var pose = cameraObject.AddComponent<TrackedPoseDriver>();
            pose.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.Center);
            pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            pose.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            pose.UseRelativeTransform = false;
            left = MakeHand(XRNode.LeftHand, leftMaterial);
            right = MakeHand(XRNode.RightHand, rightMaterial);
            if (!VRActive)
            {
                head.transform.localPosition = new Vector3(0, 1.65f, -0.9f);
                head.transform.localRotation = Quaternion.Euler(9, 0, 0);
            }
        }

        Hand MakeHand(XRNode node, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            obj.name = node.ToString();
            obj.transform.SetParent(trackingSpace, false);
            obj.transform.localScale = new Vector3(0.065f, 0.065f, 0.11f);
            obj.GetComponent<Collider>().enabled = false;
            if (Application.isPlaying) Destroy(obj.GetComponent<Collider>());
            else DestroyImmediate(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().sharedMaterial = material;
            obj.SetActive(false);
            return new Hand { Node = node, Visual = obj.transform };
        }

        void OnEnable() { Application.onBeforeRender += BeforeRender; }
        void OnDisable() { Application.onBeforeRender -= BeforeRender; }

        void Update()
        {
            if (game == null) return;
            if (!VRActive)
            {
#if UNITY_EDITOR || UNITY_STANDALONE
                DesktopInput();
#endif
                return;
            }
            ConfigureOrigin();
            ReadHand(left);
            ReadHand(right);
            if (held != null && (game.State != BowlingGame.Phase.Held || !held.Tracked))
            {
                game.ReturnBall();
                held = null;
            }
            game.Ball.FollowHand();
        }

        void ConfigureOrigin()
        {
            if (Time.unscaledTime < nextSubsystemCheck) return;
            nextSubsystemCheck = Time.unscaledTime + 1;
            SubsystemManager.GetInstances(subsystems);
            foreach (var subsystem in subsystems)
            {
                if (!subsystem.running) continue;
                if (inputSubsystem != subsystem) { inputSubsystem = subsystem; originConfigured = false; }
                if (!originConfigured)
                {
                    // Floor tracking uses the real floor; device-only tracking needs an eye-height offset.
                    subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                    var mode = subsystem.GetTrackingOriginMode();
                    trackingSpace.localPosition = mode == TrackingOriginModeFlags.Floor ? Vector3.zero : Vector3.up * 1.65f;
                    originConfigured = mode != TrackingOriginModeFlags.Unknown;
                }
                var headDevice = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (!centered && headDevice.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked)
                { Recenter(); centered = true; }
                break;
            }
        }

        void ReadHand(Hand hand)
        {
            if (!hand.Device.isValid) hand.Device = InputDevices.GetDeviceAtXRNode(hand.Node);
            bool wasTracked = hand.Tracked;
            hand.Tracked = hand.Device.isValid && hand.Device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
            hand.Visual.gameObject.SetActive(hand.Tracked);
            if (!hand.Tracked)
            {
                hand.Grip = hand.Primary = hand.Secondary = false;
                hand.SampleCount = 0;
                return;
            }
            ApplyPose(hand);
            Vector3 velocity;
            if (hand.Device.TryGetFeatureValue(CommonUsages.deviceVelocity, out var nativeVelocity))
                velocity = trackingSpace.TransformDirection(nativeVelocity);
            else
                velocity = wasTracked ? (hand.Visual.position - hand.PreviousPosition) / Mathf.Max(Time.unscaledDeltaTime, 0.001f) : Vector3.zero;
            hand.PreviousPosition = hand.Visual.position;
            hand.Samples[hand.SampleIndex++ % hand.Samples.Length] = velocity;
            hand.SampleCount = Mathf.Min(hand.SampleCount + 1, hand.Samples.Length);
            hand.Velocity = Vector3.zero;
            for (int i = 0; i < hand.SampleCount; i++) hand.Velocity += hand.Samples[i];
            hand.Velocity /= Mathf.Max(hand.SampleCount, 1);
            hand.Spin = hand.Device.TryGetFeatureValue(CommonUsages.deviceAngularVelocity, out var spin)
                ? trackingSpace.TransformDirection(spin) : Vector3.zero;
            hand.Device.TryGetFeatureValue(CommonUsages.gripButton, out bool grip);
            hand.Device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary);
            hand.Device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool secondary);
            if (primary && !hand.Primary)
            {
                if (hand.Node == XRNode.LeftHand) Recenter();
                else { game.ReturnBall(); held = null; }
            }
            if (secondary && !hand.Secondary) { game.NewSession(); held = null; }
            if (grip && !hand.Grip && game.Grab(hand.Visual))
            {
                held = hand;
                Pulse(hand, 0.25f);
            }
            if (!grip && hand.Grip && held == hand)
            {
                // Gentle gain makes a standing underhand throw reach the compact lane.
                game.Release(hand.Velocity * 1.2f, hand.Spin);
                Pulse(hand, 0.13f);
                held = null;
            }
            hand.Grip = grip;
            hand.Primary = primary;
            hand.Secondary = secondary;
        }

        void ApplyPose(Hand hand)
        {
            if (hand.Device.TryGetFeatureValue(CommonUsages.devicePosition, out var position)) hand.Visual.localPosition = position;
            if (hand.Device.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation)) hand.Visual.localRotation = rotation;
        }

        void BeforeRender()
        {
            if (game == null || !VRActive) return;
            if (left.Tracked) ApplyPose(left);
            if (right.Tracked) ApplyPose(right);
            game.Ball.FollowHand();
        }

        static void Pulse(Hand hand, float strength)
        {
            if (hand.Device.TryGetHapticCapabilities(out var capabilities) && capabilities.supportsImpulse)
                hand.Device.SendHapticImpulse(0, strength, 0.06f);
        }

        public void Recenter()
        {
            if (head == null) return;
            if (VRActive)
            {
                var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (device.TryGetFeatureValue(CommonUsages.centerEyePosition, out var eyePosition)) head.transform.localPosition = eyePosition;
                if (device.TryGetFeatureValue(CommonUsages.centerEyeRotation, out var eyeRotation)) head.transform.localRotation = eyeRotation;
            }
            // Reposition the virtual lane around the player, without moving the player physically.
            transform.Rotate(0, -head.transform.eulerAngles.y, 0, Space.World);
            var position = head.transform.position;
            transform.position += new Vector3(-position.x, 0, -0.9f - position.z);
            if (left != null) left.SampleCount = 0;
            if (right != null) right.SampleCount = 0;
            if (game.State == BowlingGame.Phase.Held) { game.ReturnBall(); held = null; }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && game != null && game.State == BowlingGame.Phase.Held)
            { game.ReturnBall(); held = null; }
            if (!paused) { originConfigured = false; nextSubsystemCheck = 0; }
        }

#if UNITY_EDITOR || UNITY_STANDALONE
        void DesktopInput()
        {
            desktopAim = Mathf.Clamp(desktopAim + Input.GetAxisRaw("Horizontal") * Time.deltaTime * 0.4f, -0.6f, 0.6f);
            right.Visual.gameObject.SetActive(true);
            right.Visual.position = new Vector3(desktopAim, 0.33f, 0.3f);
            right.Visual.rotation = Quaternion.identity;
            if (Input.GetKeyDown(KeyCode.R)) { game.NewSession(); desktopCharge = 0; }
            if (Input.GetKeyDown(KeyCode.Space) && game.Grab(right.Visual)) desktopCharge = 0;
            if (game.State == BowlingGame.Phase.Held)
            {
                desktopCharge += Time.deltaTime;
                game.Ball.FollowHand();
                if (Input.GetKeyUp(KeyCode.Space))
                    game.Release(new Vector3(0, 0, Mathf.Lerp(3.5f, 9, Mathf.Clamp01(desktopCharge / 1.2f))), new Vector3(25, 0, 0));
            }
        }

        void OnGUI()
        {
            if (VRActive) return;
            GUI.Label(new Rect(16, 14, 600, 25), "DESKTOP TEST  |  Left / Right: aim   Hold + release SPACE: throw   R: reset");
            if (game != null && game.State == BowlingGame.Phase.Held)
                GUI.Label(new Rect(16, 40, 300, 25), "POWER  " + Mathf.RoundToInt(Mathf.Clamp01(desktopCharge / 1.2f) * 100) + "%");
        }
#endif
    }
}
