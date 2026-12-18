using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// PortMaster only. World 3 rooms mixed Sprites/Default with the URP sprite-lit and sprite-unlit
/// materials, so neighbours in the sort order switched shaders and could not batch. The project
/// has no Light2D, so the lit material already renders as unlit: every one of them draws the
/// same pixels with one shared Sprites/Default material. Presentation only; offline and online
/// clients run it identically and no gameplay or network state is touched.
/// </summary>
public sealed class PortMasterSpriteMaterialUnifier : MonoBehaviour
{
    const string LitShader = "Universal Render Pipeline/2D/Sprite-Lit-Default";
    const string UnlitShader = "Universal Render Pipeline/2D/Sprite-Unlit-Default";
    const int RescanFrames = 30;

    static Material shared;
    bool active;
    int nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!MobileControlsAutoBootstrap.IsPortMaster ||
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var shader = Shader.Find("Sprites/Default");
        if (!shader) return;
        shared = new Material(shader) { name = "PortMaster shared sprite" };
        var host = new GameObject(nameof(PortMasterSpriteMaterialUnifier));
        DontDestroyOnLoad(host);
        host.AddComponent<PortMasterSpriteMaterialUnifier>();
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        active = scene.name.StartsWith("Stage_3-", System.StringComparison.Ordinal);
        // Pools prewarmed during load are inactive; include them once.
        if (active) Unify(FindObjectsInactive.Include);
        nextScan = Time.frameCount + RescanFrames;
    }

    void LateUpdate()
    {
        if (!active || Time.frameCount < nextScan) return;
        nextScan = Time.frameCount + RescanFrames;
        // Picks up spawned bombs, blasts, items and enemies; until then they keep an equivalent material.
        Unify(FindObjectsInactive.Exclude);
    }

    static void Unify(FindObjectsInactive inactive)
    {
        foreach (var renderer in FindObjectsByType<SpriteRenderer>(inactive)) Replace(renderer);
        foreach (var renderer in FindObjectsByType<TilemapRenderer>(inactive)) Replace(renderer);
    }

    static void Replace(Renderer renderer)
    {
        var material = renderer.sharedMaterial;
        if (!material || material == shared) return;
        // Only the stock assets. Runtime instances and tinted materials keep their own state.
        string name = material.name;
        bool stock = name == "Sprite-Lit-Default" && material.shader.name == LitShader ||
            name == "Sprite-Unlit-Default" && material.shader.name == UnlitShader ||
            name == "Sprites-Default" && material.shader.name == "Sprites/Default";
        if (stock && (!material.HasColor("_Color") || material.GetColor("_Color") == Color.white))
            renderer.sharedMaterial = shared;
    }
}
