using System.Collections.Generic;
using UnityEngine;

public sealed class GridAStarPathfinder2D
{
    private static readonly Vector2[] Directions = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
    private readonly List<Collider2D> hits = new(8);
    private readonly List<int> open = new(128);
    private readonly List<Node> nodes = new(256);
    private readonly Dictionary<Vector2, int> openMap = new(256);
    private readonly HashSet<Vector2> closed = new();

    private struct Node
    {
        public Vector2 Pos;
        public int Parent;
        public int G;
        public int F;
    }

    public List<Vector2> FindPath(
        Vector2 start,
        Vector2 goal,
        float tile,
        LayerMask obstacleMask,
        GameObject selfToIgnore,
        int maxNodes,
        int maxExpandSteps,
        float overlapBoxScale = 0.6f)
    {
        if (tile <= 0f) tile = 0.0001f;

        if (start == goal)
        {
            return new List<Vector2> { start };
        }

        if (IsSolidAtWorld(goal, tile, obstacleMask, selfToIgnore, overlapBoxScale))
        {
            return null;
        }

        int Heur(Vector2 a, Vector2 b)
        {
            int dx = Mathf.Abs(Mathf.RoundToInt((a.x - b.x) / tile));
            int dy = Mathf.Abs(Mathf.RoundToInt((a.y - b.y) / tile));
            return dx + dy;
        }

        open.Clear();
        nodes.Clear();
        openMap.Clear();
        closed.Clear();

        nodes.Add(new Node { Pos = start, Parent = -1, G = 0, F = Heur(start, goal) });
        open.Add(0);
        openMap[start] = 0;

        int expanded = 0;

        while (open.Count > 0)
        {
            int bestOpenIndex = 0;
            int bestNodeIndex = open[0];
            int bestF = nodes[bestNodeIndex].F;

            for (int i = 1; i < open.Count; i++)
            {
                int ni = open[i];
                int f = nodes[ni].F;
                if (f < bestF)
                {
                    bestF = f;
                    bestNodeIndex = ni;
                    bestOpenIndex = i;
                }
            }

            open.RemoveAt(bestOpenIndex);
            openMap.Remove(nodes[bestNodeIndex].Pos);

            Vector2 cur = nodes[bestNodeIndex].Pos;
            if (cur == goal)
            {
                return Reconstruct(nodes, bestNodeIndex);
            }

            closed.Add(cur);

            expanded++;
            if (expanded > maxExpandSteps || nodes.Count > maxNodes)
            {
                return null;
            }

            foreach (var direction in Directions)
                ProcessNeighbor(cur + direction * tile, bestNodeIndex);
        }

        return null;

        void ProcessNeighbor(Vector2 np, int parent)
        {
            if (closed.Contains(np)) return;

            int newG = nodes[parent].G + 1;

            if (openMap.TryGetValue(np, out int existing))
            {
                if (newG < nodes[existing].G)
                {
                    var up = nodes[existing];
                    up.G = newG;
                    up.F = newG + Heur(np, goal);
                    up.Parent = parent;
                    nodes[existing] = up;
                }
                return;
            }

            if (IsSolidAtWorld(np, tile, obstacleMask, selfToIgnore, overlapBoxScale))
            {
                closed.Add(np);
                return;
            }

            int idx = nodes.Count;
            nodes.Add(new Node
            {
                Pos = np,
                Parent = parent,
                G = newG,
                F = newG + Heur(np, goal)
            });

            open.Add(idx);
            openMap[np] = idx;
        }

    }

    private static List<Vector2> Reconstruct(List<Node> nodes, int endIndex)
    {
        var path = new List<Vector2>();
        int cur = endIndex;

        while (cur >= 0)
        {
            path.Add(nodes[cur].Pos);
            cur = nodes[cur].Parent;
        }

        path.Reverse();
        return path;
    }

    private bool IsSolidAtWorld(
        Vector2 worldPos,
        float tile,
        LayerMask obstacleMask,
        GameObject selfToIgnore,
        float overlapBoxScale)
    {
        Vector2 size = Vector2.one * (tile * Mathf.Clamp(overlapBoxScale, 0.1f, 1f));
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(obstacleMask);
        Physics2D.OverlapBox(worldPos, size, 0f, filter, hits);

        for (int i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            if (!hit) continue;
            if (selfToIgnore && hit.gameObject == selfToIgnore) continue;

            return true;
        }

        return false;
    }
}