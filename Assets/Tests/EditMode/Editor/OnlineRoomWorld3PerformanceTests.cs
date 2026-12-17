using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class OnlineRoomEditModeTests
{
    [Test]
    public void World3Blackout_PixelMaskMatchesPlayerAndApprovedTorchCircles()
    {
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var go = new GameObject("World 3 light mask test");
        var area = go.AddComponent<BoxCollider2D>();
        area.size = new Vector2(8, 6);
        area.offset = new Vector2(-1, 1);
        var overlay = go.AddComponent<WorldBlackoutRenderer>();
        var type = typeof(WorldBlackoutRenderer);
        Material material = null;
        try
        {
            Physics2D.SyncTransforms();
            var shader = Shader.Find("SuperBomberman/World Blackout");
            Assert.That(shader, Is.Not.Null);
            material = new Material(shader);
            type.GetField("roomBounds", fields).SetValue(overlay, area);
            type.GetField("runtimeMaterial", fields).SetValue(overlay, material);
            var players = (Vector4[])type.GetField("playerCircles", fields).GetValue(overlay);
            var lights = (Vector4[])type.GetField("roomLightCircles", fields).GetValue(overlay);
            players[0] = new Vector4(-4.75f, 0, 2, 0);
            players[1] = new Vector4(.25f, .5f, 1, 0);
            lights[0] = new Vector4(1, 1.25f, .875f, 0);
            var update = type.GetMethod("UpdateLightMask", fields);
            update.Invoke(overlay, new object[] { 16f, 2, 1 });
            var coverage = (byte[])type.GetField("coverage", fields).GetValue(overlay);
            Assert.AreEqual(128 * 96, coverage.Length);
            int different = 0;
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 128; x++)
                {
                    var center = new Vector2(-5 + (x + .5f) / 16, -2 + (y + .5f) / 16);
                    bool inside = Vector2.Distance(center, players[0]) <= players[0].z ||
                        Vector2.Distance(center, players[1]) <= players[1].z ||
                        Vector2.Distance(center, lights[0]) <= lights[0].z;
                    if (coverage[y * 128 + x] != (inside ? 255 : 0)) different++;
                }
            Assert.AreEqual(0, different);
            update.Invoke(overlay, new object[] { 16f, 0, 0 });
            Assert.IsTrue(System.Array.TrueForAll(coverage, value => value == 0));
        }
        finally
        {
            var texture = (Texture2D)type.GetField("lightMask", fields).GetValue(overlay);
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(go);
        }
    }
}
