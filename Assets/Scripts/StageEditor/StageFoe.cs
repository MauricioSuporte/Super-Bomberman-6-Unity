using UnityEngine;

// One kind of enemy that a stage may hold. Loaded one by one, only when the stage uses it.
public sealed class StageFoe : ScriptableObject
{
    public GameObject prefab;

    public static StageFoe Load(string id) => string.IsNullOrEmpty(id) ? null : Resources.Load<StageFoe>("StageEditor/Enemies/" + id);
}
