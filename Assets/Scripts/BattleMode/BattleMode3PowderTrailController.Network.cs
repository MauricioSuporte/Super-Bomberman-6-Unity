using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    public struct PowderTrailFrame : NetworkMessage
    {
        public string scene, path;
        public uint revision;
        public double time;
        // One per connected trail, in the order every peer builds from the same layout.
        // -1 is the approved end; no client hitboxes or ignition.
        public int[] frames;
    }
}

public sealed partial class BattleMode3PowderTrailController
{
    readonly List<PowderTrailFrame> networkPowderHistory = new(32);
    uint networkPowderRevision, receivedNetworkPowderRevision, appliedNetworkPowderRevision;
    float nextNetworkPowderHeartbeat;
    string networkPowderPath;

    /// <summary>The latest fire drawing among the trails, or -1. For diagnostics.</summary>
    public int PresentedPowderFrame
    {
        get
        {
            int frame = -1;
            for (int i = 0; i < trails.Count; i++) frame = Mathf.Max(frame, trails[i].frame);
            return frame;
        }
    }

    public string NetworkPowderPath
    {
        get
        {
            if (networkPowderPath != null) return networkPowderPath;
            networkPowderPath = name;
            for (var parent = transform.parent; parent != null; parent = parent.parent) networkPowderPath = parent.name + "/" + networkPowderPath;
            return networkPowderPath;
        }
    }

    // In the same order on every peer.
    internal IEnumerable<UnityEngine.Tilemaps.TileBase> ExplosionTiles()
    {
        BuildExplosionTiles();
        foreach (var set in new[] { horizontalExplosionTiles, horizontalExplosionTilesFlippedY, verticalExplosionTiles, verticalExplosionTilesFlippedX, cornerExplosionTiles, jointExplosionTiles })
            if (set != null) foreach (var tile in set) if (tile) yield return tile;
    }

    void Update()
    {
        if (NetSync.Mode == NetSync.NetMode.Client) PresentNetworkPowder();
        else PublishNetworkPowder();
    }

    void ReportNetworkPowderFrame(Trail trail, int frame)
    {
        trail.frame = frame;
        PublishNetworkPowder(force: true);
    }

    void PublishNetworkPowder(bool force = false)
    {
        if (!NetSync.IsServer || !NetworkServer.active || NetworkServer.isLoadingScene ||
            !BattleArenaLayout.Has(gameObject.scene.name, 3) || (!force && Time.unscaledTime < nextNetworkPowderHeartbeat)) return;
        nextNetworkPowderHeartbeat = Time.unscaledTime + 0.5f;
        var frames = new int[trails.Count];
        for (int i = 0; i < frames.Length; i++) frames[i] = trails[i].frame;
        NetworkServer.SendToReady(new PowderTrailFrame { scene = gameObject.scene.name, path = NetworkPowderPath,
            revision = ++networkPowderRevision, time = NetworkTime.localTime, frames = frames });
    }

    public void ReceiveNetworkPowder(PowderTrailFrame state)
    {
        if (NetSync.Mode != NetSync.NetMode.Client || !NetworkClient.active || NetworkServer.active ||
            state.scene != gameObject.scene.name || state.path != NetworkPowderPath || state.frames == null ||
            double.IsNaN(state.time) || double.IsInfinity(state.time) ||
            !NetworkInputHistory.IsNewer(state.revision, receivedNetworkPowderRevision)) return;
        BuildExplosionTiles();
        if (trails.Count != state.frames.Length) BuildTrailCells();
        if (trails.Count != state.frames.Length) return;
        int frameCount = GetMaxExplosionFrameCount();
        foreach (int frame in state.frames) if (frame < -1 || frame >= frameCount) return;
        receivedNetworkPowderRevision = state.revision;
        if (NetworkClient.localPlayer != null && NetworkClient.localPlayer.TryGetComponent<NetworkTransformReliable>(out var sync))
            state.time += NetworkClient.sendInterval * (sync.sendIntervalMultiplier - 1 + (sync.timelineOffset ? sync.sendIntervalMultiplier : 0));
        networkPowderHistory.Add(state);
        if (networkPowderHistory.Count > 32) networkPowderHistory.RemoveAt(0);
    }

    void PresentNetworkPowder()
    {
        if (NetSync.Mode != NetSync.NetMode.Client || !NetworkClient.active || NetworkServer.active || GamePauseController.IsPaused ||
            networkPowderHistory.Count == 0 || networkPowderHistory[0].time > NetworkTime.time) return;
        while (networkPowderHistory.Count > 1 && networkPowderHistory[1].time <= NetworkTime.time) networkPowderHistory.RemoveAt(0);
        var state = networkPowderHistory[0];
        if (state.revision == appliedNetworkPowderRevision) return;
        ResolveReferences();
        if (groundTilemap == null) return;
        BuildTrailCells();
        for (int i = 0; i < trails.Count && i < state.frames.Length; i++)
        {
            var trail = trails[i];
            int frame = state.frames[i];
            if (frame < 0)
            {
                RestoreOriginalTiles(trail);
                trail.frame = -1;
                continue;
            }
            if (trail.originalTiles.Count == 0) CacheOriginalTiles(trail, captureStableState: false);
            if (trail.frame != frame) ApplyExplosionTileFrame(trail, frame);
        }
        appliedNetworkPowderRevision = state.revision;
    }

    void ClearNetworkPowderHistory()
    {
        networkPowderHistory.Clear();
        appliedNetworkPowderRevision = 0;
    }
}
