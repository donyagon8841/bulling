using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using Unity.XR.Oculus;

namespace QuestBowling.Editor
{
    [InitializeOnLoad]
    public static class BowlingBuild
    {
        public const string ScenePath = "Assets/Bowling/Scenes/Bowling.unity";
        const string CommandPath = "Temp/BowlingCommand.txt";
        static double nextCheck;

        static BowlingBuild() { EditorApplication.update += PollCommand; }

        // A small local command queue lets the open Editor run the same public menu actions.
        // It accepts only the fixed commands below and never executes supplied code.
        static void PollCommand()
        {
            if (EditorApplication.timeSinceStartup < nextCheck || EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer) return;
            nextCheck = EditorApplication.timeSinceStartup + 1;
            if (!File.Exists(CommandPath)) return;
            string command = File.ReadAllText(CommandPath).Trim();
            File.Delete(CommandPath);
            try
            {
                switch (command)
                {
                    case "setup": Setup(); break;
                    case "verify": SmokeTest(); break;
                    case "build": BuildAPK(); break;
                    case "play":
                        EditorSceneManager.OpenScene(ScenePath);
                        EditorApplication.isPlaying = true;
                        break;
                    case "stop": EditorApplication.isPlaying = false; break;
                    case "refresh": AssetDatabase.Refresh(); break;
                    case "snapshot":
                        var liveGame = UnityEngine.Object.FindObjectOfType<BowlingGame>();
                        if (liveGame == null || liveGame.Ball == null) throw new InvalidOperationException("Start the prototype first.");
                        SavePreview(liveGame.Rig.Head);
                        File.WriteAllText("Builds/runtime-status.txt", "Running\nPins: " + liveGame.Pins.Count + "\nState: " + liveGame.State);
                        break;
                    default: throw new ArgumentException("Unknown Bowling command: " + command);
                }
                Directory.CreateDirectory("Builds");
                File.WriteAllText("Builds/last-command.txt", command + " OK " + DateTime.UtcNow.ToString("O"));
            }
            catch (Exception exception)
            {
                Directory.CreateDirectory("Builds");
                File.WriteAllText("Builds/last-command.txt", command + " FAILED\n" + exception);
                Debug.LogException(exception);
            }
        }

        [MenuItem("Bowling/1. Configure Quest 2")]
        public static void Setup()
        {
            Directory.CreateDirectory("Assets/Bowling/Scenes");
            Directory.CreateDirectory("Assets/Bowling/Resources");
            Directory.CreateDirectory("Assets/XR");
            AssetDatabase.Refresh();
            const string materialPath = "Assets/Bowling/Resources/BowlingSurface.mat";
            var surface = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (surface == null)
                AssetDatabase.CreateAsset(new Material(Shader.Find("PocketLanes/SimpleLit")), materialPath);
            else { surface.shader = Shader.Find("PocketLanes/SimpleLit"); EditorUtility.SetDirty(surface); }
            if (!File.Exists(ScenePath))
            {
                var previous = SceneManager.GetActiveScene();
                bool emptyBatchScene = Application.isBatchMode && string.IsNullOrEmpty(previous.path);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, emptyBatchScene ? NewSceneMode.Single : NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                new GameObject("Bowling / runtime scene builder").AddComponent<BowlingGame>();
                EditorSceneManager.SaveScene(scene, ScenePath);
                if (!emptyBatchScene)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    if (previous.IsValid()) SceneManager.SetActiveScene(previous);
                }
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "Prototype";
            PlayerSettings.productName = "Pocket Lanes";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.prototype.pocketlanes");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            // API 32 is bundled with this Unity install; this APK is for local sideloading.
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)32;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.Android.androidTVCompatibility = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;
            PlayerSettings.gpuSkinning = false;
            PlayerSettings.MTRendering = true;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            QualitySettings.antiAliasing = 4;
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.vSyncCount = 0;
            Time.fixedDeltaTime = 1f / 72;
            Time.maximumDeltaTime = 0.1f;

            XRGeneralSettingsPerBuildTarget perTarget;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out perTarget) || perTarget == null)
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(general.Manager, "Unity.XR.Oculus.OculusLoader", BuildTargetGroup.Android))
                throw new BuildFailedException("Could not enable the Oculus Android loader.");
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(general.Manager);
            EditorUtility.SetDirty(perTarget);

            OculusSettings oculus;
            if (!EditorBuildSettings.TryGetConfigObject("Unity.XR.Oculus.Settings", out oculus) || oculus == null)
            {
                oculus = ScriptableObject.CreateInstance<OculusSettings>();
                AssetDatabase.CreateAsset(oculus, "Assets/XR/OculusSettings.asset");
                EditorBuildSettings.AddConfigObject("Unity.XR.Oculus.Settings", oculus, true);
            }
            oculus.TargetQuest2 = true;
            oculus.TargetQuestPro = false;
            oculus.TargetQuest3 = false;
            oculus.m_StereoRenderingModeAndroid = OculusSettings.StereoRenderingModeAndroid.Multiview;
            oculus.SharedDepthBuffer = false;
            oculus.SymmetricProjection = false;
            oculus.SpaceWarp = false;
            EditorUtility.SetDirty(oculus);
            AssetDatabase.SaveAssets();
            Debug.Log("BOWLING: Quest 2 configured. Open Bowling scene and press Play, or Bowling > Build Quest APK.");
        }

        [MenuItem("Bowling/3. Build Quest APK")]
        public static void BuildAPK()
        {
            if (EditorApplication.isPlaying) throw new BuildFailedException("Exit Play Mode before building.");
            Setup();
            Directory.CreateDirectory("Builds");
            // The target switch needs a domain reload. Resume from the explicit command queue.
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                File.WriteAllText(CommandPath, "build");
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    File.Delete(CommandPath);
                    throw new BuildFailedException("Android target switch failed. Install Android Build Support for this Editor.");
                }
                return;
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/PocketLanes-Quest2.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            File.WriteAllText("Builds/build-report.txt", report.summary.result + "\nErrors: " + report.summary.totalErrors
                + "\nWarnings: " + report.summary.totalWarnings + "\nBytes: " + report.summary.totalSize
                + "\nDuration: " + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Quest APK build failed; see the Unity Console and Builds/build-report.txt.");
            Debug.Log("BOWLING: APK ready at Builds/PocketLanes-Quest2.apk");
        }

        [MenuItem("Bowling/2. Verify physics and scoring")]
        public static void SmokeTest()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before running smoke tests.");
            Setup();
            Directory.CreateDirectory("Builds");
            if (Application.isBatchMode) EditorSceneManager.OpenScene(ScenePath);
            if (UnityEngine.Object.FindObjectsOfType<Rigidbody>().Length > 0)
                throw new InvalidOperationException("Open the Bowling bootstrap scene before verification so other scenes' rigidbodies are not simulated.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var simulationMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                var game = new GameObject("Test game").AddComponent<BowlingGame>();
                game.Initialize();
                var physics = scene.GetPhysicsScene();
                Step(game, physics, 2);
                Require(game.Pins.Count == 10 && game.Pins.All(pin => !pin.IsDown), "Ten pins stay upright at rest");
                SavePreview(game.Rig.Head);

                Throw(game, new Vector3(0, 0.14f, 1.3f), new Vector3(0, 0, 7));
                Step(game, physics, 16);
                Require(game.Total > 0 && game.Total <= 10, "A real physics throw knocks pins down: " + game.Total);
                Require(game.State == BowlingGame.Phase.Ready, "Ball returns after the throw");

                game.NewSession();
                Step(game, physics, 1);
                Throw(game, new Vector3(0.91f, 0.14f, 1.3f), new Vector3(0, 0, 6));
                Step(game, physics, 16);
                Require(game.Total == 0 && game.Roll == 2, "Gutter ball scores zero and advances to second throw (total=" + game.Total + ", roll=" + game.Roll + ", rack=" + game.Rack + ", state=" + game.State + ")\n" + string.Join("\n", game.Pins.Select(pin => pin.name + " " + pin.transform.position + " up=" + pin.transform.up)));

                game.NewSession();
                Throw(game, new Vector3(0, 0.4f, 0), Vector3.zero);
                Step(game, physics, 16);
                Require(game.Total == 0 && game.State == BowlingGame.Phase.Ready, "Dropped ball recovers without locking the game");

                game.NewSession();
                ForcePinfall(game, 10);
                Require(game.Total == 10 && game.State == BowlingGame.Phase.Result, "Strike scores exactly ten");
                game.Tick(2.3f);
                Require(game.Rack == 2 && game.Roll == 1 && game.Pins.All(pin => pin.gameObject.activeSelf && !pin.IsDown), "Strike resets the rack");

                game.NewSession();
                ForcePinfall(game, 4);
                game.Tick(2.3f);
                Require(game.Roll == 2 && game.Pins.Count(pin => pin.gameObject.activeSelf) == 6, "First throw removes only fallen pins");
                ForcePinfall(game, 6);
                Require(game.Total == 10, "Spare does not double count pins");
                game.Tick(2.3f);
                Require(game.Rack == 2 && game.Roll == 1, "Second throw starts a fresh rack");

                game.NewSession();
                game.Grab(game.Rig.Head.transform);
                game.ReturnBall();
                Require(game.State == BowlingGame.Phase.Ready && !game.Ball.IsHeld && game.Ball.Body.isKinematic, "Tracking-loss recovery returns held ball");
                Require(game.Total == 0 && game.Rack == 1, "New session resets score");
                File.WriteAllText("Builds/verification.txt", "PASS\n10 stable pins\nPhysical center throw hits pins\nAutomatic ball return\nGutter: zero score\nDropped-ball recovery\nStrike reset\nSpare and no double counting\nSecond throw rack reset\nHeld-ball recovery\nNew-session reset\n");
                Debug.Log("BOWLING: all physics and scoring checks passed.");
            }
            catch (Exception exception)
            {
                File.WriteAllText("Builds/verification.txt", "FAIL\n" + exception);
                throw;
            }
            finally
            {
                Physics.simulationMode = simulationMode;
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }
        }

        static void Step(BowlingGame game, PhysicsScene physics, float seconds)
        {
            for (int i = 0; i < Mathf.CeilToInt(seconds * 72); i++)
            {
                physics.Simulate(1f / 72);
                game.Tick(1f / 72);
            }
        }

        static void Throw(BowlingGame game, Vector3 position, Vector3 velocity)
        {
            game.Grab(game.Rig.Head.transform);
            game.Release(velocity, new Vector3(velocity.z / BowlingBall.Radius, 0, 0));
            game.Ball.transform.position = position;
            game.Ball.Body.position = position;
            Physics.SyncTransforms();
        }

        static void ForcePinfall(BowlingGame game, int count)
        {
            Throw(game, new Vector3(0, 0.2f, 0), Vector3.zero);
            foreach (var pin in game.Pins.Where(pin => pin.gameObject.activeSelf).Take(count))
                pin.transform.rotation = Quaternion.Euler(90, 0, 0);
            game.Tick(13);
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("Bowling verification failed: " + message);
            Debug.Log("BOWLING PASS: " + message);
        }

        static void SavePreview(Camera camera)
        {
            var target = new RenderTexture(1280, 800, 24);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                pixels.Apply();
                File.WriteAllBytes("Builds/preview.png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
