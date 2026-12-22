using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using KIS.Core;
using KIS.Output;

/// <summary>
/// 評価UIボタンまたはブロッキングパネルの2D矩形領域を表します（純粋ロジック用）。
/// </summary>
public struct KanaEvaluationRectArea
{
    public int Index;
    public Vector2 Center;
    public Vector2 HalfSize;
    public bool IsInteractable;

    public KanaEvaluationRectArea(int index, Vector2 center, Vector2 halfSize, bool isInteractable = true)
    {
        Index = index;
        Center = center;
        HalfSize = halfSize;
        IsInteractable = isInteractable;
    }
}

/// <summary>
/// 評価UIボタンに対する座標ベース矩形HitTest（ヒステリシス・重複時最寄り中心選択・無効除外）を
/// 行う純粋ロジッククラスです。
/// </summary>
public static class KanaEvaluationButtonHitTester
{
    public static int ResolveButtonIndex(
        Vector2 localPoint,
        IReadOnlyList<KanaEvaluationRectArea> areas,
        int previousIndex,
        float hysteresisMargin = 4f)
    {
        if (areas == null || areas.Count == 0)
            return -1;

        float safeMargin = Math.Max(0f, hysteresisMargin);
        int bestIndex = -1;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < areas.Count; i++)
        {
            KanaEvaluationRectArea area = areas[i];
            if (!area.IsInteractable || area.HalfSize.x <= 0f || area.HalfSize.y <= 0f)
                continue;

            float margin = (previousIndex >= 0 && area.Index == previousIndex) ? safeMargin : 0f;
            float dx = Math.Abs(localPoint.x - area.Center.x);
            float dy = Math.Abs(localPoint.y - area.Center.y);

            if (dx <= area.HalfSize.x + margin && dy <= area.HalfSize.y + margin)
            {
                float distSq = dx * dx + dy * dy;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIndex = area.Index;
                }
            }
        }

        return bestIndex;
    }

    public static bool ContainsAnyArea(Vector2 localPoint, IReadOnlyList<KanaEvaluationRectArea> areas, float margin = 0f)
    {
        if (areas == null || areas.Count == 0)
            return false;

        float safeMargin = Math.Max(0f, margin);
        for (int i = 0; i < areas.Count; i++)
        {
            KanaEvaluationRectArea area = areas[i];
            if (!area.IsInteractable || area.HalfSize.x <= 0f || area.HalfSize.y <= 0f)
                continue;

            float dx = Math.Abs(localPoint.x - area.Center.x);
            float dy = Math.Abs(localPoint.y - area.Center.y);
            if (dx <= area.HalfSize.x + safeMargin && dy <= area.HalfSize.y + safeMargin)
                return true;
        }

        return false;
    }
}

/// <summary>
/// 評価UI操作における「操作した手と対象ボタンを保持し、1ジェスチャーにつき1回だけ確定する」
/// 純粋状態機械です。
/// </summary>
public struct KanaEvaluationGestureState
{
    private long nextOperationId;
    private long activeOperationId;
    private bool isActive;
    private bool isConsumed;
    private int ownerHandId;
    private int targetButtonIndex;

    public bool IsActive => isActive;
    public bool IsConsumed => isConsumed;
    public int OwnerHandId => ownerHandId;
    public int TargetButtonIndex => targetButtonIndex;
    public long ActiveOperationId => activeOperationId;

    public bool TryBeginGrab(int handId, int buttonIndex, bool isTracked, out long operationId)
    {
        operationId = 0;
        if (!isTracked || isActive || buttonIndex < 0)
            return false;

        nextOperationId++;
        activeOperationId = nextOperationId;
        isActive = true;
        isConsumed = false;
        ownerHandId = handId;
        targetButtonIndex = buttonIndex;
        operationId = activeOperationId;
        return true;
    }

    public bool TryCommitRelease(
        int handId,
        bool isTracked,
        bool isButtonStillValid,
        bool isPointerStillOnTarget,
        out int committedButtonIndex)
    {
        committedButtonIndex = -1;
        if (!isActive || isConsumed || handId != ownerHandId)
            return false;

        int candidateIndex = targetButtonIndex;
        // 再入や重複Releaseで二重確定しないよう、確定判定前に必ず消費済みにする
        isConsumed = true;
        isActive = false;
        targetButtonIndex = -1;

        if (!isTracked || !isButtonStillValid || !isPointerStillOnTarget || candidateIndex < 0)
            return false;

        committedButtonIndex = candidateIndex;
        return true;
    }

    public void CancelIfOwner(int handId)
    {
        if (isActive && ownerHandId == handId)
            CancelAll();
    }

    public void CancelAll()
    {
        isActive = false;
        isConsumed = true;
        targetButtonIndex = -1;
    }
}

/// <summary>
/// 評価UI（KanaTextInputEvaluationView）専用の KIS 入力アダプタです。
/// ・UnityUIOutputAdapter.OnGrabDetectedWithHand / OnReleaseDetectedWithHand を購読し、
///   評価UIボタンの RectTransform 座標HitTestと1ジェスチャー1確定を行います。
/// ・KanaRingController へ前面ブロッカーを登録し、評価UI操作時に背後の文字選択・リング回転を防ぎます。
/// ・UIInteractionLock による文字盤ロック中でも評価操作を許可し、共通ロック自体は解除しません。
/// ・既定で KISHand.Mouse は標準 Unity EventSystem に委ね、マウス操作とショートカットを二重発火なく維持します。
/// </summary>
public class KanaEvaluationKISInputAdapter : MonoBehaviour
{
    [Header("KIS & Keyboard References")]
    [SerializeField] private UnityUIOutputAdapter kisAdapter;
    [SerializeField] private KISManager kisManager;
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private KanaRingController ringController;

    [Header("HitTest & Hand Policy")]
    [Tooltip("ONにするとシーン内のアクティブなPalmVisualizer Transformからライブカーソル中心を取得します。")]
    [SerializeField] private bool useLiveCursorTransform = true;
    [Tooltip("ON（既定）時は KISHand.Mouse を無視し、標準 Unity UI Button のマウスクリックに任せます（二重発火防止）。")]
    [SerializeField] private bool ignoreMouseHand = true;
    [Tooltip("Grab開始時・Release判定時のボタン境界ヒステリシス余白（Canvasローカル単位）。")]
    [SerializeField] private float hitTestHysteresisMargin = 5f;
    [Tooltip("Grab開始瞬間の揺れを吸収する直近Hover猶予時間（秒）。")]
    [SerializeField] private float grabHoverGraceSeconds = 0.12f;

    [Header("Visual Feedback")]
    [SerializeField] private float hoverScaleMultiplier = 1.04f;
    [SerializeField] private float pressedScaleMultiplier = 0.96f;

    private struct ButtonVisualRecord
    {
        public Button Button;
        public Image Image;
        public Color BaseColor;
        public Vector3 BaseScale;
    }

    private RectTransform overlayRoot;
    private readonly List<ButtonVisualRecord> registeredButtons = new List<ButtonVisualRecord>(16);
    private readonly List<RectTransform> blockingPanels = new List<RectTransform>(4);
    private readonly List<KanaEvaluationRectArea> buttonAreaBuffer = new List<KanaEvaluationRectArea>(16);
    private readonly List<KanaEvaluationRectArea> panelAreaBuffer = new List<KanaEvaluationRectArea>(4);
    private readonly Dictionary<KISHand, Transform> liveCursorCache = new Dictionary<KISHand, Transform>();
    private readonly Dictionary<KISHand, int> handHoverButtonMap = new Dictionary<KISHand, int>();
    private readonly Dictionary<KISHand, int> lastStableHoverButtonMap = new Dictionary<KISHand, int>();
    private readonly Dictionary<KISHand, float> lastStableHoverTimeMap = new Dictionary<KISHand, float>();

    private KanaEvaluationGestureState gestureState;
    private bool subscribed;
    private bool suppressButtonInput;
    private Button activeMousePressedButton;
    private readonly Dictionary<Button, float> lastMouseButtonInteractionTime = new Dictionary<Button, float>();
    private const float SimultaneousHandMouseDebounceSec = 0.15f;

    public int RegisteredButtonCount => registeredButtons.Count;
    public bool HasActiveGrab => gestureState.IsActive;

    /// <summary>
    /// 物理マウスによるパネルドラッグ中など、KISボタン確定を一時抑止しつつ
    /// 背後のキーボード操作ブロックを維持するためのフラグです（Phase 3.1.1）。
    /// </summary>
    public bool SuppressButtonInput
    {
        get => suppressButtonInput;
        set
        {
            if (suppressButtonInput != value)
            {
                suppressButtonInput = value;
                if (suppressButtonInput)
                    CancelActiveGestureAndVisuals();
            }
        }
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        RefreshLiveCursorCache();
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
        CancelActiveGestureAndVisuals();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    public void SetOverlayRoot(RectTransform root)
    {
        overlayRoot = root;
    }

    public void ClearButtons()
    {
        CancelActiveGestureAndVisuals();
        registeredButtons.Clear();
    }

    public void RegisterButton(Button button)
    {
        if (button == null)
            return;

        for (int i = 0; i < registeredButtons.Count; i++)
        {
            if (registeredButtons[i].Button == button)
                return;
        }

        Image img = button.GetComponent<Image>();
        Vector3 baseScale = button.transform.localScale;
        if (baseScale == Vector3.zero)
            baseScale = Vector3.one;

        registeredButtons.Add(new ButtonVisualRecord
        {
            Button = button,
            Image = img,
            BaseColor = img != null ? img.color : Color.white,
            BaseScale = baseScale
        });

        KanaButtonMousePointerHook hook = button.GetComponent<KanaButtonMousePointerHook>();
        if (hook == null)
            hook = button.gameObject.AddComponent<KanaButtonMousePointerHook>();
        hook.Bind(this, button);
    }

    internal void NotifyMousePointerDown(Button button)
    {
        if (button == null)
            return;

        activeMousePressedButton = button;
        lastMouseButtonInteractionTime[button] = Time.unscaledTime;

        // 同一ボタンを既に手がGrab中だった場合は手側を取消し、二重実行を防ぐ
        if (gestureState.IsActive &&
            gestureState.TargetButtonIndex >= 0 &&
            gestureState.TargetButtonIndex < registeredButtons.Count &&
            registeredButtons[gestureState.TargetButtonIndex].Button == button)
        {
            gestureState.CancelAll();
            RefreshAllButtonVisuals();
        }
    }

    internal void NotifyMousePointerUp(Button button)
    {
        if (button == null)
            return;

        lastMouseButtonInteractionTime[button] = Time.unscaledTime;
        if (activeMousePressedButton == button)
            activeMousePressedButton = null;
    }

    public void ClearBlockingPanels()
    {
        blockingPanels.Clear();
    }

    public void RegisterBlockingPanel(RectTransform panelRect)
    {
        if (panelRect != null && !blockingPanels.Contains(panelRect))
            blockingPanels.Add(panelRect);
    }

    /// <summary>
    /// 背後の KanaRingController へ登録される前面ブロッカーです。
    /// 評価UIボタンまたは表示中の評価パネル上のGrab、あるいは評価UI操作中の手のGrabを抑止します。
    /// </summary>
    private bool ShouldBlockBehindKeyboardGrab(KISHand hand, Vector3 worldPosition)
    {
        if (!isActiveAndEnabled || overlayRoot == null || !overlayRoot.gameObject.activeInHierarchy)
            return false;

        if (suppressButtonInput)
            return true;

        if (!ShouldIgnoreHand(hand) && gestureState.IsActive && gestureState.OwnerHandId == (int)hand)
            return true;

        Vector3 pointerWorld = ResolvePointerWorldPosition(hand, worldPosition);
        if (!TryWorldToOverlayLocal(pointerWorld, out Vector2 localPos))
            return false;

        // 1. アクティブ＆有効な評価ボタン上なら背後を抑止
        RebuildButtonAreas();
        int prevHover = GetHoverIndex(hand);
        if (KanaEvaluationButtonHitTester.ResolveButtonIndex(localPos, buttonAreaBuffer, prevHover, hitTestHysteresisMargin) >= 0)
            return true;

        // 2. 表示中の評価パネル（セットアップ・結果・課題バー）の矩形上なら背後の文字選択・回転を抑止
        RebuildBlockingPanelAreas();
        if (KanaEvaluationButtonHitTester.ContainsAnyArea(localPos, panelAreaBuffer, 2f))
            return true;

        return false;
    }

    private void HandleGrab(HandData data)
    {
        if (!isActiveAndEnabled || suppressButtonInput || overlayRoot == null || !overlayRoot.gameObject.activeInHierarchy)
            return;

        if (ShouldIgnoreHand(data.hand) || !data.isTracked)
            return;

        // 既に別ボタンを操作中なら二重開始しない
        if (gestureState.IsActive)
            return;

        Vector3 pointerWorld = ResolvePointerWorldPosition(data.hand, data.position);
        if (!TryWorldToOverlayLocal(pointerWorld, out Vector2 localPos))
            return;

        RebuildButtonAreas();
        int prevHover = GetHoverIndex(data.hand);
        int hitIndex = KanaEvaluationButtonHitTester.ResolveButtonIndex(localPos, buttonAreaBuffer, prevHover, hitTestHysteresisMargin);

        if (hitIndex < 0 &&
            lastStableHoverButtonMap.TryGetValue(data.hand, out int stableIdx) &&
            stableIdx >= 0 &&
            lastStableHoverTimeMap.TryGetValue(data.hand, out float stableTime) &&
            Time.unscaledTime - stableTime <= Math.Max(0f, grabHoverGraceSeconds) &&
            IsButtonActiveAndInteractable(stableIdx))
        {
            hitIndex = stableIdx;
        }

        if (hitIndex < 0)
            return;

        // マウスが同じボタンを押下中なら手による競合Grabを開始しない（二重実行防止）
        Button hitBtn = registeredButtons[hitIndex].Button;
        if (hitBtn != null && activeMousePressedButton == hitBtn)
            return;

        if (gestureState.TryBeginGrab((int)data.hand, hitIndex, data.isTracked, out _))
        {
            RefreshAllButtonVisuals();
        }
    }

    private void HandleRelease(HandData data)
    {
        if (!isActiveAndEnabled || ShouldIgnoreHand(data.hand))
            return;

        if (!gestureState.IsActive || gestureState.OwnerHandId != (int)data.hand)
            return;

        int targetIdx = gestureState.TargetButtonIndex;
        bool stillValid = IsButtonActiveAndInteractable(targetIdx);
        bool stillOnTarget = false;

        if (data.isTracked && stillValid && overlayRoot != null && overlayRoot.gameObject.activeInHierarchy)
        {
            Vector3 pointerWorld = ResolvePointerWorldPosition(data.hand, data.position);
            if (TryWorldToOverlayLocal(pointerWorld, out Vector2 localPos))
            {
                RebuildButtonAreas();
                int releaseHit = KanaEvaluationButtonHitTester.ResolveButtonIndex(
                    localPos,
                    buttonAreaBuffer,
                    targetIdx,
                    hitTestHysteresisMargin);
                stillOnTarget = (releaseHit == targetIdx);
            }
        }

        bool committed = gestureState.TryCommitRelease(
            (int)data.hand,
            data.isTracked,
            stillValid,
            stillOnTarget,
            out int committedIndex);

        RefreshAllButtonVisuals();

        if (committed && committedIndex >= 0 && committedIndex < registeredButtons.Count)
        {
            Button btn = registeredButtons[committedIndex].Button;
            bool recentlyClickedByMouse = btn != null &&
                (activeMousePressedButton == btn ||
                 (lastMouseButtonInteractionTime.TryGetValue(btn, out float mouseTime) &&
                  Time.unscaledTime - mouseTime <= SimultaneousHandMouseDebounceSec));

            if (btn != null && btn.gameObject.activeInHierarchy && btn.interactable && !recentlyClickedByMouse)
            {
                // UIInteractionLock を解除せず、評価ボタンのクリックのみ1回実行する
                btn.onClick.Invoke();
            }
        }
    }

    private void HandleHandStateUpdated(KISHandState handState)
    {
        if (!isActiveAndEnabled || ShouldIgnoreHand(handState.hand))
            return;

        if (!handState.isTracked)
        {
            handHoverButtonMap[handState.hand] = -1;
            lastStableHoverButtonMap[handState.hand] = -1;
            if (gestureState.IsActive && gestureState.OwnerHandId == (int)handState.hand)
            {
                gestureState.CancelIfOwner((int)handState.hand);
            }
            RefreshAllButtonVisuals();
            return;
        }

        if (overlayRoot == null || !overlayRoot.gameObject.activeInHierarchy)
            return;

        // Grab中に対象ボタンが非表示・無効化された場合は即座にキャンセル
        if (gestureState.IsActive && gestureState.OwnerHandId == (int)handState.hand)
        {
            if (!IsButtonActiveAndInteractable(gestureState.TargetButtonIndex))
            {
                gestureState.CancelAll();
                RefreshAllButtonVisuals();
            }
            return;
        }

        if (handState.isGrabbing)
        {
            SetHoverIndex(handState.hand, -1);
            return;
        }

        Vector3 pointerWorld = ResolvePointerWorldPosition(handState.hand, handState.position);
        if (!TryWorldToOverlayLocal(pointerWorld, out Vector2 localPos))
        {
            SetHoverIndex(handState.hand, -1);
            return;
        }

        RebuildButtonAreas();
        int prevHover = GetHoverIndex(handState.hand);
        int nextHover = KanaEvaluationButtonHitTester.ResolveButtonIndex(localPos, buttonAreaBuffer, prevHover, hitTestHysteresisMargin);
        SetHoverIndex(handState.hand, nextHover);
    }

    private bool ShouldIgnoreHand(KISHand hand)
    {
        return ignoreMouseHand && hand == KISHand.Mouse;
    }

    private int GetHoverIndex(KISHand hand)
    {
        return handHoverButtonMap.TryGetValue(hand, out int idx) ? idx : -1;
    }

    private void SetHoverIndex(KISHand hand, int nextIndex)
    {
        int prev = GetHoverIndex(hand);
        handHoverButtonMap[hand] = nextIndex;
        if (nextIndex >= 0)
        {
            lastStableHoverButtonMap[hand] = nextIndex;
            lastStableHoverTimeMap[hand] = Time.unscaledTime;
        }

        if (prev != nextIndex)
            RefreshAllButtonVisuals();
    }

    private bool IsButtonActiveAndInteractable(int index)
    {
        if (index < 0 || index >= registeredButtons.Count)
            return false;

        Button btn = registeredButtons[index].Button;
        return btn != null && btn.gameObject.activeInHierarchy && btn.interactable;
    }

    private void RebuildButtonAreas()
    {
        buttonAreaBuffer.Clear();
        if (overlayRoot == null)
            return;

        for (int i = 0; i < registeredButtons.Count; i++)
        {
            Button btn = registeredButtons[i].Button;
            bool active = btn != null && btn.gameObject.activeInHierarchy && btn.interactable;
            if (!active)
                continue;

            RectTransform rt = btn.GetComponent<RectTransform>();
            if (rt == null)
                continue;

            if (TryGetRectInOverlay(rt, out Vector2 center, out Vector2 halfSize))
            {
                buttonAreaBuffer.Add(new KanaEvaluationRectArea(i, center, halfSize, true));
            }
        }
    }

    private void RebuildBlockingPanelAreas()
    {
        panelAreaBuffer.Clear();
        if (overlayRoot == null)
            return;

        for (int i = 0; i < blockingPanels.Count; i++)
        {
            RectTransform rt = blockingPanels[i];
            if (rt == null || !rt.gameObject.activeInHierarchy)
                continue;

            if (TryGetRectInOverlay(rt, out Vector2 center, out Vector2 halfSize))
            {
                panelAreaBuffer.Add(new KanaEvaluationRectArea(i, center, halfSize, true));
            }
        }
    }

    private bool TryGetRectInOverlay(RectTransform source, out Vector2 center, out Vector2 halfSize)
    {
        center = Vector2.zero;
        halfSize = Vector2.zero;
        if (source == null || overlayRoot == null)
            return false;

        Vector3[] corners = new Vector3[4];
        source.GetWorldCorners(corners);

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;

        for (int i = 0; i < 4; i++)
        {
            Vector3 local = overlayRoot.InverseTransformPoint(corners[i]);
            if (local.x < minX) minX = local.x;
            if (local.y < minY) minY = local.y;
            if (local.x > maxX) maxX = local.x;
            if (local.y > maxY) maxY = local.y;
        }

        if (maxX <= minX || maxY <= minY)
            return false;

        center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        halfSize = new Vector2((maxX - minX) * 0.5f, (maxY - minY) * 0.5f);
        return true;
    }

    private bool TryWorldToOverlayLocal(Vector3 worldPosition, out Vector2 localPosition)
    {
        if (overlayRoot == null)
        {
            localPosition = Vector2.zero;
            return false;
        }

        if (keyboardPresenter != null &&
            keyboardPresenter.TryWorldToRectLocal(worldPosition, overlayRoot, out localPosition))
        {
            return true;
        }

        Vector3 inv = overlayRoot.InverseTransformPoint(worldPosition);
        localPosition = new Vector2(inv.x, inv.y);
        return true;
    }

    private void RefreshLiveCursorCache()
    {
        liveCursorCache.Clear();
        if (!useLiveCursorTransform)
            return;

        PalmVisualizer[] visualizers = FindObjectsOfType<PalmVisualizer>(false);
        for (int i = 0; i < visualizers.Length; i++)
        {
            PalmVisualizer vis = visualizers[i];
            if (vis == null || !vis.isActiveAndEnabled)
                continue;

            KISHand hand = vis.handType == PalmVisualizer.HandType.Right ? KISHand.Right : KISHand.Left;
            if (!liveCursorCache.ContainsKey(hand))
                liveCursorCache[hand] = vis.transform;
        }
    }

    private Vector3 ResolvePointerWorldPosition(KISHand hand, Vector3 fallbackWorldPosition)
    {
        if (!useLiveCursorTransform)
            return fallbackWorldPosition;

        if (liveCursorCache.TryGetValue(hand, out Transform cursorTr))
        {
            if (cursorTr != null && cursorTr.gameObject.activeInHierarchy)
                return cursorTr.position;

            liveCursorCache.Remove(hand);
        }

        return fallbackWorldPosition;
    }

    private void RefreshAllButtonVisuals()
    {
        for (int i = 0; i < registeredButtons.Count; i++)
        {
            ButtonVisualRecord rec = registeredButtons[i];
            if (rec.Button == null)
                continue;

            bool isPressed = gestureState.IsActive && gestureState.TargetButtonIndex == i;
            bool isHovered = false;
            if (!isPressed)
            {
                foreach (KeyValuePair<KISHand, int> pair in handHoverButtonMap)
                {
                    if (pair.Value == i)
                    {
                        isHovered = true;
                        break;
                    }
                }
            }

            if (rec.Image != null)
            {
                if (isPressed)
                    rec.Image.color = Color.Lerp(rec.BaseColor, Color.white, 0.35f);
                else if (isHovered)
                    rec.Image.color = Color.Lerp(rec.BaseColor, Color.white, 0.18f);
                else
                    rec.Image.color = rec.BaseColor;
            }

            if (isPressed)
                rec.Button.transform.localScale = rec.BaseScale * pressedScaleMultiplier;
            else if (isHovered)
                rec.Button.transform.localScale = rec.BaseScale * hoverScaleMultiplier;
            else
                rec.Button.transform.localScale = rec.BaseScale;
        }
    }

    private void CancelActiveGestureAndVisuals()
    {
        gestureState.CancelAll();
        activeMousePressedButton = null;
        handHoverButtonMap.Clear();
        lastStableHoverButtonMap.Clear();
        lastStableHoverTimeMap.Clear();
        RefreshAllButtonVisuals();
    }

    private void ResolveReferences()
    {
        if (kisAdapter == null)
            kisAdapter = FindObjectOfType<UnityUIOutputAdapter>();
        if (kisManager == null && kisAdapter != null)
            kisManager = kisAdapter.kisManager;
        if (kisManager == null)
            kisManager = FindObjectOfType<KISManager>();
        if (keyboardPresenter == null)
            keyboardPresenter = FindObjectOfType<KanaKeyboardPresenter>(true);
        if (ringController == null)
            ringController = FindObjectOfType<KanaRingController>(true);
    }

    private void Subscribe()
    {
        if (subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand += HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand += HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated += HandleHandStateUpdated;

        if (ringController != null)
            ringController.RegisterExternalGrabBlocker(ShouldBlockBehindKeyboardGrab);

        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed)
            return;

        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetectedWithHand -= HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand -= HandleRelease;
        }

        if (kisManager != null)
            kisManager.OnHandStateUpdated -= HandleHandStateUpdated;

        if (ringController != null)
            ringController.UnregisterExternalGrabBlocker(ShouldBlockBehindKeyboardGrab);

        subscribed = false;
    }
}

/// <summary>
/// 標準Unity EventSystem経由のマウス押下を KanaEvaluationKISInputAdapter へ通知し、
/// 手とマウスの同時操作による同一ボタンの二重実行を防ぎます（Phase 3.2）。
/// </summary>
public class KanaButtonMousePointerHook : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private KanaEvaluationKISInputAdapter ownerAdapter;
    private Button targetButton;

    public void Bind(KanaEvaluationKISInputAdapter adapter, Button button)
    {
        ownerAdapter = adapter;
        targetButton = button;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData != null && eventData.button == PointerEventData.InputButton.Left)
            ownerAdapter?.NotifyMousePointerDown(targetButton);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData != null && eventData.button == PointerEventData.InputButton.Left)
            ownerAdapter?.NotifyMousePointerUp(targetButton);
    }
}
