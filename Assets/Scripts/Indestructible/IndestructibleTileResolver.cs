using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class IndestructibleTileResolver : MonoBehaviour
{
    [Serializable]
    public sealed class TileGroup
    {
        public string id;
        public TileBase[] tiles;
        public MonoBehaviour handler;
    }

    [SerializeField] private List<TileGroup> groups = new();

    readonly Dictionary<TileBase, IIndestructibleTileHandler> _map = new();

    void Awake()
    {
        FrameObjectCache<IndestructibleTileResolver>.Track(this);
        Rebuild();
    }

    void OnDestroy() => FrameObjectCache<IndestructibleTileResolver>.Untrack(this);

    void OnEnable() => ComSceneObjects<IndestructibleTileResolver>.Invalidate();

    void OnDisable() => ComSceneObjects<IndestructibleTileResolver>.Invalidate();

    void OnValidate()
    {
        if (!Application.isPlaying)
            return;

        Rebuild();
    }

    void Rebuild()
    {
        _map.Clear();

        if (groups == null)
            return;

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g == null || g.tiles == null || g.tiles.Length == 0 || g.handler == null)
                continue;

            if (g.handler is not IIndestructibleTileHandler h)
                continue;

            for (int t = 0; t < g.tiles.Length; t++)
            {
                var tile = g.tiles[t];
                if (tile == null)
                    continue;

                _map[tile] = h;
            }
        }
    }

    // Custom stages give every gimmick its own resolver. Ask the others too.
    bool TryGetSharedHandler(TileBase tile, out IIndestructibleTileHandler handler)
    {
        var others = FrameObjectCache<IndestructibleTileResolver>.Active();
        for (int i = 0; i < others.Length; i++)
            if (others[i] != this && others[i].TryGetOwnHandler(tile, out handler)) return true;
        handler = null;
        return false;
    }

    public bool TryGetHandler(TileBase tile, out IIndestructibleTileHandler handler) =>
        TryGetOwnHandler(tile, out handler) || (tile != null && TryGetSharedHandler(tile, out handler));

    bool TryGetOwnHandler(TileBase tile, out IIndestructibleTileHandler handler)
    {
        if (tile == null)
        {
            handler = null;
            return false;
        }

        return _map.TryGetValue(tile, out handler) && handler != null;
    }
}
