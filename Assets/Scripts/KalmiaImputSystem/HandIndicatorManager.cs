using System;
using System.Collections.Generic;
using UnityEngine;
using KIS.Core;

/// <summary>
/// HandHoldIndicatorが使用するカーソル参照と、アプリ単位の表示ブロックを管理する。
/// 長押し判定やKISの入力状態は管理しない。
/// </summary>
public class HandIndicatorManager : MonoBehaviour
{
    public static HandIndicatorManager Instance { get; private set; }

    [Header("Default cursors")]
    [Tooltip("通常モードのPalmCursorManager。通常カーソルの参照元です。")]
    [SerializeField] private PalmCursorManager defaultCursorManager;
    [SerializeField] private Transform defaultLeftCursor;
    [SerializeField] private Transform defaultRightCursor;

    private readonly HashSet<int> blockedOwnerIds = new HashSet<int>();
    private readonly Dictionary<int, UnityEngine.Object> blockOwners =
        new Dictionary<int, UnityEngine.Object>();

    private Transform currentLeftCursor;
    private Transform currentRightCursor;
    private UnityEngine.Object cursorOwner;
    private int cursorOwnerId;

    public event Action OnConfigurationChanged;

    public bool CanShow
    {
        get
        {
            RemoveDestroyedBlockers();
            return blockedOwnerIds.Count == 0;
        }
    }

    public Transform CurrentLeftCursor => currentLeftCursor;
    public Transform CurrentRightCursor => currentRightCursor;
    public UnityEngine.Object CursorOwner => cursorOwner;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[HandIndicatorManager] 同一シーンに複数のManagerがあります。後から生成されたものを使用します。");
        }

        Instance = this;
        InitializeDefaultCursors();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void InitializeDefaultCursors()
    {
        if (defaultCursorManager == null)
            defaultCursorManager = FindObjectOfType<PalmCursorManager>();

        if (defaultLeftCursor == null && defaultCursorManager != null &&
            defaultCursorManager.uiCursorLeft != null)
        {
            defaultLeftCursor = defaultCursorManager.uiCursorLeft.transform;
        }

        if (defaultRightCursor == null && defaultCursorManager != null &&
            defaultCursorManager.uiCursorRight != null)
        {
            defaultRightCursor = defaultCursorManager.uiCursorRight.transform;
        }

        if (cursorOwner == null)
        {
            currentLeftCursor = defaultLeftCursor;
            currentRightCursor = defaultRightCursor;
        }
    }

    public Transform GetCursorTarget(KISHand hand)
    {
        switch (hand)
        {
            case KISHand.Left:
                return currentLeftCursor;
            case KISHand.Right:
                return currentRightCursor;
            default:
                return null;
        }
    }

    /// <summary>
    /// ownerが現在のカーソル所有者でなければ変更しない。
    /// nullの手は、その側だけ通常カーソルへフォールバックする。
    /// </summary>
    public bool SetCursorTargets(UnityEngine.Object owner,
        Transform leftCursor, Transform rightCursor)
    {
        if (owner == null)
            return false;

        int ownerId = owner.GetInstanceID();
        if (cursorOwnerId != 0 && cursorOwnerId != ownerId && cursorOwner != null)
            return false;

        cursorOwner = owner;
        cursorOwnerId = ownerId;
        currentLeftCursor = leftCursor != null ? leftCursor : defaultLeftCursor;
        currentRightCursor = rightCursor != null ? rightCursor : defaultRightCursor;
        OnConfigurationChanged?.Invoke();
        return true;
    }

    public bool RestoreCursorTargets(UnityEngine.Object owner)
    {
        if (owner == null || cursorOwnerId != owner.GetInstanceID())
            return false;

        RestoreDefaultCursorsInternal();
        OnConfigurationChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 所有権を持つアプリがない場合だけ通常カーソルへ戻す。
    /// 別アプリのカーソル設定を壊さないため、所有中は何もしない。
    /// </summary>
    public void RestoreDefaultCursors()
    {
        if (cursorOwnerId != 0 && cursorOwner != null)
            return;

        if (cursorOwnerId == 0 && currentLeftCursor == defaultLeftCursor &&
            currentRightCursor == defaultRightCursor)
        {
            return;
        }

        RestoreDefaultCursorsInternal();
        OnConfigurationChanged?.Invoke();
    }

    public void Block(UnityEngine.Object owner)
    {
        if (owner == null)
            return;

        int ownerId = owner.GetInstanceID();
        if (blockedOwnerIds.Add(ownerId))
        {
            blockOwners[ownerId] = owner;
            OnConfigurationChanged?.Invoke();
        }
    }

    public void Unblock(UnityEngine.Object owner)
    {
        if (owner == null)
            return;

        if (blockedOwnerIds.Remove(owner.GetInstanceID()))
        {
            blockOwners.Remove(owner.GetInstanceID());
            OnConfigurationChanged?.Invoke();
        }
    }

    /// <summary>
    /// 指定ownerが設定したカーソルと表示ブロックだけを解放する。
    /// 複数回呼んでも結果が変わらない。
    /// </summary>
    public void ReleaseOwner(UnityEngine.Object owner)
    {
        if (owner == null)
            return;

        int ownerId = owner.GetInstanceID();
        bool changed = blockedOwnerIds.Remove(ownerId);
        blockOwners.Remove(ownerId);

        if (cursorOwnerId == ownerId)
        {
            RestoreDefaultCursorsInternal();
            changed = true;
        }

        if (changed)
            OnConfigurationChanged?.Invoke();
    }

    /// <summary>
    /// 共通Closerから呼ぶ終了処理。現在アクティブなownerだけを解放する。
    /// </summary>
    public void ReleaseActiveOwner()
    {
        RemoveDestroyedBlockers();
        if (cursorOwnerId == 0)
            return;

        int ownerId = cursorOwnerId;
        bool changed = blockedOwnerIds.Remove(ownerId);
        blockOwners.Remove(ownerId);
        RestoreDefaultCursorsInternal();

        if (changed || ownerId != 0)
            OnConfigurationChanged?.Invoke();
    }

    private void RestoreDefaultCursorsInternal()
    {
        cursorOwner = null;
        cursorOwnerId = 0;
        currentLeftCursor = defaultLeftCursor;
        currentRightCursor = defaultRightCursor;
    }

    private void RemoveDestroyedBlockers()
    {
        if (blockOwners.Count == 0)
            return;

        List<int> destroyedIds = null;
        foreach (KeyValuePair<int, UnityEngine.Object> pair in blockOwners)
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
        {
            blockOwners.Remove(id);
            blockedOwnerIds.Remove(id);
        }
    }
}
