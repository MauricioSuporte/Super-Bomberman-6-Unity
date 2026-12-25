using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed partial class StageBlackout : MonoBehaviour
{
    public static StageBlackout Instance { get; private set; }
    public WorldBlackoutRenderer ActiveWorldOverlay => _active ? worldOverlay : null;

    private const int ShaderMaxSpotlights = 36;

    [Header("UI")]
    [SerializeField] private Image blackoutImage;

    // Custom stages load this component from a prefab and hand over their own canvas.
    internal void UseImage(Image image) => blackoutImage = image;
    [Tooltip("Optional world-space output, allowing sprites to sort above the darkness.")]
    [SerializeField] private WorldBlackoutRenderer worldOverlay;

    [Header("Target Stage")]
    [SerializeField] private bool onlyForWorldStage = true;
    [SerializeField] private int targetWorld = 2;
    [SerializeField] private int targetStage = 5;
    [SerializeField] private bool startActive = true;

    [Header("Blackout")]
    [Range(0f, 1f)]
    [SerializeField] private float blackoutAlpha = 0.92f;
    [SerializeField, Min(0f)] private float fadeInSeconds = 0.25f;

    [Header("Explosion Spotlight")]
    [SerializeField, Min(0.01f)] private float tileWorldSize = 1f;
    [SerializeField, Min(0f)] private float explosionSpotlightSoftness = 0.01f;
    [SerializeField, Min(0f)] private float extraTilesAroundExplosion = 0.1f;
    [SerializeField, Min(1)] private int maxExplosionSpotlights = 36;
    [SerializeField] private bool enableExplosionSpotlights = true;

    private static readonly int IdEllipseX = Shader.PropertyToID("_EllipseX");
    private static readonly int IdEllipseY = Shader.PropertyToID("_EllipseY");
    private static readonly int IdCenter = Shader.PropertyToID("_Center");
    private static readonly int IdRadius = Shader.PropertyToID("_Radius");
    private static readonly int IdSoftness = Shader.PropertyToID("_Softness");
    private static readonly int IdColor = Shader.PropertyToID("_Color");
    private static readonly int IdSpotlightCount = Shader.PropertyToID("_SpotlightCount");
    private static readonly int IdSpotlightCenters = Shader.PropertyToID("_SpotlightCenters");
    private static readonly int IdSpotlightHalfSize = Shader.PropertyToID("_SpotlightHalfSize");
    private static readonly int IdSpotlightSoftness = Shader.PropertyToID("_SpotlightSoftness");
    private static readonly int IdSpotlightIntensity = Shader.PropertyToID("_SpotlightIntensity");

    private sealed class ExplosionSpotlightData
    {
        public Transform Transform;
        public Vector2 LastKnownWorldPosition;
        public Vector2 HalfSizeInTiles;
        public float Intensity;
    }

    Material _originalMat;
    Material _matInstance;
    float _currentA;
    float _targetA;
    bool _active;
    bool visualInitialized;

    readonly Dictionary<int, ExplosionSpotlightData> _activeExplosionSpotlights = new();

    Vector4[] _spotlightCentersCache;
    Vector4[] _spotlightHalfSizeCache;
    float[] _spotlightSoftnessCache;
    float[] _spotlightIntensityCache;

    RectTransform _blackoutRect;
    Canvas _canvas;
    Camera _uiCamera;
    Camera _worldCamera;

    bool _spotlightsDirty;
    Coroutine _timedBlackoutRoutine;
    SpotlightMaskGrid _spotlightGrid;

    // Handheld GPUs pay for every box in every screen pixel of the UI darkness (Stage 2-5).
    static bool UseSpotlightGrid => MobileControlsAutoBootstrap.IsPortMaster || Application.isMobilePlatform;

    void Awake()
    {
        if (visualInitialized) return;
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (!blackoutImage && !worldOverlay) { enabled = false; return; }
        visualInitialized = true;

        maxExplosionSpotlights = Mathf.Clamp(maxExplosionSpotlights, 1, ShaderMaxSpotlights);

        _blackoutRect = blackoutImage != null ? blackoutImage.rectTransform : null;
        _canvas = blackoutImage != null ? blackoutImage.canvas : null;

        if (_canvas != null)
        {
            _uiCamera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : _canvas.worldCamera;
        }

        _worldCamera = Camera.main;

        _originalMat = worldOverlay != null ? worldOverlay.SourceMaterial : blackoutImage.material;
        if (_originalMat != null)
        {
            _matInstance = Instantiate(_originalMat);
            if (worldOverlay != null) worldOverlay.Initialize(_matInstance);
            else blackoutImage.material = _matInstance;
        }

        if (blackoutImage != null) blackoutImage.raycastTarget = false;
        if (blackoutImage != null && worldOverlay == null && UseSpotlightGrid) EnableSpotlightGrid();
        SetOutputVisible(false);

        _currentA = 0f;
        _targetA = Mathf.Clamp01(blackoutAlpha);

        _spotlightCentersCache = new Vector4[ShaderMaxSpotlights];
        _spotlightHalfSizeCache = new Vector4[ShaderMaxSpotlights];
        _spotlightSoftnessCache = new float[ShaderMaxSpotlights];
        _spotlightIntensityCache = new float[ShaderMaxSpotlights];

        if (_matInstance != null) ApplyFullBlackout(0f);

        _active = false;
        _spotlightsDirty = false;
    }

    void EnableSpotlightGrid()
    {
        if (_canvas != null)
        {
            _canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
            _canvas.rootCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
        }
        _spotlightGrid = blackoutImage.GetComponent<SpotlightMaskGrid>();
        if (_spotlightGrid == null) _spotlightGrid = blackoutImage.gameObject.AddComponent<SpotlightMaskGrid>();
        ApplySpotlightGridKeyword();
    }

    void ApplySpotlightGridKeyword()
    {
        if (_matInstance == null) return;
        if (_spotlightGrid != null) _matInstance.EnableKeyword(SpotlightMaskGrid.Keyword);
        else _matInstance.DisableKeyword(SpotlightMaskGrid.Keyword);
    }

    void OnValidate()
    {
        maxExplosionSpotlights = Mathf.Clamp(maxExplosionSpotlights, 1, ShaderMaxSpotlights);
    }

    void Start()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!startActive)
        {
            SetBlackoutActive(false);
            return;
        }

        if (onlyForWorldStage && !IsTargetStage())
        {
            SetOutputVisible(false);
            enabled = false;
            return;
        }

        SetBlackoutActive(true);
    }

    void Update()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!_active || _matInstance == null) return;

        if (fadeInSeconds > 0f && _currentA < _targetA)
        {
            _currentA = Mathf.MoveTowards(
                _currentA, _targetA,
                Time.unscaledDeltaTime / Mathf.Max(0.001f, fadeInSeconds));
            ApplyFullBlackout(_currentA);
        }

        UpdateTrackedPositions();

        if (_spotlightsDirty)
        {
            FlushSpotlightsToShader();
            _spotlightsDirty = false;
        }
    }

    public void SetBlackoutActive(bool active)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (blackoutImage == null && worldOverlay == null) return;

        if (onlyForWorldStage && !IsTargetStage())
        {
            SetOutputVisible(false);
            _active = false;
            return;
        }

        if (active)
        {
            if (_matInstance == null && _originalMat != null)
            {
                _matInstance = Instantiate(_originalMat);
                ApplySpotlightGridKeyword();
            }

            if (_worldCamera == null) _worldCamera = Camera.main;

            if (blackoutImage != null) blackoutImage.material = _matInstance;
            SetOutputVisible(true);
            _active = true;
            _targetA = Mathf.Clamp01(blackoutAlpha);

            if (fadeInSeconds <= 0f)
            {
                _currentA = _targetA;
                ApplyFullBlackout(_currentA);
            }
            else
            {
                _currentA = 0f;
                ApplyFullBlackout(0f);
            }

            _spotlightsDirty = true;
            return;
        }

        _active = false;
        _currentA = 0f;
        _activeExplosionSpotlights.Clear();

        if (_matInstance != null)
        {
            ApplyFullBlackout(0f);
            ClearExplosionSpotlights();
        }

        if (blackoutImage != null) blackoutImage.material = null;
        SetOutputVisible(false);
    }

    public void StartOrRenewTimedBlackout(float durationSeconds)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (_timedBlackoutRoutine != null)
            StopCoroutine(_timedBlackoutRoutine);

        _timedBlackoutRoutine = StartCoroutine(TimedBlackoutRoutine(Mathf.Max(0.01f, durationSeconds)));
    }

    private System.Collections.IEnumerator TimedBlackoutRoutine(float durationSeconds)
    {
        SetBlackoutActive(true);
        yield return new WaitForSeconds(durationSeconds);
        SetBlackoutActive(false);
        _timedBlackoutRoutine = null;
    }

    public float GetExplosionLightReach(int reach, int indestructibleStopDistance)
    {
        // Preserve the legacy UI mask. This changes only light geometry, never
        // explosion propagation, damage, chain reactions or tile handlers.
        if (worldOverlay == null) return reach;
        if (indestructibleStopDistance > 0)
        {
            // The hard pixel edge reaches into the blocking tile by the authored padding.
            return Mathf.Max(0.01f, indestructibleStopDistance -
                extraTilesAroundExplosion);
        }
        return reach > 0 ? reach + 0.5f : 0f;
    }

    public void RegisterExplosionSpotlight(int id, Vector2 worldPosition, Vector2 halfSizeInTiles)
    {
        RegisterExplosionSpotlight(id, null, worldPosition, halfSizeInTiles);
    }

    public void RegisterExplosionSpotlight(int id, Transform t, Vector2 worldPosition, Vector2 halfSizeInTiles)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!enableExplosionSpotlights || !_active || _matInstance == null) return;

        _activeExplosionSpotlights[id] = new ExplosionSpotlightData
        {
            Transform = t,
            LastKnownWorldPosition = worldPosition,
            HalfSizeInTiles = new Vector2(
                Mathf.Max(0.01f, halfSizeInTiles.x),
                Mathf.Max(0.01f, halfSizeInTiles.y)),
            Intensity = 0f
        };

        _spotlightsDirty = true;
    }

    public void UpdateExplosionSpotlight(int id, float intensity)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (!_activeExplosionSpotlights.TryGetValue(id, out var data)) return;

        float clamped = Mathf.Clamp01(intensity);
        if (Mathf.Approximately(data.Intensity, clamped)) return;

        data.Intensity = clamped;
        _spotlightsDirty = true;
    }

    public void UnregisterExplosionSpotlight(int id)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (_activeExplosionSpotlights.Remove(id))
            _spotlightsDirty = true;
    }

    void UpdateTrackedPositions()
    {
        foreach (var kv in _activeExplosionSpotlights)
        {
            var data = kv.Value;
            if (data.Transform == null) continue;

            Vector2 current = data.Transform.position;
            if (current == data.LastKnownWorldPosition) continue;

            data.LastKnownWorldPosition = current;
            _spotlightsDirty = true;
        }
    }

    void FlushSpotlightsToShader()
    {
        if (_matInstance == null) return;

        if (worldOverlay != null)
        {
            int worldCount = 0;
            foreach (var data in _activeExplosionSpotlights.Values)
            {
                if (data.Intensity <= 0f) continue;
                if (worldCount >= maxExplosionSpotlights) break;
                Vector2 center = data.LastKnownWorldPosition;
                _spotlightCentersCache[worldCount] = new Vector4(center.x, center.y, 0f, 0f);
                _spotlightHalfSizeCache[worldCount] = new Vector4(
                    (data.HalfSizeInTiles.x + extraTilesAroundExplosion) * tileWorldSize,
                    (data.HalfSizeInTiles.y + extraTilesAroundExplosion) * tileWorldSize, 0f, 0f);
                _spotlightIntensityCache[worldCount] = data.Intensity;
                worldCount++;
            }
            worldOverlay.SetExplosionCoverage(_spotlightCentersCache, _spotlightHalfSizeCache, _spotlightIntensityCache);
            _matInstance.SetInteger(IdSpotlightCount, worldCount);
            _matInstance.SetVectorArray(IdSpotlightCenters, _spotlightCentersCache);
            _matInstance.SetVectorArray(IdSpotlightHalfSize, _spotlightHalfSizeCache);
            _matInstance.SetFloatArray(IdSpotlightIntensity, _spotlightIntensityCache);
            return;
        }

        Camera worldCam = _worldCamera != null ? _worldCamera : (_worldCamera = Camera.main);
        if (worldCam == null || _blackoutRect == null)
        {
            _matInstance.SetInteger(IdSpotlightCount, 0);
            return;
        }

        Rect rect = _blackoutRect.rect;

        int count = 0;
        foreach (var kv in _activeExplosionSpotlights)
        {
            if (count >= maxExplosionSpotlights) break;

            var data = kv.Value;
            Vector2 worldPos = data.LastKnownWorldPosition;

            Vector3 worldPos3 = new Vector3(worldPos.x, worldPos.y, 0f);
            Vector3 screenC = worldCam.WorldToScreenPoint(worldPos3);
            Vector3 screenR = worldCam.WorldToScreenPoint(worldPos3 + new Vector3(tileWorldSize, 0f, 0f));
            Vector3 screenU = worldCam.WorldToScreenPoint(worldPos3 + new Vector3(0f, tileWorldSize, 0f));

            bool okC = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _blackoutRect, screenC, _uiCamera, out Vector2 localC);
            bool okR = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _blackoutRect, screenR, _uiCamera, out Vector2 localR);
            bool okU = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _blackoutRect, screenU, _uiCamera, out Vector2 localU);

            Vector2 uv;
            Vector4 halfSizes;

            if (okC)
            {
                float u = Mathf.InverseLerp(rect.xMin, rect.xMax, localC.x);
                float v = Mathf.InverseLerp(rect.yMin, rect.yMax, localC.y);
                uv = new Vector2(u, v);

                float tileU = okR
                    ? Mathf.Abs(Mathf.InverseLerp(rect.xMin, rect.xMax, localR.x) - u)
                    : 0f;
                float tileV = okU
                    ? Mathf.Abs(Mathf.InverseLerp(rect.yMin, rect.yMax, localU.y) - v)
                    : 0f;

                halfSizes = new Vector4(
                    tileU * (data.HalfSizeInTiles.x + extraTilesAroundExplosion),
                    tileV * (data.HalfSizeInTiles.y + extraTilesAroundExplosion),
                    0f,
                    0f
                );
            }
            else
            {
                uv = new Vector2(0.5f, 0.5f);
                halfSizes = Vector4.zero;
            }

            _spotlightCentersCache[count] = new Vector4(uv.x, uv.y, 0f, 0f);
            _spotlightHalfSizeCache[count] = halfSizes;
            _spotlightSoftnessCache[count] = explosionSpotlightSoftness;
            _spotlightIntensityCache[count] = data.Intensity;
            count++;
        }

        _matInstance.SetInteger(IdSpotlightCount, count);
        _matInstance.SetVectorArray(IdSpotlightCenters, _spotlightCentersCache);
        _matInstance.SetVectorArray(IdSpotlightHalfSize, _spotlightHalfSizeCache);
        if (_spotlightGrid != null)
            _spotlightGrid.SetBoxes(_spotlightCentersCache, _spotlightHalfSizeCache, _spotlightSoftnessCache, count);
        _matInstance.SetFloatArray(IdSpotlightSoftness, _spotlightSoftnessCache);
        _matInstance.SetFloatArray(IdSpotlightIntensity, _spotlightIntensityCache);
    }

    void ClearExplosionSpotlights()
    {
        if (_spotlightGrid != null) _spotlightGrid.Clear();
        if (_matInstance == null) return;
        _matInstance.SetInteger(IdSpotlightCount, 0);
    }

    bool IsTargetStage()
    {
        if (StageIntroTransition.Instance != null)
        {
            return StageIntroTransition.Instance.world == targetWorld &&
                   StageIntroTransition.Instance.stageNumber == targetStage;
        }

        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid()) return false;
        string n = scene.name;
        return n.Contains($"{targetWorld}-{targetStage}") || n.Contains($"{targetWorld}_{targetStage}");
    }

    void ApplyFullBlackout(float a)
    {
        if (_matInstance == null) return;
        if (worldOverlay != null)
        {
            _matInstance.SetColor(IdColor, new Color(0f, 0f, 0f, Mathf.Clamp01(a)));
            return;
        }
        _matInstance.SetFloat(IdEllipseX, 1f);
        _matInstance.SetFloat(IdEllipseY, 1f);
        _matInstance.SetVector(IdCenter, new Vector4(-10f, -10f, 0f, 0f));
        _matInstance.SetFloat(IdRadius, 0.001f);
        _matInstance.SetFloat(IdSoftness, 0.001f);
        _matInstance.SetColor(IdColor, new Color(0f, 0f, 0f, Mathf.Clamp01(a)));
    }

    void SetOutputVisible(bool visible)
    {
        if (worldOverlay != null) worldOverlay.SetVisible(visible);
        else if (blackoutImage != null) blackoutImage.gameObject.SetActive(visible);
    }

    void OnDestroy()
    {
        PublishNetworkBlackoutClear();
        if (Instance == this) Instance = null;
        if (_matInstance != null) Destroy(_matInstance);
    }
}
