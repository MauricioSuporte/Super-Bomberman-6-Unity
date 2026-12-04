using UnityEngine;

public class Destructible : MonoBehaviour
{
    public float destructionTime = 0.5f;

    void OnEnable() => ComSceneObjects<Destructible>.Register(this);
    void OnDisable() => ComSceneObjects<Destructible>.Unregister(this);

    private void Start()
    {
        Destroy(gameObject, destructionTime);
    }
}
