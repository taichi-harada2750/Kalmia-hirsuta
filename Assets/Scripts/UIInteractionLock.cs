using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 通常UIの入力を一時停止するための、所有者を識別できる軽量なグローバルロックです。
/// ロックの取得者だけが自分のロックを解放できます。
/// </summary>
public static class UIInteractionLock
{
    private static readonly Dictionary<int, UnityEngine.Object> owners =
        new Dictionary<int, UnityEngine.Object>();

    public static event Action<bool> OnLockStateChanged;

    public static bool IsLocked
    {
        get
        {
            RemoveDestroyedOwners();
            return owners.Count > 0;
        }
    }

    public static bool IsOwnedBy(UnityEngine.Object owner)
    {
        if (owner == null)
            return false;

        RemoveDestroyedOwners();
        return owners.ContainsKey(owner.GetInstanceID());
    }

    public static bool Acquire(UnityEngine.Object owner)
    {
        if (owner == null)
            return false;

        RemoveDestroyedOwners();
        bool wasLocked = owners.Count > 0;
        owners[owner.GetInstanceID()] = owner;

        if (!wasLocked)
            OnLockStateChanged?.Invoke(true);

        return true;
    }

    public static bool Release(UnityEngine.Object owner)
    {
        if (owner == null)
            return false;

        bool wasLocked = owners.Count > 0;
        bool removed = owners.Remove(owner.GetInstanceID());

        if (removed && wasLocked && owners.Count == 0)
            OnLockStateChanged?.Invoke(false);

        return removed;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForPlayMode()
    {
        owners.Clear();
        OnLockStateChanged = null;
    }

    private static void RemoveDestroyedOwners()
    {
        if (owners.Count == 0)
            return;

        List<int> destroyedIds = null;
        foreach (KeyValuePair<int, UnityEngine.Object> pair in owners)
        {
            if (pair.Value != null)
                continue;

            if (destroyedIds == null)
                destroyedIds = new List<int>();
            destroyedIds.Add(pair.Key);
        }

        if (destroyedIds == null)
            return;

        foreach (int id in destroyedIds)
            owners.Remove(id);

        if (owners.Count == 0)
            OnLockStateChanged?.Invoke(false);
    }
}
