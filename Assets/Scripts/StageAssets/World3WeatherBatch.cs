using UnityEngine;

namespace StageAssets
{
    // Keep one quad per particle and the original palette and RNG sequence.
    // Authority still exports individual sprite definitions for remote clients.
    internal sealed class World3WeatherBatch
    {
        private readonly Mesh mesh;
        private readonly MeshRenderer renderer;
        private readonly Material material;
        private readonly Vector3[] vertices;

        internal static World3WeatherBatch Create(Camera camera, int count, Color[] palette, bool localOnly = false)
        {
            if (!MobileControlsAutoBootstrap.IsPortMaster || Mirror.NetworkServer.active ||
                !localOnly && !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || count > 16383)
                return null;
            var shader = Resources.Load<Shader>("World3Weather");
            return shader && shader.isSupported ? new World3WeatherBatch(camera, count, palette, shader) : null;
        }

        private World3WeatherBatch(Camera camera, int count, Color[] palette, Shader shader)
        {
            var go = new GameObject("World 3 weather");
            go.transform.SetParent(camera.transform, false);
            // Keep both the pivot and culling bounds inside the camera frustum.
            go.transform.localPosition = Vector3.forward * Mathf.Max(1f, camera.nearClipPlane + .5f);
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sortingOrder = 100;
            material = new Material(shader);
            renderer.sharedMaterial = material;
            mesh = new Mesh { name = "Weather particles" };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            vertices = new Vector3[4 * count];
            var colors = new Color32[vertices.Length];
            var indices = new int[6 * count];
            for (int i = 0; i < count; i++)
            {
                Color c = palette[Random.Range(0, palette.Length)];
                Color32 color = QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
                int v = 4 * i, t = 6 * i;
                colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = color;
                indices[t] = indices[t + 3] = v;
                indices[t + 1] = v + 1;
                indices[t + 2] = indices[t + 4] = v + 2;
                indices[t + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.triangles = indices;
        }

        internal void SetCamera(Camera camera)
        {
            renderer.transform.SetParent(camera.transform, false);
            renderer.transform.localPosition = Vector3.forward * Mathf.Max(1f, camera.nearClipPlane + .5f);
        }
        internal void SetVisible(bool visible) => renderer.enabled = visible;
        internal void Place(int index, float x, float y, float size)
        {
            const float z = 0;
            int v = 4 * index;
            float r = .5f * size;
            vertices[v] = new Vector3(x - r, y - r, z);
            vertices[v + 1] = new Vector3(x - r, y + r, z);
            vertices[v + 2] = new Vector3(x + r, y + r, z);
            vertices[v + 3] = new Vector3(x + r, y - r, z);
        }

        internal void Submit()
        {
            mesh.SetVertices(vertices);
            mesh.RecalculateBounds();
#if SB6_PORTMASTER_FPS
            if (renderer.isVisible)
                PortMasterSceneFps.ObservedEffects |= PortMasterSceneFps.Effect.ParticleMesh;
#endif
        }

        internal void Dispose()
        {
            if (renderer) Object.Destroy(renderer.gameObject);
            Object.Destroy(mesh);
            Object.Destroy(material);
        }
    }
}
