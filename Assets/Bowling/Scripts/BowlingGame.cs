using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuestBowling
{
    public sealed class BowlingGame : MonoBehaviour
    {
        public enum Phase { Ready, Held, Rolling, Result }
        public Phase State { get; private set; }
        public BowlingBall Ball { get; private set; }
        public readonly List<BowlingPin> Pins = new List<BowlingPin>();
        public int Total { get; private set; }
        public int Rack { get; private set; } = 1;
        public int Roll { get; private set; } = 1;
        public int RackScore { get; private set; }
        public QuestRig Rig { get; private set; }
        public static readonly Vector3 DockPosition = new Vector3(0.65f, 0.94f, -0.1f);

        TextMesh score, status;
        float rollTime, quietTime, resultTime;
        bool newRack;
        string resultMessage = "";
        Material wood, dark, white, red, teal, gold;
        PhysicMaterial lanePhysics, pinPhysics;
        readonly List<Object> ownedAssets = new List<Object>();
        bool initialized;

        void Awake() { if (Application.isPlaying) Initialize(); }

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            Application.targetFrameRate = 72;
            Time.fixedDeltaTime = 1f / 72f;
            Time.maximumDeltaTime = 0.1f;
            QualitySettings.vSyncCount = 0;
            QualitySettings.antiAliasing = 4;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.58f, 0.63f, 0.7f);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            wood = Material("Lane / maple", new Color(0.66f, 0.40f, 0.19f));
            dark = Material("Midnight", new Color(0.035f, 0.055f, 0.085f));
            white = Material("Porcelain", new Color(0.94f, 0.95f, 1));
            red = Material("Pin stripe", new Color(0.9f, 0.1f, 0.15f));
            teal = Material("Mint", new Color(0.14f, 0.85f, 0.75f));
            gold = Material("Lane inlay", new Color(0.92f, 0.68f, 0.35f));
            lanePhysics = new PhysicMaterial("Lane friction") { dynamicFriction = 0.08f, staticFriction = 0.12f,
                bounciness = 0.08f, frictionCombine = PhysicMaterialCombine.Minimum, bounceCombine = PhysicMaterialCombine.Minimum };
            pinPhysics = new PhysicMaterial("Pin friction") { dynamicFriction = 0.28f, staticFriction = 0.3f,
                bounciness = 0.12f, frictionCombine = PhysicMaterialCombine.Average };
            ownedAssets.Add(lanePhysics);
            ownedAssets.Add(pinPhysics);
            BuildLane();
            BuildPins();
            var ballObject = Shape("Bowling ball", PrimitiveType.Sphere, DockPosition, Vector3.one * BowlingBall.Radius * 2, teal, true);
            ballObject.GetComponent<Collider>().sharedMaterial = lanePhysics;
            ballObject.AddComponent<Rigidbody>();
            Ball = ballObject.AddComponent<BowlingBall>();
            Ball.Initialize();
            AddBallMark(ballObject.transform, new Vector3(0, 0.37f, -0.32f));
            AddBallMark(ballObject.transform, new Vector3(-0.13f, 0.2f, -0.43f));
            AddBallMark(ballObject.transform, new Vector3(0.13f, 0.2f, -0.43f));
            var rigObject = new GameObject("Player / head and Touch controllers");
            rigObject.transform.SetParent(transform);
            Rig = rigObject.AddComponent<QuestRig>();
            Rig.Initialize(this, teal, white);
            NewSession();
        }

        void BuildLane()
        {
            Box("Approach", new Vector3(0, -0.12f, -1.5f), new Vector3(4.6f, 0.24f, 5), dark, true);
            Box("Lane", new Vector3(0, -0.1f, 5.5f), new Vector3(1.5f, 0.2f, 9), wood, true).GetComponent<Collider>().sharedMaterial = lanePhysics;
            Box("Foul line", new Vector3(0, 0.003f, 1), new Vector3(1.5f, 0.006f, 0.05f), teal);
            // Flat, lowered gutters are intentionally simple; the ball cannot bounce back onto the lane.
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Gutter", new Vector3(side * 0.91f, -0.22f, 5.5f), new Vector3(0.32f, 0.08f, 9), dark, true);
                Box("Outside rail", new Vector3(side * 1.12f, 0.04f, 5.5f), new Vector3(0.1f, 0.3f, 9.2f), dark, true);
                Box("Edge light", new Vector3(side * 1.12f, 0.194f, 5.5f), new Vector3(0.025f, 0.006f, 9), teal);
            }
            for (int x = -5; x <= 5; x++)
                Box("Maple board seam", new Vector3(x * 0.125f, 0.002f, 5.5f), new Vector3(0.004f, 0.004f, 9), gold);
            for (int x = -2; x <= 2; x++)
            {
                var aim = Box("Aim marker", new Vector3(x * 0.22f, 0.006f, 2.9f + Mathf.Abs(x) * 0.13f), new Vector3(0.065f, 0.006f, 0.065f), dark);
                aim.transform.rotation = Quaternion.Euler(0, 45, 0);
            }
            Box("Catch pit", new Vector3(0, -0.3f, 10.7f), new Vector3(2.4f, 0.15f, 1.4f), dark, true);
            Box("Back wall", new Vector3(0, 1.6f, 11.5f), new Vector3(5, 3.8f, 0.25f), dark, true);
            Box("Score panel", new Vector3(0, 2.3f, 11.34f), new Vector3(4.2f, 1.75f, 0.05f), dark);
            Label("Title", "POCKET LANES", new Vector3(0, 2.85f, 11.29f), 0.38f, teal.color);
            score = Label("Score", "", new Vector3(0, 2.3f, 11.28f), 0.24f, Color.white);
            status = Label("Status", "", new Vector3(0, 1.82f, 11.27f), 0.22f, teal.color);
            Box("Ball stand", new Vector3(0.65f, 0.4f, -0.1f), new Vector3(0.32f, 0.8f, 0.32f), dark, true);
            Box("Ball stand rim", new Vector3(0.65f, 0.805f, -0.1f), new Vector3(0.34f, 0.02f, 0.34f), teal);
            Box("Instruction board", new Vector3(-1.25f, 1.22f, 1.5f), new Vector3(1.3f, 0.78f, 0.08f), dark);
            Label("Help", "HOLD GRIP TO GRAB\nSWING + RELEASE TO ROLL\n\nA: RETURN BALL   B: RESET\nX: CENTER VIEW", new Vector3(-1.25f, 1.23f, 1.45f), 0.047f, Color.white);
            var light = new GameObject("Soft overhead light").AddComponent<Light>();
            light.transform.SetParent(transform);
            light.type = LightType.Directional;
            light.intensity = 0.9f;
            light.shadows = LightShadows.None;
            light.transform.rotation = Quaternion.Euler(55, -25, 0);
        }

        void BuildPins()
        {
            // One shared lathed mesh, one convex collider per pin.
            var mesh = PinMesh();
            ownedAssets.Add(mesh);
            for (int row = 0; row < 4; row++)
            for (int column = 0; column <= row; column++)
            {
                var position = new Vector3((column - row * 0.5f) * 0.29f, 0.008f, 8.25f + row * 0.255f);
                var pinObject = new GameObject("Pin " + (Pins.Count + 1));
                pinObject.transform.SetParent(transform);
                pinObject.transform.position = position;
                pinObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                pinObject.AddComponent<MeshRenderer>().sharedMaterial = white;
                var collider = pinObject.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;
                collider.sharedMaterial = pinPhysics;
                pinObject.AddComponent<Rigidbody>();
                var pin = pinObject.AddComponent<BowlingPin>();
                pin.Initialize(position);
                Pins.Add(pin);
                foreach (float y in new[] { 0.34f, 0.375f })
                {
                    var stripe = Shape("Red neck band", PrimitiveType.Cylinder, position + Vector3.up * y,
                        new Vector3(0.084f, 0.009f, 0.084f), red);
                    stripe.transform.SetParent(pinObject.transform, true);
                }
            }
        }

        Mesh PinMesh()
        {
            float[] heights = { 0, 0.025f, 0.09f, 0.17f, 0.24f, 0.30f, 0.34f, 0.38f, 0.42f, 0.46f, 0.48f };
            float[] radii = { 0.063f, 0.075f, 0.095f, 0.093f, 0.072f, 0.045f, 0.039f, 0.04f, 0.058f, 0.05f, 0.015f };
            const int sides = 12;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int row = 0; row < heights.Length; row++)
            for (int side = 0; side < sides; side++)
            {
                float angle = side * Mathf.PI * 2 / sides;
                vertices.Add(new Vector3(Mathf.Cos(angle) * radii[row], heights[row], Mathf.Sin(angle) * radii[row]));
                if (row == 0) continue;
                int a = (row - 1) * sides + side, b = (row - 1) * sides + (side + 1) % sides;
                int c = row * sides + side, d = row * sides + (side + 1) % sides;
                triangles.AddRange(new[] { a, c, b, b, c, d });
            }
            int bottom = vertices.Count;
            vertices.Add(Vector3.zero);
            vertices.Add(new Vector3(0, heights[heights.Length - 1], 0));
            for (int i = 0; i < sides; i++)
            {
                triangles.AddRange(new[] { bottom, i, (i + 1) % sides });
                int top = (heights.Length - 1) * sides;
                triangles.AddRange(new[] { bottom + 1, top + (i + 1) % sides, top + i });
            }
            var mesh = new Mesh { name = "Low poly bowling pin" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        Material Material(string label, Color color)
        {
            // Resources asset keeps this mobile shader in Android builds (no Shader.Find stripping).
            var template = Resources.Load<Material>("BowlingSurface");
            var material = template != null ? new Material(template) : new Material(Shader.Find("PocketLanes/SimpleLit"));
            material.name = label;
            material.color = color;
            ownedAssets.Add(material);
            return material;
        }

        GameObject Box(string label, Vector3 position, Vector3 scale, Material material, bool solid = false)
            => Shape(label, PrimitiveType.Cube, position, scale, material, solid);

        GameObject Shape(string label, PrimitiveType type, Vector3 position, Vector3 scale, Material material, bool solid = false)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = label;
            obj.transform.SetParent(transform);
            obj.transform.position = position;
            obj.transform.localScale = scale;
            var renderer = obj.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (!solid)
            {
                obj.GetComponent<Collider>().enabled = false;
                if (Application.isPlaying) Destroy(obj.GetComponent<Collider>());
                else DestroyImmediate(obj.GetComponent<Collider>());
            }
            return obj;
        }

        void AddBallMark(Transform parent, Vector3 position)
        {
            var mark = Shape("Finger hole mark", PrimitiveType.Sphere, Vector3.zero, Vector3.one, dark);
            mark.transform.SetParent(parent, false);
            mark.transform.localPosition = position;
            mark.transform.localScale = Vector3.one * 0.11f;
        }

        TextMesh Label(string label, string text, Vector3 position, float size, Color color)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform);
            obj.transform.position = position;
            var mesh = obj.AddComponent<TextMesh>();
            mesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.GetComponent<MeshRenderer>().sharedMaterial = mesh.font.material;
            mesh.text = text;
            mesh.fontSize = 64;
            mesh.characterSize = size * (10f / mesh.fontSize);
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            return mesh;
        }

        public bool Grab(Transform hand)
        {
            if (State != Phase.Ready) return false;
            Ball.Grab(hand);
            State = Phase.Held;
            UpdateScore();
            return true;
        }

        public void Release(Vector3 velocity, Vector3 spin)
        {
            if (State != Phase.Held) return;
            Ball.Release(velocity, spin);
            State = Phase.Rolling;
            rollTime = quietTime = 0;
            UpdateScore();
        }

        public void ReturnBall()
        {
            if (State == Phase.Rolling || State == Phase.Result) return;
            Ball.Dock(DockPosition);
            State = Phase.Ready;
            UpdateScore();
        }

        public void NewSession()
        {
            Total = 0;
            Rack = 1;
            ResetRack();
        }

        void ResetRack()
        {
            Roll = 1;
            RackScore = 0;
            foreach (var pin in Pins) pin.ResetPin();
            Ball.Dock(DockPosition);
            State = Phase.Ready;
            rollTime = quietTime = resultTime = 0;
            UpdateScore();
        }

        void Update() { if (initialized) Tick(Time.deltaTime); }

        public void Tick(float dt)
        {
            if (State == Phase.Rolling)
            {
                rollTime += dt;
                bool quiet = Ball.Body.IsSleeping() || Ball.Body.velocity.sqrMagnitude < 0.035f;
                foreach (var pin in Pins)
                    if (pin.gameObject.activeSelf && (pin.Body.velocity.sqrMagnitude > 0.02f || pin.Body.angularVelocity.sqrMagnitude > 0.08f)) quiet = false;
                quietTime = quiet ? quietTime + dt : 0;
                if (rollTime >= 2f && (quietTime > 1f || rollTime > 12f)) ResolveRoll();
            }
            else if (State == Phase.Result)
            {
                resultTime += dt;
                if (resultTime < 2.2f) return;
                if (newRack) { Rack++; ResetRack(); }
                else { Roll = 2; Ball.Dock(DockPosition); State = Phase.Ready; UpdateScore(); }
            }
        }

        void ResolveRoll()
        {
            int down = 0;
            foreach (var pin in Pins)
            {
                if (!pin.gameObject.activeSelf) continue;
                if (pin.IsDown) { down++; pin.gameObject.SetActive(false); }
                else { pin.Body.velocity = Vector3.zero; pin.Body.angularVelocity = Vector3.zero; pin.Body.Sleep(); }
            }
            RackScore += down;
            Total += down;
            newRack = Roll == 2 || RackScore == 10;
            resultMessage = RackScore == 10 ? (Roll == 1 ? "STRIKE!" : "SPARE!") : down + " PINS DOWN";
            State = Phase.Result;
            resultTime = 0;
            Ball.Dock(DockPosition);
            UpdateScore();
        }

        void UpdateScore()
        {
            if (score == null) return;
            score.text = "RACK " + Rack.ToString("00") + "    /    BALL " + Roll + " OF 2\nPINS " + RackScore + "/10     TOTAL " + Total;
            status.text = State == Phase.Result ? resultMessage : State == Phase.Rolling ? "NICE ROLL. . ." : State == Phase.Held ? "SWING + RELEASE" : "HOLD GRIP TO BOWL";
        }

        void OnDestroy()
        {
            foreach (var asset in ownedAssets)
                if (asset != null) { if (Application.isPlaying) Destroy(asset); else DestroyImmediate(asset); }
        }
    }
}
