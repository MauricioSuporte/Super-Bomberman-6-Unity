using System;
using System.Collections.Generic;
using UnityEngine;

public class AbilitySystem : MonoBehaviour
{
    private readonly Dictionary<string, IPlayerAbility> cache = new();

    private int version;
    public int Version => version;

    private void Awake()
    {
        RebuildCache();
    }

    public void RebuildCache()
    {
        cache.Clear();

        var monos = GetComponents<MonoBehaviour>();
        for (int i = 0; i < monos.Length; i++)
        {
            if (monos[i] is IPlayerAbility ability && !string.IsNullOrEmpty(ability.Id))
                cache[ability.Id] = ability;
        }

        version++;
    }

    public IPlayerAbility Get(string id)
    {
        cache.TryGetValue(id, out var a);
        return a;
    }

    public T Get<T>(string id) where T : class, IPlayerAbility
    {
        return Get(id) as T;
    }

    public bool IsEnabled(string id)
    {
        var a = Get(id);
        return a != null && a.IsEnabled;
    }

    public void Enable(string id)
    {
        if (!AbilityRegistry.TryGetType(id, out var type))
            return;

        var ability = EnsureAbilityComponent(id, type);
        if (ability == null)
            return;

        // PurpleLouie's separate ActionC ability is unaffected by item exclusivity.
        if (id == LineBombAbility.AbilityId && IsEnabled(PowerGloveAbility.AbilityId))
            Disable(PowerGloveAbility.AbilityId);
        else if (id == PowerGloveAbility.AbilityId && IsEnabled(LineBombAbility.AbilityId))
            Disable(LineBombAbility.AbilityId);

        if (id == SearchBombAbility.AbilityId || id == CherryBombAbility.AbilityId)
        {
            string[] bombTypes = { SearchBombAbility.AbilityId, CherryBombAbility.AbilityId, MagnetBombAbility.AbilityId,
                PierceBombAbility.AbilityId, ControlBombAbility.AbilityId,
                PowerBombAbility.AbilityId, RubberBombAbility.AbilityId };
            foreach (string bombType in bombTypes)
                if (bombType != id)
                    Disable(bombType);
        }

        else if (id == MagnetBombAbility.AbilityId || id == PierceBombAbility.AbilityId ||
                 id == ControlBombAbility.AbilityId || id == PowerBombAbility.AbilityId ||
                 id == RubberBombAbility.AbilityId)
        {
            Disable(SearchBombAbility.AbilityId);
            Disable(CherryBombAbility.AbilityId);
        }

        bool wasEnabled = ability.IsEnabled;
        ability.Enable();

        if (!wasEnabled || version == 0)
            version++;
    }

    public void Disable(string id)
    {
        if (!cache.TryGetValue(id, out var ability) || ability == null)
        {
            if (!AbilityRegistry.TryGetType(id, out var type))
                return;

            var existing = GetComponent(type) as MonoBehaviour;
            if (existing != null && existing is IPlayerAbility a2)
            {
                cache[id] = a2;
                ability = a2;
            }
        }

        if (ability == null)
            return;

        bool wasEnabled = ability.IsEnabled;
        ability.Disable();

        if (wasEnabled)
            version++;
    }

    public void DisableAll()
    {
        RebuildCache();

        bool changed = false;

        foreach (var kv in cache)
        {
            var a = kv.Value;
            if (a != null && a.IsEnabled)
            {
                a.Disable();
                changed = true;
            }
        }

        if (changed)
            version++;
    }

    private IPlayerAbility EnsureAbilityComponent(string id, Type type)
    {
        if (cache.TryGetValue(id, out var cached) && cached != null)
            return cached;

        var existing = GetComponent(type) as MonoBehaviour;
        if (existing == null)
            existing = gameObject.AddComponent(type) as MonoBehaviour;

        if (existing is IPlayerAbility ability)
        {
            cache[id] = ability;
            version++;
            return ability;
        }

        return null;
    }
}
