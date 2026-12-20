using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Splits the full-screen UI darkness of the spotlight mask into a grid and tells every cell
/// which explosion boxes can reach it. Without it every screen pixel tested every box (five per
/// blast, up to 36), which dropped Stage 2-5 well below 60 FPS on the RK3326 once a few bombs
/// went off. A cell lists up to four boxes; one reached by more runs the full loop as before,
/// so the result is the same pixel for pixel. Only the box layout rebuilds the mesh: the blast
/// fade changes material values alone.
/// </summary>
[DisallowMultipleComponent]
public sealed class SpotlightMaskGrid : BaseMeshEffect
{
    public const string Keyword = "SPOTLIGHT_GRID";
    // About one 16 px tile per cell over the 256 x 224 game screen.
    const int Columns = 16;
    const int Rows = 14;
    const int SlotsPerCell = 4;
    const float None = -1f;
    const float FullLoop = -2f;

    readonly Vector4[] boxes = new Vector4[64];
    int count;
    readonly List<UIVertex> vertices = new(Columns * Rows * 4);
    readonly List<int> indices = new(Columns * Rows * 6);

    /// <summary>
    /// Takes the boxes as the shader receives them: UV centre, UV half size and softness.
    /// Returns whether the grid changed and the mesh was marked for rebuilding.
    /// </summary>
    public bool SetBoxes(Vector4[] centers, Vector4[] halfSizes, float[] softness, int boxCount)
    {
        boxCount = Mathf.Clamp(boxCount, 0, boxes.Length);
        bool changed = boxCount != count;
        for (int i = 0; i < boxCount; i++)
        {
            // Everything a box can lighten: its half size plus the soft edge.
            float edge = Mathf.Max(softness[i], 1e-5f) + 1e-4f;
            var box = new Vector4(centers[i].x, centers[i].y, halfSizes[i].x + edge, halfSizes[i].y + edge);
            if (!changed && boxes[i] == box) continue;
            boxes[i] = box;
            changed = true;
        }
        count = boxCount;
        if (changed && graphic != null) graphic.SetVerticesDirty();
        return changed;
    }

    public void Clear()
    {
        if (count == 0) return;
        count = 0;
        if (graphic != null) graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive()) return;
        Rect rect = graphic.GetPixelAdjustedRect();
        Color32 color = graphic.color;
        vh.Clear();
        vertices.Clear();
        indices.Clear();
        float cellU = 1f / Columns, cellV = 1f / Rows;
        for (int y = 0; y < Rows; y++)
        for (int x = 0; x < Columns; x++)
        {
            float u0 = x * cellU, u1 = u0 + cellU, v0 = y * cellV, v1 = v0 + cellV;
            Vector4 slots = new(None, None, None, None);
            int used = 0;
            for (int i = 0; i < count; i++)
            {
                Vector4 box = boxes[i];
                if (box.x + box.z < u0 || box.x - box.z > u1 || box.y + box.w < v0 || box.y - box.w > v1)
                    continue;
                if (used == SlotsPerCell)
                {
                    slots = new Vector4(FullLoop, None, None, None);
                    break;
                }
                slots[used++] = i;
            }
            int first = vertices.Count;
            Add(rect, color, u0, v0, slots);
            Add(rect, color, u0, v1, slots);
            Add(rect, color, u1, v1, slots);
            Add(rect, color, u1, v0, slots);
            indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
            indices.Add(first + 2); indices.Add(first + 3); indices.Add(first);
        }
        vh.AddUIVertexStream(vertices, indices);
    }

    void Add(Rect rect, Color32 color, float u, float v, Vector4 slots)
    {
        vertices.Add(new UIVertex
        {
            position = new Vector3(rect.x + u * rect.width, rect.y + v * rect.height),
            color = color,
            uv0 = new Vector4(u, v, 0, 0),
            uv1 = slots,
            normal = Vector3.back,
            tangent = new Vector4(1, 0, 0, -1)
        });
    }
}
