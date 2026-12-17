using System;
using System.Collections.Generic;
using DungeonArchitect;
using DungeonArchitect.Builders.GridFlow;
using MoreMountains.TopDownEngine;
using Mythos.Unleashed.Runtime;
using Mythos.Unleashed.Runtime.SceneFlow;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class WindWardExpeditionInitializer : MonoBehaviour, IScenePortalRequestInitializer
{
    private const string MuseumSceneName = "MuseumHub_WindWard";
    private const string WindWardSceneName = "WindWard";
    private const string ExpeditionSpawnName = "MazeSpawnpoint";

    private static bool s_requestPending;
    private static int s_pendingSeed;
    private static int s_pendingRequestToken;
    private static int s_nextRequestToken;

    [SerializeField] private Dungeon dungeon;
    [SerializeField] private LevelManager levelManager;

    private int _ownedRequestToken;
    private bool _recoveryQueued;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntimeState()
    {
        s_requestPending = false;
        s_pendingSeed = 0;
        s_pendingRequestToken = 0;
        s_nextRequestToken = 0;
    }

    public bool TryBeginSceneRequest(string targetScene, string targetSpawnPointName)
    {
        if (
            gameObject.scene.name != MuseumSceneName ||
            targetScene != WindWardSceneName ||
            targetSpawnPointName != ExpeditionSpawnName
        )
        {
            return true;
        }

        SceneLoader loader = SceneLoader.Instance;
        if (loader == null || loader.IsLoading || s_requestPending || _ownedRequestToken != 0)
        {
            Debug.LogWarning(
                "[WindWardExpedition] Refused a duplicate expedition request.",
                this
            );
            return false;
        }

        int seed = CreateFreshSeed();
        int requestToken = ++s_nextRequestToken;
        if (requestToken == 0)
        {
            requestToken = ++s_nextRequestToken;
        }

        s_requestPending = true;
        s_pendingSeed = seed;
        s_pendingRequestToken = requestToken;
        _ownedRequestToken = requestToken;

        Debug.Log($"[WindWardExpedition] Prepared expedition seed {seed}.", this);
        return true;
    }

    public void CancelSceneRequest()
    {
        if (_ownedRequestToken == 0 || _ownedRequestToken != s_pendingRequestToken)
        {
            return;
        }

        ClearPendingRequest();
        _ownedRequestToken = 0;
    }

    private void Start()
    {
        if (gameObject.scene.name != WindWardSceneName || !TryConsumePendingSeed(out int seed))
        {
            return;
        }

        try
        {
            BuildAndValidateExpedition(seed);
        }
        catch (Exception exception)
        {
            RecoverToMuseum(exception);
        }
    }

    private static int CreateFreshSeed()
    {
        byte[] bytes = Guid.NewGuid().ToByteArray();
        int seed = BitConverter.ToInt32(bytes, 0) & int.MaxValue;
        return seed == 0 ? 1 : seed;
    }

    private static bool TryConsumePendingSeed(out int seed)
    {
        seed = 0;
        if (!s_requestPending)
        {
            return false;
        }

        seed = s_pendingSeed;
        ClearPendingRequest();
        return true;
    }

    private static void ClearPendingRequest()
    {
        s_requestPending = false;
        s_pendingSeed = 0;
        s_pendingRequestToken = 0;
    }

    private void BuildAndValidateExpedition(int seed)
    {
        if (SceneTransit.NextSpawn != ExpeditionSpawnName)
        {
            throw new InvalidOperationException(
                $"Expected SceneTransit spawn '{ExpeditionSpawnName}', got '{SceneTransit.NextSpawn}'."
            );
        }

        if (dungeon == null || levelManager == null)
        {
            throw new InvalidOperationException("Dungeon or LevelManager reference is missing.");
        }

        // A pending expedition must never inherit the serialized boss-side test fallback.
        levelManager.InitialSpawnPoint = null;
        levelManager.CurrentCheckpoint = null;

        DungeonBuilder builder = dungeon.GetComponent<DungeonBuilder>();
        GridFlowDungeonModel model = dungeon.GetComponent<GridFlowDungeonModel>();
        if (builder == null || model == null)
        {
            throw new InvalidOperationException("WindWard Grid Flow builder or model is missing.");
        }

        if (builder.asyncBuild)
        {
            throw new InvalidOperationException(
                "WindWard runtime generation must remain synchronous before LevelManager.Start."
            );
        }

        RemovePreviouslyGeneratedObjects();
        dungeon.SetSeed(seed);
        dungeon.Build();

        if (
            model.LayoutGraph == null ||
            model.LayoutGraph.Nodes == null ||
            model.LayoutGraph.Nodes.Count == 0 ||
            model.Tilemap == null ||
            model.Tilemap.Width <= 0 ||
            model.Tilemap.Height <= 0 ||
            model.Tilemap.Cells == null
        )
        {
            throw new InvalidOperationException("Dungeon Architect produced no valid layout/tilemap.");
        }

        SpawnPoint entrance = FindSingleActiveComponent<SpawnPoint>(
            spawnPoint => spawnPoint.SpawnName == ExpeditionSpawnName,
            "MazeSpawnpoint"
        );
        CheckPoint checkpoint = entrance.GetComponent<CheckPoint>();
        if (checkpoint == null || !checkpoint.isActiveAndEnabled)
        {
            throw new InvalidOperationException(
                "Generated MazeSpawnpoint has no active CheckPoint on its GameObject."
            );
        }

        BossDeathPortalActivator bossEncounter = FindSingleActiveComponent<BossDeathPortalActivator>(
            candidate => true,
            "boss encounter"
        );
        if (!bossEncounter.HasValidRuntimeConfiguration)
        {
            throw new InvalidOperationException(
                "Generated boss encounter is missing its Health, relic reward, or return portal."
            );
        }

        levelManager.InitialSpawnPoint = checkpoint;
        levelManager.CurrentCheckpoint = checkpoint;

        Debug.Log(
            $"[WindWardExpedition] Built and validated seed {seed}; entrance '{entrance.name}', boss '{bossEncounter.name}'.",
            this
        );
    }

    private void RemovePreviouslyGeneratedObjects()
    {
        DungeonSceneProviderData[] providerData = FindObjectsByType<DungeonSceneProviderData>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        var generatedObjects = new HashSet<GameObject>();

        foreach (DungeonSceneProviderData data in providerData)
        {
            if (
                data != null &&
                !data.externallyManaged &&
                data.dungeon == dungeon &&
                data.gameObject.scene == gameObject.scene
            )
            {
                generatedObjects.Add(data.gameObject);
            }
        }

        foreach (GameObject generatedObject in generatedObjects)
        {
            DestroyImmediate(generatedObject);
        }
    }

    private T FindSingleActiveComponent<T>(Func<T, bool> predicate, string label)
        where T : MonoBehaviour
    {
        T match = null;
        int matchCount = 0;

        T[] candidates = FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (T candidate in candidates)
        {
            if (
                candidate.gameObject.scene != gameObject.scene ||
                !candidate.isActiveAndEnabled ||
                !predicate(candidate)
            )
            {
                continue;
            }

            match = candidate;
            matchCount++;
        }

        if (matchCount != 1)
        {
            throw new InvalidOperationException(
                $"Expected exactly one active {label}; found {matchCount}."
            );
        }

        return match;
    }

    private void RecoverToMuseum(Exception exception)
    {
        Debug.LogException(exception, this);

        if (levelManager != null)
        {
            levelManager.InitialSpawnPoint = null;
            levelManager.CurrentCheckpoint = null;
            levelManager.enabled = false;
        }

        SceneTransit.SetNextSpawn(string.Empty);

        SceneLoader loader = SceneLoader.Instance;
        if (!_recoveryQueued && loader != null && loader.TryQueueRecoveryAfterCurrentLoad(MuseumSceneName))
        {
            _recoveryQueued = true;
            Debug.LogError(
                "[WindWardExpedition] Generation failed; queued one recovery to the Museum.",
                this
            );
            return;
        }

        Debug.LogError(
            "[WindWardExpedition] Generation failed and safe Museum recovery could not be queued; LevelManager remains disabled.",
            this
        );
    }
}
