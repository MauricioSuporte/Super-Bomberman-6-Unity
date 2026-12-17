using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Netcode;
using Mirror;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class OnlineRoomEditModeTests
{
    // Unity 6000.7 logs an error when a Material getter targets a uniform missing
    // from the shader Properties block; the blackout code and the online coop mask
    // capture read these values back, so every one must stay declared and typed.
    [Test]
    public void BlackoutShaderPropertiesRoundTripWithoutErrors()
    {
        var shaders = new (string shader, string[] ints, string[] floats, string[] vectors)[]
        {
            ("SuperBomberman/World Blackout", new[] { "_SpotlightCount", "_PlayerCount", "_RoomLightCount" },
                new[] { "_PixelsPerUnit" }, new[] { "_CoverageRect" }),
            ("SuperBomberman/Blackout Visible Parts", new[] { "_VisibleColorCount" },
                new[] { "_ColorTolerance", "_BarrelOcclusion", "_BarrelAlpha" },
                new[] { "_SpriteBounds", "_VisibleRegion", "_RoomBounds", "_BarrelBounds", "_BarrelUV", "_BarrelFlip" }),
            ("UI/SpotlightMask", new[] { "_SpotlightCount" },
                new[] { "_Radius", "_Softness", "_EllipseX", "_EllipseY" }, new[] { "_Center" }),
        };
        foreach (var (name, ints, floats, vectors) in shaders)
        {
            var shader = Shader.Find(name);
            Assert.IsNotNull(shader, name);
            var material = new Material(shader);
            try
            {
                foreach (var property in ints)
                {
                    material.SetInteger(property, 3);
                    Assert.AreEqual(3, material.GetInteger(property), name + property);
                }
                foreach (var property in floats)
                {
                    material.SetFloat(property, .25f);
                    Assert.AreEqual(.25f, material.GetFloat(property), name + property);
                }
                foreach (var property in vectors)
                {
                    material.SetVector(property, new Vector4(1, 2, 3, 4));
                    Assert.AreEqual(new Vector4(1, 2, 3, 4), material.GetVector(property), name + property);
                }
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }
        UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator ConveyorWaitsForBlockRemovalAndNormalEnemyHitBlinkLastsOneSecond()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        var parent = new GameObject("ConveyorRegression", typeof(Grid));
        try
        {
            var mapObject = new GameObject("Ground", typeof(UnityEngine.Tilemaps.Tilemap));
            mapObject.transform.SetParent(parent.transform, false);
            var map = mapObject.GetComponent<UnityEngine.Tilemaps.Tilemap>();
            var belt = parent.AddComponent<BattleMode5ConveyorController>();
            belt.enabled = false;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(BattleMode5ConveyorController).GetField("groundTilemap", flags).SetValue(belt, map);
            var cell = new Vector3Int(40, 50, 0);
            var args = new object[] { cell, null, false };
            var blocked = typeof(BattleMode5ConveyorController).GetMethod("IsBlockedForConveyor", flags);
            var breaking = new GameObject("BreakingBlock");
            breaking.transform.SetParent(mapObject.transform);
            breaking.transform.position = map.GetCellCenterWorld(cell);
            breaking.AddComponent<Destructible>().destructionTime = 0.15f;
            Assert.IsTrue((bool)blocked.Invoke(belt, args));
            float deadline = Time.realtimeSinceStartup + 4f;
            while (breaking != null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(breaking == null);
            Assert.IsFalse((bool)blocked.Invoke(belt, args));

            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Bird.prefab");
            var bird = Object.Instantiate(prefab, parent.transform);
            var health = bird.GetComponent<CharacterHealth>();
            health.life = 3;
            health.TakeDamage(1, true);
            Assert.IsTrue(health.InvulnerabilityBlinks);
            Assert.AreEqual(1f, health.hitInvulnerableDuration);
            health.TakeDamage(1, true);
            Assert.AreEqual(2, health.life);
            float hitStarted = Time.time;
            deadline = Time.realtimeSinceStartup + 8f;
            while (Time.time < hitStarted + 1.2f && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsFalse(health.IsInvulnerable);
        }
        finally { Object.DestroyImmediate(parent); }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator AchievementContentTracksProportionalAndStretchedSafeFrame()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Achievements");
        var settings = SaveSystem.GetVideoSettings();
        int original = settings.displayMode;
        try
        {
            var menu = Object.FindAnyObjectByType<AchievementsMenu>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var frame = (RectTransform)typeof(AchievementsMenu).GetField("referenceRect", flags).GetValue(menu);
            var content = (RectTransform)typeof(AchievementsMenu).GetField("contentRoot", flags).GetValue(menu);
            foreach (int mode in new[] { 1, 2, 0 })
            {
                settings.displayMode = mode;
                yield return null;
                yield return null;
                var expected = PixelPerfectViewport.ResolveUiScale(frame.rect.size, mode) / 4f;
                if (mode == 0) expected.x = expected.y = Mathf.Clamp(expected.x, 0.5f, 10f);
                Assert.AreEqual(expected.x, content.localScale.x, 0.001f);
                Assert.AreEqual(expected.y, content.localScale.y, 0.001f);
                Assert.AreSame(frame, content.parent);
                string output = System.Environment.GetEnvironmentVariable("SB6_ACHIEVEMENT_CAPTURES");
                if (!string.IsNullOrEmpty(output))
                {
                    yield return new WaitForSecondsRealtime(1f);
                    CaptureAchievementCanvas(content.GetComponentInParent<Canvas>().rootCanvas,
                        System.IO.Path.Combine(output, "achievements-" + mode + ".png"));
                }
            }
        }
        finally { settings.displayMode = original; }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    static void CaptureAchievementCanvas(Canvas canvas, string path)
    {
        var camera = Camera.main;
        var mode = canvas.renderMode;
        var canvasCamera = canvas.worldCamera;
        var target = camera.targetTexture;
        var active = RenderTexture.active;
        var texture = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
        var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = texture;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            pixels.Apply();
            System.IO.File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            canvas.renderMode = mode;
            canvas.worldCamera = canvasCamera;
            camera.targetTexture = target;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(texture);
            Object.Destroy(pixels);
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public IEnumerator WorldBlackoutKeepsDeathLightUntilPlayerSpriteDisappears()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        var room = new GameObject("DeathLightRoom");
        room.transform.position = new Vector3(1000f, 1000f);
        var player = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab"),
            room.transform.position, Quaternion.identity);
        var material = new Material(UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/WorldBlackout.mat"));
        try
        {
            var bounds = room.AddComponent<BoxCollider2D>();
            bounds.size = Vector2.one * 8;
            bounds.isTrigger = true;
            Physics2D.SyncTransforms();
            var overlay = room.AddComponent<WorldBlackoutRenderer>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(WorldBlackoutRenderer).GetField("roomBounds", flags).SetValue(overlay, bounds);
            overlay.Initialize(material);
            overlay.SetVisible(true);
            var movement = player.GetComponent<MovementController>();
            movement.isDead = true;
            foreach (bool explosion in new[] { false, true })
            {
                movement.PlayDeathVisualLocal(explosion);
                overlay.SendMessage("LateUpdate");
                Assert.AreEqual(1, material.GetInteger("_PlayerCount"));
            }
            player.SetActive(false);
            overlay.SendMessage("LateUpdate");
            Assert.AreEqual(0, material.GetInteger("_PlayerCount"));
        }
        finally
        {
            Object.Destroy(player);
            Object.Destroy(room);
            Object.Destroy(material);
        }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    [Test]
    public void BlackoutRoomGeometryRemainsQueryableWithDisabledColliderAndRotatedOffsetBounds()
    {
        var oldMode = NetSync.Mode; var actor = new GameObject("DisabledBlackoutRoom"); actor.SetActive(false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            NetSync.Mode = NetSync.NetMode.Client;
            var box = actor.AddComponent<BoxCollider2D>(); box.size = new Vector2(8, 6); box.offset = new Vector2(2, -1);
            actor.transform.SetPositionAndRotation(new Vector3(23, 24), Quaternion.Euler(0, 0, 31));
            actor.transform.localScale = new Vector3(2, .75f, 1); box.enabled = false;
            var output = actor.AddComponent<WorldBlackoutRenderer>();
            typeof(WorldBlackoutRenderer).GetField("roomBounds", flags).SetValue(output, box);
            Bounds expected = new(actor.transform.TransformPoint(box.offset - box.size * .5f), Vector3.zero);
            foreach (float x in new[] { -1f, 1f }) foreach (float y in new[] { -1f, 1f })
                expected.Encapsulate(actor.transform.TransformPoint(box.offset + Vector2.Scale(box.size * .5f, new Vector2(x, y))));
            Assert.Less(Vector3.Distance(expected.center, output.RoomWorldBounds.center), .0001f);
            Assert.Less(Vector3.Distance(expected.size, output.RoomWorldBounds.size), .0001f);
            var contains = typeof(WorldBlackoutRenderer).GetMethod("RoomContains", flags);
            Assert.IsTrue((bool)contains.Invoke(output, new object[] { (Vector2)actor.transform.TransformPoint(box.offset) }));
            Assert.IsFalse((bool)contains.Invoke(output, new object[] { (Vector2)actor.transform.TransformPoint(box.offset + Vector2.right * 10) }));
            Assert.IsFalse(box.enabled); Assert.IsNull(actor.GetComponent<Rigidbody2D>());
            NetSync.Mode = NetSync.NetMode.Offline;
            Assert.AreEqual(box.bounds, output.RoomWorldBounds, "Offline keeps native collider bounds, including disabled rooms.");
            Assert.IsFalse((bool)contains.Invoke(output, new object[] { (Vector2)actor.transform.TransformPoint(box.offset) }));
        }
        finally { Object.DestroyImmediate(actor); NetSync.Mode = oldMode; }
    }

    [Test]
    public void BlackoutMaskRecipeRoundTripsIsolatesMaterialsAndDoesNotRevealWhenOccluderIsUnknown()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        bool oldNetworkScene = NetSync.IsNetworkedScene;
        var host = new GameObject("BlackoutMaterialCoordinator"); host.SetActive(false);
        var first = new GameObject("FirstMask", typeof(SpriteRenderer)); var second = new GameObject("SecondMask", typeof(SpriteRenderer));
        var catalog = ScriptableObject.CreateInstance<CoopSceneCatalog>();
        var texture = new Texture2D(4, 4); var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * .5f);
        BombermanNetworkManager manager = null;
        try
        {
            var template = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/BlackoutVisibleParts.mat"); Assert.IsNotNull(template);
            Color original = template.GetColor("_Color");
            manager = host.AddComponent<BombermanNetworkManager>();
            catalog.materials = new[] { template }; catalog.sprites = new[] { sprite };
            typeof(BombermanNetworkManager).GetField("coopCatalog", flags).SetValue(manager, catalog);
            typeof(BombermanNetworkManager).GetField("coopDefaultSpriteMaterial", flags).SetValue(manager, first.GetComponent<SpriteRenderer>().sharedMaterial);
            var recipe = new CoopBlackoutMask { template = 0, spriteBounds = new Vector4(-.5f, -.5f, 1, 1),
                region = new Vector4(0, 0, 1, 1), roomBounds = new Vector4(-10, -10, 10, 10),
                colors = new[] { (Vector4)Color.red }, tolerance = .01f, barrel = true, barrelSprite = 0,
                barrelBounds = new Vector4(-.5f, -.5f, 1, 1), barrelUv = new Vector4(0, 0, 1, 1),
                barrelFlip = new Vector4(-1, 1), barrelWorldToLocal = Matrix4x4.Translate(Vector3.left), barrelAlpha = .7f };
            var frame = new CoopSpriteFrame { id = 71, blackout = recipe };
            using (var writer = NetworkWriterPool.Get())
            { writer.Write(frame); frame = new NetworkReader(writer.ToArray()).Read<CoopSpriteFrame>(); }
            Assert.IsTrue(recipe.Equals(frame.blackout)); Assert.IsTrue(frame.blackout.IsValid());
            var apply = typeof(BombermanNetworkManager).GetMethod("ApplyCoopBlackoutMask", flags);
            var a = first.GetComponent<SpriteRenderer>(); var b = second.GetComponent<SpriteRenderer>();
            Assert.IsTrue((bool)apply.Invoke(manager, new object[] { 71, a, frame.blackout }));
            Assert.IsTrue((bool)apply.Invoke(manager, new object[] { 72, b, frame.blackout }));
            Assert.AreNotSame(template, a.sharedMaterial); Assert.AreNotSame(a.sharedMaterial, b.sharedMaterial);
            Assert.AreEqual(recipe.region, a.sharedMaterial.GetVector("_VisibleRegion"));
            Assert.AreSame(texture, a.sharedMaterial.GetTexture("_BarrelTex"));
            Assert.AreEqual(recipe.barrelWorldToLocal, a.sharedMaterial.GetMatrix("_BarrelWorldToLocal"));
            frame.blackout.colors = new Vector4[8]; frame.blackout.colors[7] = Color.magenta;
            Assert.IsTrue((bool)apply.Invoke(manager, new object[] { 71, a, frame.blackout }));
            Assert.AreEqual((Vector4)Color.magenta, a.sharedMaterial.GetVectorArray("_VisibleColors")[7]);
            Assert.AreEqual((Vector4)Color.red, b.sharedMaterial.GetVectorArray("_VisibleColors")[0]);
            Assert.AreEqual(original, template.GetColor("_Color"));
            var invalid = frame.blackout; invalid.barrelSprite = 99;
            Assert.IsFalse((bool)apply.Invoke(manager, new object[] { 71, a, invalid }));
            invalid.barrelSprite = 0; invalid.colors = new Vector4[9]; Assert.IsFalse(invalid.IsValid());
            var ordinary = new CoopSpriteFrame { id = 72 };
            using (var writer = NetworkWriterPool.Get())
            { writer.Write(ordinary); ordinary = new NetworkReader(writer.ToArray()).Read<CoopSpriteFrame>(); }
            Assert.IsNull(ordinary.blackout);
            typeof(BombermanNetworkManager).GetMethod("ReleaseCoopMaskMaterial", flags).Invoke(manager, new object[] { 71, a });
            Assert.AreNotSame(b.sharedMaterial, a.sharedMaterial);
        }
        finally
        {
            if (manager != null) typeof(BombermanNetworkManager).GetMethod("ClearCoopBlackoutMasks", flags).Invoke(manager, null);
            Object.DestroyImmediate(host); Object.DestroyImmediate(first); Object.DestroyImmediate(second);
            Object.DestroyImmediate(catalog); Object.DestroyImmediate(sprite); Object.DestroyImmediate(texture);
            NetSync.IsNetworkedScene = oldNetworkScene;
        }
    }

    [Test]
    public void ApprovedBlackoutCanWakeInactiveOutputFadeDuringPauseAndRejectNativeTimersAndOldStates()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var oldMode = NetSync.Mode; var instance = typeof(StageBlackout).GetProperty("Instance"); var oldInstance = instance.GetValue(null);
        var clientState = typeof(NetworkClient).GetField("connectState", BindingFlags.Static | BindingFlags.NonPublic); var oldClient = clientState.GetValue(null);
        var paused = typeof(GamePauseController).GetField("<IsPaused>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic); var oldPaused = paused.GetValue(null);
        var actor = new GameObject("ApprovedBlackoutUI", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); actor.SetActive(false);
        var template = new Material(Shader.Find("UI/Default"));
        StageBlackout blackout = null;
        try
        {
            NetSync.Mode = NetSync.NetMode.Client; clientState.SetValue(null, System.Enum.Parse(clientState.FieldType, "Connected")); paused.SetValue(null, true); instance.SetValue(null, null);
            actor.GetComponent<Image>().material = template; blackout = actor.AddComponent<StageBlackout>();
            typeof(StageBlackout).GetField("blackoutImage", flags).SetValue(blackout, actor.GetComponent<Image>());
            var view = new BlackoutView { scene = actor.scene.name, path = blackout.NetworkBlackoutPath, revision = 1, time = 10,
                active = true, alpha = .2f, tileSize = 1, explosions = new[] { new BlackoutSpotlight { id = 5,
                    position = Vector2.one, halfSize = Vector2.one, intensity = .7f } }, roomLights = System.Array.Empty<Vector4>() };
            using (var writer = NetworkWriterPool.Get())
            { writer.Write(view); view = new NetworkReader(writer.ToArray()).Read<BlackoutView>(); }
            blackout.ReceiveNetworkBlackout(view); blackout.PresentNetworkBlackout(9); Assert.IsFalse(actor.activeSelf);
            var next = view; next.revision = 2; next.time = 10.2; next.alpha = .8f;
            blackout.ReceiveNetworkBlackout(next); blackout.PresentNetworkBlackout(10.1);
            Assert.IsTrue(actor.activeSelf); Assert.AreEqual(.5f, (float)typeof(StageBlackout).GetField("_currentA", flags).GetValue(blackout), .0001f);
            var material = (Material)typeof(StageBlackout).GetField("_matInstance", flags).GetValue(blackout);
            typeof(StageBlackout).GetMethod("Awake", flags).Invoke(blackout, null);
            Assert.AreSame(material, typeof(StageBlackout).GetField("_matInstance", flags).GetValue(blackout));
            blackout.SetBlackoutActive(false); blackout.StartOrRenewTimedBlackout(1); blackout.RegisterExplosionSpotlight(99, Vector2.zero, Vector2.one);
            Assert.IsTrue(actor.activeSelf); Assert.IsNull(typeof(StageBlackout).GetField("_timedBlackoutRoutine", flags).GetValue(blackout));
            Assert.AreEqual(1, ((IDictionary)typeof(StageBlackout).GetField("_activeExplosionSpotlights", flags).GetValue(blackout)).Count);
            var clear = next; clear.revision = 3; clear.time = 10.3; clear.active = false; clear.alpha = 0;
            clear.explosions = System.Array.Empty<BlackoutSpotlight>(); blackout.ReceiveNetworkBlackout(clear); blackout.PresentNetworkBlackout(10.4);
            Assert.IsFalse(actor.activeSelf); blackout.ReceiveNetworkBlackout(view); blackout.PresentNetworkBlackout(10.5); Assert.IsFalse(actor.activeSelf);
            var malformed = clear; malformed.revision = 4; malformed.alpha = float.NaN; blackout.ReceiveNetworkBlackout(malformed);
            var history = (List<BlackoutView>)typeof(StageBlackout).GetField("networkBlackoutHistory", flags).GetValue(blackout); Assert.AreEqual(1, history.Count);
            malformed = clear; malformed.revision = 4; malformed.path = "Other"; blackout.ReceiveNetworkBlackout(malformed); Assert.AreEqual(1, history.Count);
            malformed = clear; malformed.revision = 4; malformed.scene = "Other"; blackout.ReceiveNetworkBlackout(malformed); Assert.AreEqual(1, history.Count);
            malformed = clear; malformed.revision = 4; malformed.roomLights = new Vector4[17]; blackout.ReceiveNetworkBlackout(malformed); Assert.AreEqual(1, history.Count);
            for (uint i = 4; i < 80; i++) { clear.revision = i; blackout.ReceiveNetworkBlackout(clear); }
            Assert.AreEqual(64, history.Count);
        }
        finally
        {
            if (blackout != null)
            {
                var material = (Material)typeof(StageBlackout).GetField("_matInstance", flags).GetValue(blackout);
                if (material != null) Object.DestroyImmediate(material);
                typeof(StageBlackout).GetField("_matInstance", flags).SetValue(blackout, null);
            }
            Object.DestroyImmediate(actor); Object.DestroyImmediate(template); instance.SetValue(null, oldInstance);
            NetSync.Mode = oldMode; clientState.SetValue(null, oldClient); paused.SetValue(null, oldPaused);
        }
    }
}
