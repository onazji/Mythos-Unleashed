using System.Collections;
using MoreMountains.TopDownEngine;
using UnityEngine;

/// <summary>
/// Scene-local coordinator for the first playable Oasis arrival. It consumes the
/// authoritative LevelManager player and Player1 input; it never creates or owns
/// a player, camera, inventory, or persistent manager.
/// </summary>
[DisallowMultipleComponent]
public sealed class OasisArrivalController : MonoBehaviour
{
    private const string ArrivalSpawnName = "OasisArrival";

    [Header("Presentation")]
    [SerializeField] private GameObject arrivalBubblePrefab;
    [SerializeField] private Vector3 bubbleRestOffset = new Vector3(0f, 1f, 0f);
    [SerializeField, Min(0f)] private float arrivalRiseDistance = 1.5f;
    [SerializeField, Min(0.01f)] private float arrivalRiseDuration = 2.5f;
    [SerializeField, Min(0f)] private float bobAmplitude = 0.08f;
    [SerializeField, Min(0f)] private float bobFrequency = 0.35f;
    [SerializeField, Min(0.01f)] private float bubbleDismissDuration = 0.6f;

    [Header("Voluntary Release")]
    [SerializeField, Range(0.1f, 1f)] private float movementReleaseDeadzone = 0.35f;
    [SerializeField, Min(0f)] private float minimumRestDuration = 0.35f;

    private Character _seer;
    private InputManager _inputManager;
    private GameObject _bubbleInstance;
    private Vector3 _bubbleInitialScale;
    private bool _passive;
    private bool _released;
    private bool _frozeSeer;
    private float _passiveStartedAt;

    /// <summary>True while the Seer is resting and awaiting voluntary movement.</summary>
    public bool IsPassive => _passive && !_released;

    private IEnumerator Start()
    {
        LevelManager manager = null;

        while (manager == null || manager.Players == null || manager.Players.Count == 0)
        {
            manager = FindFirstObjectByType<LevelManager>();
            yield return null;
        }

        _seer = manager.Players[0];
        if (_seer == null)
        {
            Debug.LogError("[OasisArrival] LevelManager did not resolve an authoritative Seer.", this);
            yield break;
        }

        while (_seer.LinkedInputManager == null)
        {
            yield return null;
        }

        _inputManager = _seer.LinkedInputManager;

        // Allow LevelManager and PersistentPlayerScenePlacement to complete their
        // normal spawn work before this presentation consumes the settled player.
        yield return null;
        yield return null;

        if (!SceneTransit.PlacedThisScene &&
            string.Equals(SceneTransit.NextSpawn, ArrivalSpawnName, System.StringComparison.Ordinal))
        {
            // A first gameplay scene creates the persistent Seer after sceneLoaded,
            // so LevelManager's InitialSpawnPoint performs that first placement.
            // The initial checkpoint and named spawn are the same transform.
            SceneTransit.MarkPlaced();
        }

        EnterPassiveArrival();
    }

    private void Update()
    {
        if (!IsPassive || _seer == null || _inputManager == null)
        {
            return;
        }

        UpdateBubblePresentation();

        if (Time.unscaledTime - _passiveStartedAt < minimumRestDuration)
        {
            return;
        }

        // CharacterPause temporarily changes Frozen to Paused and restores it on
        // unpause. Ignore movement while paused so release cannot strand a paused
        // character in the Frozen condition.
        if (_seer.ConditionState.CurrentState != CharacterStates.CharacterConditions.Frozen)
        {
            return;
        }

        if (_inputManager.PrimaryMovement.magnitude >= movementReleaseDeadzone)
        {
            ReleaseToPlayerControl();
        }
    }

    private void EnterPassiveArrival()
    {
        if (_passive || _released)
        {
            return;
        }

        _passive = true;
        _passiveStartedAt = Time.unscaledTime;

        if (_seer.ConditionState.CurrentState != CharacterStates.CharacterConditions.Frozen)
        {
            _seer.Freeze();
            _frozeSeer = true;
        }

        if (arrivalBubblePrefab != null)
        {
            _bubbleInstance = Instantiate(arrivalBubblePrefab, _seer.transform, false);
            _bubbleInstance.name = arrivalBubblePrefab.name;
            _bubbleInitialScale = _bubbleInstance.transform.localScale;
            _bubbleInstance.transform.localPosition =
                bubbleRestOffset - Vector3.up * arrivalRiseDistance;
        }
        else
        {
            Debug.LogWarning("[OasisArrival] Bubble prefab is not assigned.", this);
        }

        Debug.Log("[OasisArrival] Passive floating began; deliberate Player1 movement will release control.", this);
    }

    private void UpdateBubblePresentation()
    {
        if (_bubbleInstance == null)
        {
            return;
        }

        float elapsed = Time.unscaledTime - _passiveStartedAt;
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / arrivalRiseDuration));
        float bob = Mathf.Sin(elapsed * bobFrequency * Mathf.PI * 2f) * bobAmplitude;
        _bubbleInstance.transform.localPosition =
            bubbleRestOffset - Vector3.up * arrivalRiseDistance * (1f - rise) +
            Vector3.up * bob;
    }

    private void ReleaseToPlayerControl()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        _passive = false;
        RestoreSeerControl();

        if (_bubbleInstance != null)
        {
            StartCoroutine(DismissBubble());
        }

        Debug.Log("[OasisArrival] Deliberate movement detected; Seer control restored.", this);
    }

    private IEnumerator DismissBubble()
    {
        GameObject bubble = _bubbleInstance;
        _bubbleInstance = null;
        float startedAt = Time.unscaledTime;

        while (bubble != null)
        {
            float progress = Mathf.Clamp01(
                (Time.unscaledTime - startedAt) / bubbleDismissDuration
            );
            bubble.transform.localScale = Vector3.Lerp(
                _bubbleInitialScale,
                Vector3.zero,
                Mathf.SmoothStep(0f, 1f, progress)
            );

            if (progress >= 1f)
            {
                break;
            }

            yield return null;
        }

        if (bubble != null)
        {
            Destroy(bubble);
        }
    }

    private void RestoreSeerControl()
    {
        if (!_frozeSeer || _seer == null)
        {
            return;
        }

        _seer.UnFreeze();
        _frozeSeer = false;
    }

    private void OnDisable()
    {
        RestoreSeerControl();

        if (_bubbleInstance != null)
        {
            Destroy(_bubbleInstance);
            _bubbleInstance = null;
        }
    }
}
