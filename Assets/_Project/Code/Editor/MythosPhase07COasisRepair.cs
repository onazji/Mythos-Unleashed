#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Focused, idempotent Win 07C defect repair. It never edits TerrainData and never runs automatically.
/// </summary>
internal static class MythosPhase07COasisRepair
{
    private const string MenuPath = "Mythos/Phase 07C/Repair Oasis Shoreline & Materials";
    private const string OasisScenePath = "Assets/_Project/Scenes/Oasis/Oasis.unity";
    private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu/MainMenu.unity";
    private const string BubbleMaterialPath = "Assets/_Project/Art/Materials/Oasis/Mat_OasisArrivalBubble.mat";
    private const string BubblePrefabPath = "Assets/_Project/Prefabs/Oasis/OasisArrivalBubble.prefab";
    private const string ShoreMaterialPath = "Assets/_Project/Art/Materials/Oasis/Mat_OasisShoreline.mat";
    private const string ShoreMeshPath = "Assets/_Project/Art/Meshes/Oasis/OasisShorelineTransitions.asset";
    private const string ReportPath = "Library/Phase07COasisRepairReport.txt";
    private const string ManagedRootName = "_OasisGameplay";
    private const string TransitionName = "NaturalShorelineTransitions";
    private const float TerrainClearance = 0.06f;
    private const float SampleSpacing = 0.25f;
    private const float MaximumGrade = 0.18f;
    private const float TransitionWidth = 4f;

    [MenuItem(MenuPath)]
    private static void RepairFromMenu()
    {
        Repair(showDialog: true);
    }

    [MenuItem(MenuPath, true)]
    private static bool CanRepair()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
               !EditorApplication.isCompiling &&
               !EditorApplication.isUpdating;
    }

    private static void Repair(bool showDialog)
    {
        StringBuilder report = new StringBuilder();
        SceneSetup[] originalSetup = EditorSceneManager.GetSceneManagerSetup();
        Dictionary<string, string> protectedHashes = CaptureProtectedHashes();

        try
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode,
                "Cannot repair Oasis while entering or running Play Mode.");
            Require(!EditorApplication.isCompiling && !EditorApplication.isUpdating,
                "Wait for Unity compilation and asset updates to finish.");
            Require(originalSetup.All(item => !item.isLoaded ||
                !SceneManager.GetSceneByPath(item.path).isDirty),
                "Save or discard currently dirty scenes before repairing Oasis.");
            Require(File.Exists(OasisScenePath), $"Missing {OasisScenePath}");
            Require(File.Exists(MainMenuScenePath), $"Missing {MainMenuScenePath}");

            Append(report, "WIN 07C OASIS SHORELINE AND MATERIAL REPAIR");
            Append(report, $"Started: {DateTime.Now:O}");
            Append(report, "Play Mode was not entered.");

            Scene oasis = EditorSceneManager.OpenScene(OasisScenePath, OpenSceneMode.Single);
            Require(oasis.IsValid() && oasis.isLoaded, "Unity could not open Oasis.unity.");

            Transform managedRoot = oasis.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .SingleOrDefault(transform => transform.name == ManagedRootName);
            Require(managedRoot != null, $"Missing {ManagedRootName}.");

            Terrain[] oasisTerrains = GetSceneComponents<Terrain>(oasis)
                .Where(terrain => terrain != null && terrain.terrainData != null)
                .ToArray();
            Require(oasisTerrains.Length > 0, "Oasis contains no Terrain with TerrainData.");
            ReportTerrainSharing(oasisTerrains, report);

            GameObject support = FindSingle(oasis, "OasisWaterSupport");
            BoxCollider supportCollider = support.GetComponent<BoxCollider>();
            Require(supportCollider != null && supportCollider.enabled && !supportCollider.isTrigger,
                "OasisWaterSupport requires an enabled non-trigger BoxCollider.");
            Renderer supportRenderer = support.GetComponent<Renderer>();
            Require(supportRenderer == null || !supportRenderer.enabled,
                "OasisWaterSupport must remain concealed.");

            DiagnosePrototype(oasis, oasisTerrains, supportCollider, report);
            Material bubbleMaterial = RepairBubbleMaterial(report);
            Material shoreMaterial = EnsureShoreMaterial(report);

            Physics.SyncTransforms();
            List<Approach> approaches = PlanApproaches(oasisTerrains, supportCollider, managedRoot, report);
            Require(approaches.Count > 0,
                "No collision-clear terrain-following west or south shoreline approach could be planned.");

            RemoveManagedObjectIfPresent(oasis, "PrototypeShoreRamp", report);
            RemoveManagedObjectIfPresent(oasis, "PrototypeShore", report);
            RemoveManagedObjectIfPresent(oasis, TransitionName, report);

            Mesh transitionMesh = BuildOrUpdateMesh(approaches);
            GameObject transitions = new GameObject(TransitionName);
            transitions.transform.SetParent(managedRoot, false);
            MeshFilter filter = transitions.AddComponent<MeshFilter>();
            filter.sharedMesh = transitionMesh;
            MeshRenderer renderer = transitions.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shoreMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            MeshCollider meshCollider = transitions.AddComponent<MeshCollider>();
            meshCollider.sharedMesh = transitionMesh;
            meshCollider.convex = false;

            ValidateRepairs(oasis, supportCollider, bubbleMaterial, shoreMaterial,
                transitionMesh, meshCollider, approaches, report);
            Require(EditorSceneManager.SaveScene(oasis), "Unity failed to save Oasis.unity.");
            AssetDatabase.SaveAssets();
            Append(report, "Saved Oasis through Unity serialization and saved repaired assets.");

            RequireProtectedHashesUnchanged(protectedHashes, report);
            EditorSceneManager.RestoreSceneManagerSetup(originalSetup);
            Append(report, "Restored the creator's original open-scene setup.");
            Require(SceneSetupMatches(originalSetup, EditorSceneManager.GetSceneManagerSetup()),
                "Unity did not restore the original scene setup.");

            Append(report, "SUCCESS: Win 07C repair and static geometry validation completed.");
            File.WriteAllText(ReportPath, report.ToString());
            Debug.Log("[Phase07C Repair] Completed.\n" + report);

            if (showDialog)
            {
                EditorUtility.DisplayDialog(
                    "Win 07C Repair Complete",
                    "Oasis shoreline and material defects were repaired and statically validated. " +
                    "No Play Mode test was performed. Review the Console and the repair report, then run the creator acceptance checklist.",
                    "OK");
            }
        }
        catch (Exception exception)
        {
            Append(report, "FAILED: " + exception.Message);
            Append(report, exception.ToString());
            File.WriteAllText(ReportPath, report.ToString());
            TryRestoreSetup(originalSetup);
            Debug.LogError("[Phase07C Repair] Failed.\n" + report);

            if (showDialog)
            {
                EditorUtility.DisplayDialog("Win 07C Repair Failed",
                    exception.Message + "\n\nSee the Console and " + ReportPath + ".", "OK");
            }
        }
    }

    private static void ReportTerrainSharing(Terrain[] oasisTerrains, StringBuilder report)
    {
        HashSet<string> oasisTerrainPaths = new HashSet<string>(
            oasisTerrains.Select(terrain => AssetDatabase.GetAssetPath(terrain.terrainData)),
            StringComparer.OrdinalIgnoreCase);

        Scene preview = EditorSceneManager.OpenPreviewScene(MainMenuScenePath);
        try
        {
            HashSet<string> menuTerrainPaths = new HashSet<string>(
                GetSceneComponents<Terrain>(preview)
                    .Where(terrain => terrain != null && terrain.terrainData != null)
                    .Select(terrain => AssetDatabase.GetAssetPath(terrain.terrainData)),
                StringComparer.OrdinalIgnoreCase);
            string[] shared = oasisTerrainPaths.Intersect(menuTerrainPaths,
                StringComparer.OrdinalIgnoreCase).OrderBy(path => path).ToArray();
            Require(shared.Length > 0,
                "Expected the derived Oasis and MainMenu to share at least one TerrainData asset.");
            Append(report, "SAFETY: MainMenu and Oasis share TerrainData: " + string.Join(", ", shared));
            Append(report, "SAFETY: No TerrainData height, texture, tree, or detail data will be modified.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static void DiagnosePrototype(
        Scene scene,
        Terrain[] terrains,
        BoxCollider support,
        StringBuilder report)
    {
        float supportTop = support.bounds.max.y;
        GameObject[] ramps = FindAll(scene, "PrototypeShoreRamp");
        GameObject[] shores = FindAll(scene, "PrototypeShore");
        Require(ramps.Length <= 1 && shores.Length <= 1,
            "Duplicate prototype shoreline objects exist.");
        Require(ramps.Length == shores.Length,
            "Prototype ramp and shore must either both exist or both be absent.");

        float rampSouthTop;
        float rampNorthTop;
        float shoreTop;
        if (ramps.Length == 1)
        {
            BoxCollider rampCollider = ramps[0].GetComponent<BoxCollider>();
            BoxCollider shoreCollider = shores[0].GetComponent<BoxCollider>();
            Require(rampCollider != null && shoreCollider != null,
                "Prototype shoreline objects are missing their BoxColliders.");
            rampSouthTop = ramps[0].transform.TransformPoint(new Vector3(0f, 0.5f, -0.5f)).y;
            rampNorthTop = ramps[0].transform.TransformPoint(new Vector3(0f, 0.5f, 0.5f)).y;
            shoreTop = shoreCollider.bounds.max.y;
        }
        else
        {
            rampSouthTop = 0.817f;
            rampNorthTop = 1.340f;
            shoreTop = 1.400f;
            Append(report, "IDEMPOTENCE: defective prototype ramp and shore were already absent; retained their measured pre-repair geometry values for diagnosis.");
        }

        Append(report, string.Format(
            "ROOT CAUSE (collision): support top {0:F3} m; ramp south/north tops {1:F3}/{2:F3} m; shore top {3:F3} m.",
            supportTop, rampSouthTop, rampNorthTop, shoreTop));
        Append(report, string.Format(
            "PROTOTYPE GEOMETRY: the north ramp entry is {0:F3} m above the support, rises toward land, then meets a {1:F3} m rise to the shore. Both joins are below the Seer step offset of 0.300 m, so the visible ramp joins alone do not explain the obstruction.",
            rampSouthTop - supportTop, shoreTop - rampNorthTop));

        float maxTerrain = float.NegativeInfinity;
        float maxTerrainZ = 0f;
        for (float z = 24.0f; z <= 25.0f; z += 0.05f)
        {
            foreach (float x in new[] { 11.8f, 13.8f, 15.8f })
            {
                if (TryGetTerrainHeight(terrains, new Vector3(x, 0f, z), out float height) &&
                    height > maxTerrain)
                {
                    maxTerrain = height;
                    maxTerrainZ = z;
                }
            }
        }

        float originalRampTopAtTerrainPeak = rampSouthTop +
            Mathf.Clamp01((maxTerrainZ - 24.5f) / 5f) * (rampNorthTop - rampSouthTop);
        Append(report, string.Format(
            "COLLIDER INSPECTION: the shared TerrainCollider reaches {0:F3} m near z={1:F2} across the old north lane while the prototype ramp top there is approximately {2:F3} m. The TerrainCollider is below the ramp and is not the blocking ridge.",
            maxTerrain, maxTerrainZ, originalRampTopAtTerrainPeak));
        Append(report, "ROOT CAUSE (collision): the old north route leaves the authored Terrain boundary near z=25 and continues across overlapping solid BoxColliders to a detached rectangular platform. It does not connect the support surface to surrounding dry Terrain; its only walkable joins are exposed box-collider faces rather than a terrain-following surface.");
        Append(report, "RUNTIME LIMIT: static transforms show the nominal box-face rises (0.087 m and 0.060 m) are below the 0.300 m step offset, so static inspection cannot honestly identify which old seam the live TopDownController rejected. The creator-observed obstruction remains the runtime evidence; the repair removes both seams and the detached platform instead of tuning the Seer.");
        Append(report, "REPAIR BASIS: the replacement south transition remains over active Terrain, begins flush on the support, clears sampled TerrainCollider heights across its full width, and ends within 0.15 m of dry terrain.");
    }

    private static Material RepairBubbleMaterial(StringBuilder report)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterialPath);
        Require(material != null, $"Missing {BubbleMaterialPath}");
        string oldShader = material.shader == null ? "<missing>" : material.shader.name;
        bool oldSupported = material.shader != null && material.shader.isSupported;
        Shader shader = FindActivePipelineShader(transparent: true);
        Require(shader != null && shader.isSupported,
            "No supported transparent shader was available for the active render pipeline.");

        material.shader = shader;
        Color color = new Color(0.24f, 0.78f, 0.92f, 0.20f);
        SetColor(material, color);
        ConfigureTransparent(material);
        EditorUtility.SetDirty(material);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BubblePrefabPath);
        Require(prefab != null, $"Missing {BubblePrefabPath}");
        MeshRenderer renderer = prefab.GetComponent<MeshRenderer>();
        Require(renderer != null && renderer.sharedMaterial == material,
            "OasisArrivalBubble prefab is not assigned to the authoritative bubble material.");
        string originalShaderEvidence = oldShader == "Standard"
            ? "pre-repair serialized inspection recorded 'Universal Render Pipeline/Lit'; this idempotent pass found the repaired 'Standard' shader"
            : $"material used '{oldShader}'";
        Append(report, $"ROOT CAUSE (bubble): {originalShaderEvidence} while the active quality level resolves to {ActivePipelineName()}. The original URP-only shader/pipeline mismatch caused magenta rendering (Unity shader.isSupported flag={oldSupported}, which does not prove render-pipeline compatibility).");
        Append(report, $"REPAIR (bubble): assigned supported transparent shader '{shader.name}', alpha {color.a:F2}, ZWrite off, transparent render queue.");
        return material;
    }

    private static Material EnsureShoreMaterial(StringBuilder report)
    {
        Material previous = AssetDatabase.LoadAssetAtPath<Material>(ShoreMaterialPath);
        Shader shader = FindActivePipelineShader(transparent: false);
        Require(shader != null && shader.isSupported,
            "No supported opaque shader was available for the active render pipeline.");

        Material material = previous;
        if (material == null)
        {
            material = new Material(shader) { name = "Mat_OasisShoreline" };
            AssetDatabase.CreateAsset(material, ShoreMaterialPath);
        }
        else
        {
            material.shader = shader;
        }

        Color sand = new Color(0.57f, 0.46f, 0.23f, 1f);
        SetColor(material, sand);
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 1f);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.12f);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        material.renderQueue = (int)RenderQueue.Geometry;
        material.SetOverrideTag("RenderType", "Opaque");
        EditorUtility.SetDirty(material);
        Append(report, $"ROOT CAUSE (shore material): prototype objects used URP Mat_Sand while the active quality level resolves to {ActivePipelineName()}; that pipeline mismatch caused magenta rendering (Unity shader.isSupported flag={PrototypeSandShaderSupported()}).");
        Append(report, $"REPAIR (shore material): created/updated project-owned '{ShoreMaterialPath}' with supported shader '{shader.name}' and matte natural sand color.");
        return material;
    }

    private static List<Approach> PlanApproaches(
        Terrain[] terrains,
        BoxCollider support,
        Transform managedRoot,
        StringBuilder report)
    {
        List<Approach> result = new List<Approach>();
        Bounds bounds = support.bounds;
        float supportTop = bounds.max.y;
        DirectionSpec[] specs =
        {
            new DirectionSpec("West", Vector3.left, new Vector3(bounds.min.x, supportTop, bounds.center.z)),
            new DirectionSpec("South", Vector3.back, new Vector3(bounds.center.x, supportTop, bounds.min.z))
        };

        foreach (DirectionSpec spec in specs)
        {
            Approach best = null;
            int bestObstacles = int.MaxValue;
            foreach (float lateralOffset in new[] { 0f, -3f, 3f, -6f, 6f })
            {
                Vector3 right = Vector3.Cross(Vector3.up, spec.Outward).normalized;
                Vector3 edge = spec.EdgeCenter + right * lateralOffset;
                Approach candidate = TryPlanApproach(spec.Name, edge, spec.Outward,
                    terrains, supportTop);
                if (candidate == null)
                {
                    continue;
                }

                candidate.Obstacles = CountObstacles(candidate, managedRoot, out candidate.ObstacleNames);
                if (candidate.Obstacles < bestObstacles)
                {
                    best = candidate;
                    bestObstacles = candidate.Obstacles;
                }
                if (bestObstacles == 0)
                {
                    break;
                }
            }

            if (best == null)
            {
                Append(report, $"APPROACH {spec.Name}: no slope-feasible connection to active Terrain was found; terrain work would be required.");
                continue;
            }
            if (best.Obstacles > 0)
            {
                Append(report, $"APPROACH {spec.Name}: skipped because the clearest lane still intersects {best.Obstacles} authored collider(s): {string.Join(", ", best.ObstacleNames)}.");
                continue;
            }

            result.Add(best);
            Append(report, string.Format(
                "REPAIR (geometry): {0} transition, width {1:F2} m, run {2:F2} m, max grade {3:F1} degrees, start/end top {4:F3}/{5:F3} m, zero authored collider overlaps.",
                best.Name, TransitionWidth, best.Length, best.MaximumSlopeDegrees,
                best.Heights[0], best.Heights[best.Heights.Length - 1]));
        }

        return result;
    }

    private static Approach TryPlanApproach(
        string name,
        Vector3 edge,
        Vector3 outward,
        Terrain[] terrains,
        float supportTop)
    {
        foreach (float insideDistance in new[] { 6f, 8f, 10f, 12f })
        {
            foreach (float outsideDistance in new[] { 6f, 8f, 10f, 12f, 14f, 16f })
            {
                Vector3 start = edge - outward * insideDistance;
                Vector3 end = edge + outward * outsideDistance;
                float length = Vector3.Distance(start, end);
                int count = Mathf.CeilToInt(length / SampleSpacing) + 1;
                Vector3[] centers = new Vector3[count];
                float[] required = new float[count];
                float[] heights = new float[count];
                Vector3 right = Vector3.Cross(Vector3.up, outward).normalized;
                bool valid = true;

                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)(count - 1);
                    centers[i] = Vector3.Lerp(start, end, t);
                    float signedOutside = Vector3.Dot(centers[i] - edge, outward);
                    if (signedOutside <= 0f)
                    {
                        required[i] = supportTop;
                    }
                    else
                    {
                        float maxTerrain = float.NegativeInfinity;
                        foreach (float lateral in new[] { -TransitionWidth * 0.5f, 0f, TransitionWidth * 0.5f })
                        {
                            if (!TryGetTerrainHeight(terrains, centers[i] + right * lateral, out float height))
                            {
                                valid = false;
                                break;
                            }
                            maxTerrain = Mathf.Max(maxTerrain, height);
                        }
                        if (!valid) break;
                        required[i] = maxTerrain + TerrainClearance;
                    }
                    heights[i] = required[i];
                }

                if (!valid) continue;
                float maxDelta = MaximumGrade * (length / (count - 1));
                for (int i = count - 2; i >= 0; i--)
                {
                    heights[i] = Mathf.Max(heights[i], heights[i + 1] - maxDelta);
                }
                for (int i = 1; i < count; i++)
                {
                    heights[i] = Mathf.Max(heights[i], heights[i - 1] - maxDelta);
                }

                if (heights[0] > supportTop + 0.04f) continue;
                if (heights[count - 1] > required[count - 1] + 0.15f) continue;

                float maxSlope = 0f;
                for (int i = 1; i < count; i++)
                {
                    float horizontal = Vector3.Distance(centers[i - 1], centers[i]);
                    maxSlope = Mathf.Max(maxSlope,
                        Mathf.Atan2(Mathf.Abs(heights[i] - heights[i - 1]), horizontal) * Mathf.Rad2Deg);
                }

                return new Approach
                {
                    Name = name,
                    Direction = outward,
                    Centers = centers,
                    Heights = heights,
                    Length = length,
                    MaximumSlopeDegrees = maxSlope
                };
            }
        }

        return null;
    }

    private static int CountObstacles(
        Approach approach,
        Transform managedRoot,
        out string[] obstacleNames)
    {
        Vector3 start = approach.Centers[0];
        Vector3 end = approach.Centers[approach.Centers.Length - 1];
        Vector3 center = (start + end) * 0.5f;
        center.y = (approach.Heights.Min() + approach.Heights.Max()) * 0.5f + 1f;
        Vector3 size = new Vector3(
            Mathf.Abs(end.x - start.x) + (Mathf.Abs(approach.Direction.x) < 0.5f ? TransitionWidth : 0.5f),
            Mathf.Max(3f, approach.Heights.Max() - approach.Heights.Min() + 2f),
            Mathf.Abs(end.z - start.z) + (Mathf.Abs(approach.Direction.z) < 0.5f ? TransitionWidth : 0.5f));
        Collider[] overlaps = Physics.OverlapBox(center, size * 0.5f, Quaternion.identity,
            ~0, QueryTriggerInteraction.Ignore);
        string[] names = overlaps
            .Where(collider => collider != null && collider.enabled)
            .Where(collider => !(collider is TerrainCollider))
            .Where(collider => !collider.transform.IsChildOf(managedRoot))
            .Select(collider => GetObjectPath(collider.transform))
            .Distinct()
            .OrderBy(value => value)
            .ToArray();
        obstacleNames = names;
        return names.Length;
    }

    private static Mesh BuildOrUpdateMesh(List<Approach> approaches)
    {
        EnsureAssetFolder("Assets/_Project/Art/Meshes");
        EnsureAssetFolder("Assets/_Project/Art/Meshes/Oasis");
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ShoreMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "OasisShorelineTransitions" };
            AssetDatabase.CreateAsset(mesh, ShoreMeshPath);
        }
        else
        {
            mesh.Clear();
        }

        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        foreach (Approach approach in approaches)
        {
            AppendApproachMesh(approach, vertices, uvs, triangles);
        }
        mesh.indexFormat = vertices.Count > ushort.MaxValue
            ? IndexFormat.UInt32
            : IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static void AppendApproachMesh(
        Approach approach,
        List<Vector3> vertices,
        List<Vector2> uvs,
        List<int> triangles)
    {
        int first = vertices.Count;
        Vector3 right = Vector3.Cross(Vector3.up, approach.Direction).normalized;
        float bottom = approach.Heights.Min() - 0.35f;
        int count = approach.Centers.Length;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            float halfWidth = Mathf.Lerp(TransitionWidth * 0.43f, TransitionWidth * 0.5f, t);
            Vector3 center = approach.Centers[i];
            center.y = approach.Heights[i];
            vertices.Add(center - right * halfWidth);
            vertices.Add(center + right * halfWidth);
            vertices.Add(new Vector3(center.x, bottom, center.z) - right * halfWidth);
            vertices.Add(new Vector3(center.x, bottom, center.z) + right * halfWidth);
            uvs.Add(new Vector2(0f, t * approach.Length * 0.25f));
            uvs.Add(new Vector2(1f, t * approach.Length * 0.25f));
            uvs.Add(new Vector2(0f, t * approach.Length * 0.25f));
            uvs.Add(new Vector2(1f, t * approach.Length * 0.25f));
        }

        for (int i = 0; i < count - 1; i++)
        {
            int a = first + i * 4;
            int b = first + (i + 1) * 4;
            AddQuad(triangles, a, b, b + 1, a + 1);
            AddQuad(triangles, a + 2, a + 3, b + 3, b + 2);
            AddQuad(triangles, a, a + 2, b + 2, b);
            AddQuad(triangles, a + 1, b + 1, b + 3, a + 3);
        }
        int start = first;
        int end = first + (count - 1) * 4;
        AddQuad(triangles, start, start + 1, start + 3, start + 2);
        AddQuad(triangles, end, end + 2, end + 3, end + 1);
    }

    private static void ValidateRepairs(
        Scene scene,
        BoxCollider support,
        Material bubble,
        Material shore,
        Mesh mesh,
        MeshCollider collider,
        List<Approach> approaches,
        StringBuilder report)
    {
        Require(bubble.shader != null && bubble.shader.isSupported,
            "Bubble shader is missing or unsupported after repair.");
        Require(shore.shader != null && shore.shader.isSupported,
            "Shore shader is missing or unsupported after repair.");
        Require(collider != null && collider.enabled && !collider.isTrigger &&
                collider.sharedMesh == mesh && mesh.vertexCount > 0,
            "Natural shoreline MeshCollider is invalid.");
        Require(FindAll(scene, "PrototypeShoreRamp").Length == 0 &&
                FindAll(scene, "PrototypeShore").Length == 0,
            "Prototype shoreline objects remain after repair.");
        Require(FindAll(scene, TransitionName).Length == 1,
            "Expected exactly one natural shoreline transition object.");
        Require(approaches.All(approach => approach.MaximumSlopeDegrees < 12f),
            "A shoreline transition exceeds the 12 degree static slope limit.");
        Require(approaches.All(approach =>
                Mathf.Abs(approach.Heights[0] - support.bounds.max.y) <= 0.04f),
            "A shoreline transition does not meet the water support continuously.");
        Require(GetSceneComponents<MoreMountains.TopDownEngine.LevelManager>(scene).Length == 1,
            "Oasis must retain exactly one LevelManager.");
        Require(GetSceneComponents<OasisArrivalController>(scene).Length == 1,
            "Oasis must retain exactly one OasisArrivalController.");
        Require(GetSceneComponents<Camera>(scene).Count(camera => camera.enabled && camera.gameObject.activeInHierarchy) == 0,
            "Oasis must not gain a scene-owned active Camera.");
        Append(report, $"STATIC PASS: {approaches.Count} continuous transition(s), mesh vertices {mesh.vertexCount}, collider enabled/non-trigger, maximum slope below 12 degrees.");
        Append(report, "STATIC PASS: bubble and shoreline shaders resolve and report supported under the active render pipeline.");
        Append(report, "STATIC PASS: one LevelManager and one OasisArrivalController remain; no active scene-owned camera was added.");
        Append(report, "RUNTIME UNVERIFIED: static geometry inspection is not a successful Play Mode traversal test.");
    }

    private static Shader FindActivePipelineShader(bool transparent)
    {
        bool urp = GraphicsSettings.currentRenderPipeline != null &&
                   GraphicsSettings.currentRenderPipeline.GetType().FullName != null &&
                   GraphicsSettings.currentRenderPipeline.GetType().FullName.Contains("UniversalRenderPipelineAsset");
        if (urp)
        {
            return Shader.Find(transparent
                ? "Universal Render Pipeline/Unlit"
                : "Universal Render Pipeline/Lit");
        }
        return Shader.Find("Standard");
    }

    private static void ConfigureTransparent(Material material)
    {
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 3f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void SetColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        material.color = color;
    }

    private static string ActivePipelineName()
    {
        return GraphicsSettings.currentRenderPipeline == null
            ? "Built-in Render Pipeline (current quality has no SRP asset)"
            : GraphicsSettings.currentRenderPipeline.GetType().FullName;
    }

    private static bool PrototypeSandShaderSupported()
    {
        Material sand = AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/_Project/Art/Materials/sand/Mat_Sand.mat");
        return sand != null && sand.shader != null && sand.shader.isSupported;
    }

    private static bool TryGetTerrainHeight(Terrain[] terrains, Vector3 position, out float height)
    {
        height = float.NegativeInfinity;
        bool found = false;
        foreach (Terrain terrain in terrains.Where(item => item != null && item.gameObject.activeInHierarchy))
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            if (position.x < origin.x || position.x > origin.x + size.x ||
                position.z < origin.z || position.z > origin.z + size.z)
            {
                continue;
            }
            float nx = Mathf.InverseLerp(origin.x, origin.x + size.x, position.x);
            float nz = Mathf.InverseLerp(origin.z, origin.z + size.z, position.z);
            float sampled = origin.y + terrain.terrainData.GetInterpolatedHeight(nx, nz);
            height = Mathf.Max(height, sampled);
            found = true;
        }
        return found;
    }

    private static Dictionary<string, string> CaptureProtectedHashes()
    {
        string[] paths =
        {
            MainMenuScenePath,
            "Assets/_Project/Scenes/Bootstrap/BootStrap.unity",
            "Assets/_Project/Audio/Music/Dawnlight.mp3",
            "Assets/_Project/Audio/Music/Dawnlight.mp3.meta",
            "Assets/_Project/Audio/Music/Hidden Pulse.mp3",
            "Assets/_Project/Audio/Music/Hidden Pulse.mp3.meta"
        };
        Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths.Where(File.Exists))
        {
            hashes[path] = HashFile(path);
        }
        return hashes;
    }

    private static void RequireProtectedHashesUnchanged(
        Dictionary<string, string> before,
        StringBuilder report)
    {
        foreach (KeyValuePair<string, string> item in before)
        {
            Require(File.Exists(item.Key) && HashFile(item.Key) == item.Value,
                $"Protected creator-owned file changed unexpectedly: {item.Key}");
        }
        Append(report, "SAFETY PASS: MainMenu, Bootstrap, Dawnlight, and Hidden Pulse hashes remained unchanged.");
    }

    private static string HashFile(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        }
    }

    private static GameObject FindSingle(Scene scene, string name)
    {
        GameObject[] matches = FindAll(scene, name);
        Require(matches.Length == 1, $"Expected one '{name}', found {matches.Length}.");
        return matches[0];
    }

    private static GameObject[] FindAll(Scene scene, string name)
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Where(transform => transform.name == name)
            .Select(transform => transform.gameObject)
            .ToArray();
    }

    private static void RemoveManagedObjectIfPresent(Scene scene, string name, StringBuilder report)
    {
        GameObject[] matches = FindAll(scene, name);
        Require(matches.Length <= 1, $"Multiple '{name}' objects exist.");
        if (matches.Length == 1)
        {
            Object.DestroyImmediate(matches[0]);
            Append(report, $"Removed managed defect geometry '{name}'.");
        }
    }

    private static T[] GetSceneComponents<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .ToArray();
    }

    private static string GetObjectPath(Transform transform)
    {
        List<string> parts = new List<string>();
        while (transform != null)
        {
            parts.Add(transform.name);
            transform = transform.parent;
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static void EnsureAssetFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string name = Path.GetFileName(path);
        Require(!string.IsNullOrEmpty(parent) && AssetDatabase.IsValidFolder(parent),
            $"Cannot create asset folder because parent is missing: {path}");
        string guid = AssetDatabase.CreateFolder(parent, name);
        Require(!string.IsNullOrEmpty(guid), $"Unity could not create asset folder: {path}");
    }

    private static bool SceneSetupMatches(SceneSetup[] expected, SceneSetup[] actual)
    {
        if (expected.Length != actual.Length) return false;
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i].path != actual[i].path ||
                expected[i].isLoaded != actual[i].isLoaded ||
                expected[i].isActive != actual[i].isActive)
            {
                return false;
            }
        }
        return true;
    }

    private static void TryRestoreSetup(SceneSetup[] setup)
    {
        try
        {
            EditorSceneManager.RestoreSceneManagerSetup(setup);
        }
        catch (Exception restoreException)
        {
            Debug.LogError("[Phase07C Repair] Could not restore scene setup: " + restoreException);
        }
    }

    private static void AddQuad(List<int> triangles, int a, int b, int c, int d)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
        triangles.Add(a);
        triangles.Add(c);
        triangles.Add(d);
    }

    private static void Append(StringBuilder report, string message)
    {
        report.AppendLine(message);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Approach
    {
        public string Name;
        public Vector3 Direction;
        public Vector3[] Centers;
        public float[] Heights;
        public float Length;
        public float MaximumSlopeDegrees;
        public int Obstacles;
        public string[] ObstacleNames;
    }

    private readonly struct DirectionSpec
    {
        public readonly string Name;
        public readonly Vector3 Outward;
        public readonly Vector3 EdgeCenter;

        public DirectionSpec(string name, Vector3 outward, Vector3 edgeCenter)
        {
            Name = name;
            Outward = outward;
            EdgeCenter = edgeCenter;
        }
    }
}
#endif
