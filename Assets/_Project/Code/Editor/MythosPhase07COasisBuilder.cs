#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoreMountains.TopDownEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit, idempotent edit-time builder for the approved Win 07C Oasis.
/// It uses Unity serialization APIs and never runs automatically.
/// </summary>
internal static class MythosPhase07COasisBuilder
{
    private const string MenuPath = "Mythos/Phase 07C/Build Oasis Arrival";
    private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu/MainMenu.unity";
    private const string OasisScenePath = "Assets/_Project/Scenes/Oasis/Oasis.unity";
    private const string SeerPrefabPath = "Assets/_Project/Prefabs/MinimalCharacter 1.prefab";
    private const string BubblePrefabPath = "Assets/_Project/Prefabs/Oasis/OasisArrivalBubble.prefab";
    private const string BubbleMaterialPath = "Assets/_Project/Art/Materials/Oasis/Mat_OasisArrivalBubble.mat";
    private const string WaterMaterialPath = "Assets/_Project/Art/Materials/water/Mat_Water_Oasis.mat";
    private const string SandMaterialPath = "Assets/_Project/Art/Materials/sand/Mat_Sand.mat";
    private const string ReportPath = "Library/Phase07COasisBuildReport.txt";
    private const string ManagedRootName = "_OasisGameplay";
    private static readonly Vector3 ArrivalPosition = new Vector3(13.8f, 0.78f, 12.7f);

    [MenuItem(MenuPath)]
    private static void BuildFromMenu()
    {
        Build(showDialog: true);
    }

    [MenuItem(MenuPath, true)]
    private static bool CanBuild()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               !EditorApplication.isCompiling &&
               !EditorApplication.isUpdating;
    }

    private static void Build(bool showDialog)
    {
        StringBuilder report = new StringBuilder();
        SceneSetup[] originalSetup = EditorSceneManager.GetSceneManagerSetup();

        try
        {
            Require(EditorApplication.isPlayingOrWillChangePlaymode == false,
                "Cannot build Oasis while entering or running Play Mode.");
            Require(EditorApplication.isCompiling == false && EditorApplication.isUpdating == false,
                "Wait for Unity compilation and asset updates to finish.");
            Require(EditorSceneManager.GetSceneManagerSetup().All(item => !item.isLoaded ||
                !SceneManager.GetSceneByPath(item.path).isDirty),
                "Save or discard currently dirty scenes before building Oasis.");
            Require(File.Exists(MainMenuScenePath), $"Missing {MainMenuScenePath}");
            Require(File.Exists(SeerPrefabPath), $"Missing {SeerPrefabPath}");

            Append(report, "WIN 07C OASIS ARRIVAL BUILD");
            Append(report, $"Started: {DateTime.Now:O}");

            EnsureAssetFolder("Assets/_Project/Scenes/Oasis");
            EnsureAssetFolder("Assets/_Project/Prefabs/Oasis");
            EnsureAssetFolder("Assets/_Project/Art/Materials/Oasis");

            if (!File.Exists(OasisScenePath))
            {
                Require(AssetDatabase.CopyAsset(MainMenuScenePath, OasisScenePath),
                    "Unity could not copy the Main Menu environment to the Oasis scene.");
                AssetDatabase.ImportAsset(OasisScenePath, ImportAssetOptions.ForceSynchronousImport);
                Append(report, "Created Oasis scene from the existing Main Menu environment.");
            }
            else
            {
                Append(report, "Existing Oasis scene GUID preserved; managed gameplay content will be reconciled.");
            }

            Scene oasis = EditorSceneManager.OpenScene(OasisScenePath, OpenSceneMode.Single);
            Require(oasis.IsValid() && oasis.isLoaded, "Unity could not open the Oasis scene.");
            Require(GetSceneComponents<Renderer>(oasis).Length > 0 ||
                    GetSceneComponents<Terrain>(oasis).Length > 0,
                "Oasis scene does not contain reusable environment geometry.");

            StripMenuOnlyObjects(oasis, report);
            DestroyManagedRootIfPresent(oasis);

            Material bubbleMaterial = EnsureBubbleMaterial();
            GameObject bubblePrefab = EnsureBubblePrefab(bubbleMaterial);
            BuildGameplayRoot(oasis, bubblePrefab, report);
            ValidateOasisScene(oasis, bubblePrefab);
            Require(EditorSceneManager.SaveScene(oasis), "Unity failed to save Oasis.unity.");
            Append(report, "Saved Oasis scene through Unity serialization.");

            ConfigureMainMenu(report);
            RegisterOasisBuildScene(report);
            ValidateSavedAssets();

            EditorSceneManager.RestoreSceneManagerSetup(originalSetup);
            Append(report, "Restored the creator's original open-scene setup.");
            Append(report, "SUCCESS: Win 07C edit-time build and static validation completed.");

            File.WriteAllText(ReportPath, report.ToString());
            AssetDatabase.SaveAssets();
            Debug.Log("[Phase07C] Oasis arrival build completed.\n" + report);

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Win 07C Oasis Complete",
                    "The Oasis scene, arrival bubble, New Game route, and build settings were created and statically validated. Review the Console and then perform the creator Play Mode acceptance walkthrough.",
                    "OK"
                );
            }
        }
        catch (Exception exception)
        {
            Append(report, "FAILED: " + exception.Message);
            Append(report, exception.ToString());
            File.WriteAllText(ReportPath, report.ToString());
            TryRestoreSetup(originalSetup);
            Debug.LogError("[Phase07C] Oasis build failed.\n" + report);

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Win 07C Oasis Build Failed",
                    exception.Message + "\n\nSee Console and " + ReportPath + ".",
                    "OK"
                );
            }
        }
    }

    private static void StripMenuOnlyObjects(Scene scene, StringBuilder report)
    {
        HashSet<GameObject> destroyRoots = new HashSet<GameObject>();
        foreach (MainMenuUI menu in GetSceneComponents<MainMenuUI>(scene))
        {
            destroyRoots.Add(menu.transform.root.gameObject);
        }
        foreach (EventSystem eventSystem in GetSceneComponents<EventSystem>(scene))
        {
            destroyRoots.Add(eventSystem.transform.root.gameObject);
        }
        foreach (Camera camera in GetSceneComponents<Camera>(scene))
        {
            destroyRoots.Add(camera.transform.root.gameObject);
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Audio_Ambience")
            {
                destroyRoots.Add(root);
            }
        }

        foreach (GameObject root in destroyRoots)
        {
            Object.DestroyImmediate(root);
        }

        Require(GetSceneComponents<MainMenuUI>(scene).Length == 0, "MainMenuUI remained in Oasis.");
        Require(GetSceneComponents<EventSystem>(scene).Length == 0, "Scene EventSystem remained in Oasis.");
        Require(GetSceneComponents<Camera>(scene).Length == 0, "Scene camera remained in Oasis.");
        Append(report, "Removed Main Menu UI, EventSystem, scene camera, and menu ambience from the gameplay scene.");
    }

    private static void DestroyManagedRootIfPresent(Scene scene)
    {
        GameObject[] matches = scene.GetRootGameObjects()
            .Where(root => root.name == ManagedRootName)
            .ToArray();
        Require(matches.Length <= 1, "Multiple managed Oasis gameplay roots exist.");
        if (matches.Length == 1)
        {
            Object.DestroyImmediate(matches[0]);
        }
    }

    private static void BuildGameplayRoot(Scene scene, GameObject bubblePrefab, StringBuilder report)
    {
        GameObject root = new GameObject(ManagedRootName);
        SceneManager.MoveGameObjectToScene(root, scene);

        GameObject managerObject = CreateChild(root.transform, "LevelManager");
        LevelManager manager = managerObject.AddComponent<LevelManager>();
        BoxCollider bounds = managerObject.AddComponent<BoxCollider>();
        bounds.center = new Vector3(13.8f, 4f, 14f);
        bounds.size = new Vector3(48f, 16f, 52f);
        bounds.isTrigger = true;
        manager.UseLevelBounds = true;
        manager.IntroFadeDuration = 0.75f;
        manager.SpawnDelay = 0f;
        manager.SceneCharacters = new List<Character>();

        GameObject seerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SeerPrefabPath);
        Character seerCharacter = seerPrefab == null ? null : seerPrefab.GetComponent<Character>();
        Require(seerCharacter != null, "Authoritative Seer prefab has no Character component.");
        Require(seerPrefab.GetComponent<PlayerPersistOnce>() != null &&
                seerPrefab.GetComponent<PersistentPlayerScenePlacement>() != null,
            "Authoritative Seer prefab is missing its persistence contract.");
        manager.PlayerPrefabs = new[] { seerCharacter };

        GameObject arrival = CreateChild(root.transform, "Spawn_OasisArrival");
        arrival.transform.SetPositionAndRotation(ArrivalPosition, Quaternion.identity);
        CheckPoint checkpoint = arrival.AddComponent<CheckPoint>();
        checkpoint.FacingDirection = Character.FacingDirections.North;
        SpawnPoint spawnPoint = arrival.AddComponent<SpawnPoint>();
        SerializedObject serializedSpawn = new SerializedObject(spawnPoint);
        serializedSpawn.FindProperty("spawnName").stringValue = "OasisArrival";
        serializedSpawn.ApplyModifiedPropertiesWithoutUndo();
        manager.InitialSpawnPoint = checkpoint;
        manager.CurrentCheckpoint = checkpoint;
        manager.PointsOfEntry = new[] { arrival.transform };

        GameObject support = CreateCube(
            root.transform,
            "OasisWaterSupport",
            new Vector3(13.8f, 0.48f, 12.7f),
            new Vector3(28f, 0.5f, 26f),
            null,
            false
        );
        support.GetComponent<BoxCollider>().isTrigger = false;

        EnsureVisibleWater(root.transform);
        BuildBoundaries(root.transform);
        BuildPrototypeShore(root.transform);

        GameObject sequence = CreateChild(root.transform, "OasisArrivalSequence");
        OasisArrivalController controller = sequence.AddComponent<OasisArrivalController>();
        SerializedObject serializedController = new SerializedObject(controller);
        serializedController.FindProperty("arrivalBubblePrefab").objectReferenceValue = bubblePrefab;
        serializedController.FindProperty("movementReleaseDeadzone").floatValue = 0.35f;
        serializedController.FindProperty("minimumRestDuration").floatValue = 0.35f;
        serializedController.ApplyModifiedPropertiesWithoutUndo();

        Append(report, "Created one LevelManager, shared OasisArrival checkpoint/spawn, concealed support, boundaries, water presentation, prototype shore, and arrival controller.");
    }

    private static void EnsureVisibleWater(Transform parent)
    {
        bool hasVisibleWater = parent.gameObject.scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Renderer>(true))
            .Any(renderer => renderer.gameObject.activeInHierarchy && renderer.enabled &&
                renderer.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0);
        if (hasVisibleWater)
        {
            return;
        }

        Material water = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
        Require(water != null, "No visible Main Menu water or project Oasis water material was available.");
        GameObject surface = GameObject.CreatePrimitive(PrimitiveType.Plane);
        surface.name = "OasisWaterSurface";
        surface.transform.SetParent(parent, false);
        surface.transform.position = new Vector3(13.8f, 1.1f, 12.7f);
        surface.transform.localScale = new Vector3(2.8f, 1f, 2.6f);
        Object.DestroyImmediate(surface.GetComponent<Collider>());
        surface.GetComponent<Renderer>().sharedMaterial = water;
    }

    private static void BuildBoundaries(Transform parent)
    {
        CreateCube(parent, "Boundary_West", new Vector3(-0.7f, 2f, 13f), new Vector3(1f, 5f, 36f), null, false);
        CreateCube(parent, "Boundary_East", new Vector3(28.3f, 2f, 13f), new Vector3(1f, 5f, 36f), null, false);
        CreateCube(parent, "Boundary_South", new Vector3(13.8f, 2f, -0.8f), new Vector3(30f, 5f, 1f), null, false);
        CreateCube(parent, "Boundary_North", new Vector3(13.8f, 2f, 35f), new Vector3(30f, 5f, 1f), null, false);
    }

    private static void BuildPrototypeShore(Transform parent)
    {
        Material sand = AssetDatabase.LoadAssetAtPath<Material>(SandMaterialPath);
        Require(sand != null, "Missing project sand material for the prototype shore.");

        GameObject ramp = CreateCube(parent, "PrototypeShoreRamp",
            new Vector3(13.8f, 0.83f, 27f), new Vector3(12f, 0.5f, 5f), sand, true);
        ramp.transform.rotation = Quaternion.Euler(-6f, 0f, 0f);

        CreateCube(parent, "PrototypeShore", new Vector3(13.8f, 0.9f, 31f),
            new Vector3(14f, 1f, 6f), sand, true);
    }

    private static GameObject CreateCube(
        Transform parent,
        string name,
        Vector3 position,
        Vector3 scale,
        Material material,
        bool visible)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, true);
        cube.transform.position = position;
        cube.transform.localScale = scale;
        Renderer renderer = cube.GetComponent<Renderer>();
        renderer.enabled = visible;
        if (visible && material != null)
        {
            renderer.sharedMaterial = material;
        }
        return cube;
    }

    private static Material EnsureBubbleMaterial()
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterialPath);
        if (existing != null)
        {
            return existing;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Require(shader != null, "No supported shader was available for the arrival bubble.");
        Material material = new Material(shader)
        {
            name = "Mat_OasisArrivalBubble",
            color = new Color(0.35f, 0.9f, 1f, 0.22f),
            renderQueue = (int)RenderQueue.Transparent
        };
        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", new Color(0.35f, 0.9f, 1f, 0.22f));
        }
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", 5f);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", 10f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        AssetDatabase.CreateAsset(material, BubbleMaterialPath);
        return material;
    }

    private static GameObject EnsureBubblePrefab(Material material)
    {
        GameObject temporary = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        temporary.name = "OasisArrivalBubble";
        temporary.transform.localScale = new Vector3(2.4f, 1.8f, 2.4f);
        Object.DestroyImmediate(temporary.GetComponent<Collider>());
        MeshRenderer renderer = temporary.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temporary, BubblePrefabPath);
        Object.DestroyImmediate(temporary);
        Require(prefab != null, "Unity failed to save OasisArrivalBubble.prefab.");
        return prefab;
    }

    private static void ConfigureMainMenu(StringBuilder report)
    {
        Scene menu = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        MainMenuUI[] controllers = GetSceneComponents<MainMenuUI>(menu);
        Require(controllers.Length == 1, $"Expected one MainMenuUI, found {controllers.Length}.");
        SerializedObject serialized = new SerializedObject(controllers[0]);
        serialized.FindProperty("nextSceneName").stringValue = "Oasis";
        serialized.FindProperty("nextSpawnPointName").stringValue = "OasisArrival";
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controllers[0]);
        Require(EditorSceneManager.SaveScene(menu), "Unity failed to save MainMenu.unity.");
        Append(report, "Routed the existing New Game button to Oasis/OasisArrival.");
    }

    private static void RegisterOasisBuildScene(StringBuilder report)
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes
            .Where(scene => !string.Equals(scene.path, OasisScenePath, StringComparison.OrdinalIgnoreCase))
            .ToList();
        int mainMenuIndex = scenes.FindIndex(scene =>
            string.Equals(scene.path, MainMenuScenePath, StringComparison.OrdinalIgnoreCase));
        int insertIndex = mainMenuIndex >= 0 ? mainMenuIndex + 1 : scenes.Count;
        scenes.Insert(insertIndex, new EditorBuildSettingsScene(OasisScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();

        int enabledCount = EditorBuildSettings.scenes.Count(scene => scene.enabled &&
            string.Equals(scene.path, OasisScenePath, StringComparison.OrdinalIgnoreCase));
        Require(enabledCount == 1, "Oasis must be enabled exactly once in Build Settings.");
        Append(report, "Registered Oasis exactly once as an enabled build scene after MainMenu.");
    }

    private static void ValidateOasisScene(Scene scene, GameObject bubblePrefab)
    {
        LevelManager[] managers = GetSceneComponents<LevelManager>(scene);
        Require(managers.Length == 1, $"Expected one LevelManager, found {managers.Length}.");
        Require(managers[0].PlayerPrefabs != null && managers[0].PlayerPrefabs.Length == 1 &&
                AssetDatabase.GetAssetPath(managers[0].PlayerPrefabs[0]) == SeerPrefabPath,
            "Oasis LevelManager does not reference the authoritative Seer prefab.");
        Require(managers[0].InitialSpawnPoint != null &&
                managers[0].InitialSpawnPoint.gameObject.scene == scene,
            "Oasis LevelManager has no scene-owned InitialSpawnPoint.");

        SpawnPoint[] arrivals = GetSceneComponents<SpawnPoint>(scene)
            .Where(spawn => spawn.SpawnName == "OasisArrival" && spawn.gameObject.activeInHierarchy)
            .ToArray();
        Require(arrivals.Length == 1, $"Expected one active OasisArrival SpawnPoint, found {arrivals.Length}.");
        Require(arrivals[0].transform == managers[0].InitialSpawnPoint.transform,
            "OasisArrival and InitialSpawnPoint must share one transform.");
        Require(GetSceneComponents<OasisArrivalController>(scene).Length == 1,
            "Oasis must contain one OasisArrivalController.");
        Require(bubblePrefab != null && AssetDatabase.GetAssetPath(bubblePrefab) == BubblePrefabPath,
            "Arrival bubble prefab reference is invalid.");
        Require(GetSceneComponents<Camera>(scene).Length == 0, "Oasis contains a scene-owned camera.");
        Require(GetSceneComponents<EventSystem>(scene).Length == 0, "Oasis contains a scene-owned EventSystem.");
        Require(GetSceneComponents<PlayerPersistOnce>(scene).Length == 0,
            "Oasis contains a scene-owned persistent player.");
        Require(GetSceneComponents<GameState>(scene).Length == 0,
            "Oasis contains a competing GameState.");
        Require(GetSceneComponents<SceneTransit>(scene).Length == 0,
            "Oasis contains a competing SceneTransit.");

        GameObject support = FindSceneObject(scene, "OasisWaterSupport");
        Require(support != null && support.GetComponent<BoxCollider>() != null &&
                !support.GetComponent<BoxCollider>().isTrigger && !support.GetComponent<Renderer>().enabled,
            "Oasis water support is missing or visible/trigger-only.");
        Require(FindSceneObject(scene, "PrototypeShore") != null,
            "Prototype shore is missing.");
    }

    private static void ValidateSavedAssets()
    {
        Require(File.Exists(OasisScenePath), "Oasis scene was not saved.");
        Require(AssetDatabase.LoadAssetAtPath<GameObject>(BubblePrefabPath) != null,
            "Bubble prefab was not saved.");
        Require(AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterialPath) != null,
            "Bubble material was not saved.");

        Scene preview = EditorSceneManager.OpenPreviewScene(OasisScenePath);
        try
        {
            ValidateOasisScene(preview, AssetDatabase.LoadAssetAtPath<GameObject>(BubblePrefabPath));
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static GameObject FindSceneObject(Scene scene, string name)
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Where(transform => transform.name == name)
            .Select(transform => transform.gameObject)
            .SingleOrDefault();
    }

    private static T[] GetSceneComponents<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .Where(component => component != null && component.gameObject.scene == scene)
            .ToArray();
    }

    private static GameObject CreateChild(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    private static void EnsureAssetFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }

    private static void TryRestoreSetup(SceneSetup[] setup)
    {
        try
        {
            EditorSceneManager.RestoreSceneManagerSetup(setup);
        }
        catch (Exception restoreException)
        {
            Debug.LogError("[Phase07C] Could not restore original scene setup: " + restoreException.Message);
        }
    }

    private static void Append(StringBuilder report, string message)
    {
        report.AppendLine(message);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
#endif
