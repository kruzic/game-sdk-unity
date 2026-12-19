using System.IO;
using System.Linq;
using Kruzic.GameSDK.Netcode;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Kruzic.Samples.Tanks.Editor
{
    // Builds the tank prefab and the arena scene from the sample's art, so the sample ships
    // no hand-made scene. Run it once after importing: Kružić > Tenkovi > Napravite scenu.
    // Batch mode: -executeMethod Kruzic.Samples.Tanks.Editor.TanksSceneBuilder.BuildAndMakeWebGL
    public static class TanksSceneBuilder
    {
        [MenuItem("Kružić/Tenkovi/Napravite scenu")]
        public static void Build()
        {
            var root = SampleRoot();
            var generated = root + "/Generated";
            Directory.CreateDirectory(generated);

            InstallTemplate(root);
            var tank = BuildTankPrefab(root, generated);
            BuildScene(root, generated, tank);
            ConfigurePlayer();
            AssetDatabase.SaveAssets();
            Debug.Log("[Tenkovi] Scena je napravljena: " + generated + "/Tanks.unity");
        }

        public static void BuildAndMakeWebGL()
        {
            Build();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SampleRoot() + "/Generated/Tanks.unity" },
                locationPathName = "Builds/Tanks",
                target = BuildTarget.WebGL,
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static string SampleRoot()
        {
            var guid = AssetDatabase.FindAssets("TanksSceneBuilder t:MonoScript").First();
            return Path.GetDirectoryName(Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(guid))).Replace('\\', '/');
        }

        static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new FileNotFoundException("[Tenkovi] Nema " + path);
            return asset;
        }

        static GameObject BuildTankPrefab(string root, string generated)
        {
            var go = new GameObject("Tank");
            var controller = go.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 1.5f, 0f);
            controller.radius = 2f;
            controller.height = 3f;
            controller.skinWidth = 0.1f;
            go.AddComponent<NetworkObject>();
            var tank = go.AddComponent<Tank>();

            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(root + "/Art/TankModel/BasePrefab.prefab"), go.transform);
            tank.projectileMount = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "ProjectileMount");
            if (!tank.projectileMount) tank.projectileMount = go.transform;

            var bar = new GameObject("HealthBar");
            bar.transform.SetParent(go.transform, false);
            bar.transform.localPosition = new Vector3(0f, 5f, 0f);
            var text = bar.AddComponent<TextMesh>();
            text.anchor = TextAnchor.MiddleCenter;
            text.characterSize = 0.25f;
            text.fontSize = 48;
            text.color = new Color(1f, 0.3f, 0.3f);
            text.font = Load<Font>(root + "/Art/Font/Manrope-Bold.ttf");
            bar.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            tank.healthBar = text;

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, generated + "/Tank.prefab");
            Object.DestroyImmediate(go);
            // Save once more so NetworkObject's GlobalObjectIdHash (set on validate) is written to disk
            AssetDatabase.ImportAsset(generated + "/Tank.prefab", ImportAssetOptions.ForceUpdate);
            prefab = Load<GameObject>(generated + "/Tank.prefab");
            PrefabUtility.SavePrefabAsset(prefab);
            return prefab;
        }

        static void BuildScene(string root, string generated, GameObject tankPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Camera.main.gameObject.AddComponent<TanksCamera>();
            Camera.main.clearFlags = CameraClearFlags.SolidColor;
            Camera.main.backgroundColor = new Color(0.1f, 0.12f, 0.16f);
            Camera.main.farClipPlane = 300f;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = Vector3.one * (TanksArena.HalfSize / 5f);
            ground.GetComponent<Renderer>().sharedMaterial = Load<Material>(root + "/Art/Dirt/Dirt.mat");

            var wallMaterial = SaveMaterial(generated + "/Wall.mat", new Color(0.35f, 0.33f, 0.3f));
            var crateMaterial = SaveMaterial(generated + "/Crate.mat", new Color(0.55f, 0.4f, 0.25f));
            var h = TanksArena.HalfSize;
            Block("Wall N", new Vector3(0, 2f, h), new Vector3(2 * h + 2, 4, 2), wallMaterial);
            Block("Wall S", new Vector3(0, 2f, -h), new Vector3(2 * h + 2, 4, 2), wallMaterial);
            Block("Wall E", new Vector3(h, 2f, 0), new Vector3(2, 4, 2 * h + 2), wallMaterial);
            Block("Wall W", new Vector3(-h, 2f, 0), new Vector3(2, 4, 2 * h + 2), wallMaterial);
            // Cover in a ring around the middle, away from the corner spawns
            Block("Crate", new Vector3(0, 2f, 0), new Vector3(5, 4, 5), crateMaterial);
            foreach (var p in new[] { new Vector3(12, 0, 0), new Vector3(-12, 0, 0), new Vector3(0, 0, 12), new Vector3(0, 0, -12) })
                Block("Crate", p + Vector3.up * 2f, new Vector3(3, 4, 3), crateMaterial);
            foreach (var p in new[] { new Vector3(14, 0, 14), new Vector3(-14, 0, 14), new Vector3(14, 0, -14), new Vector3(-14, 0, -14) })
                Block("Crate", p + Vector3.up * 2f, new Vector3(6, 4, 1.5f), crateMaterial).transform.rotation = Quaternion.Euler(0, p.x * p.z > 0 ? -45 : 45, 0);

            var network = new GameObject("NetworkManager");
            var manager = network.AddComponent<NetworkManager>();
            var transport = network.AddComponent<KruzicTransport>();
            if (manager.NetworkConfig == null) manager.NetworkConfig = new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.PlayerPrefab = tankPrefab;

            var game = new GameObject("Game").AddComponent<TanksGame>();
            game.font = Load<Font>(root + "/Art/Font/Manrope-Bold.ttf");
            game.shellMaterial = Load<Material>(root + "/Art/TankProjectile.mat");
            game.shotSound = Load<AudioClip>(root + "/Art/Sounds/hjm-tesla_sound_shot.mp3");
            game.explosionSound = Load<AudioClip>(root + "/Art/Sounds/8bit_gunloop_explosion.mp3");

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var path = generated + "/Tanks.unity";
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
        }

        static Material SaveMaterial(string path, Color color)
        {
            var material = new Material(Shader.Find("Standard")) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static GameObject Block(string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.isStatic = true;
            go.transform.position = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        // Unity only looks for WebGL templates in Assets/WebGLTemplates
        static void InstallTemplate(string root)
        {
            Directory.CreateDirectory("Assets/WebGLTemplates/Kruzic");
            File.Copy(root + "/Template/index.html", "Assets/WebGLTemplates/Kruzic/index.html", true);
            AssetDatabase.ImportAsset("Assets/WebGLTemplates/Kruzic/index.html");
            PlayerSettings.WebGL.template = "PROJECT:Kruzic";
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.productName = "Tenkovi";
            PlayerSettings.runInBackground = true; // the host keeps serving while its tab is hidden
            // Gzip with a JS fallback works on any host, whatever Content-Encoding it sends
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            // The sample reads the old Input Manager; "Both" keeps the Input System package working too
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            var handler = settings ? new SerializedObject(settings).FindProperty("activeInputHandler") : null;
            if (handler != null && handler.intValue == 1)
            {
                handler.intValue = 2;
                handler.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                Debug.LogWarning("[Tenkovi] Active Input Handling je sada \"Both\": ponovo pokrenite Unity.");
            }
        }
    }
}
