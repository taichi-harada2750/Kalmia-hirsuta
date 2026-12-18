using System;
using TMPro;
using UnityEngine;
using KIS.Core;

/// <summary>
/// かな文字盤の表示、固定サイズでの入力欄回避配置（カメラ実表示範囲∩Canvas）、
/// 対象TextInputControllerの受け渡し、通常UIの排他制御を管理します。
/// このコンポーネントは keyboardRoot の外側に置き、常に有効のままにしてください。
/// </summary>
public class KanaKeyboardPresenter : MonoBehaviour
{
    [Header("Keyboard")]
    [SerializeField] private GameObject keyboardRoot;
    [SerializeField] private RectTransform keyboardRect;
    [SerializeField] private KanaRingLayout ringLayout;
    [SerializeField] private KanaRingController ringController;

    [Header("Canvas & Camera Positioning")]
    [SerializeField] private Canvas targetCanvas;
    [Tooltip("カメラ実表示領域と手カーソル座標の変換に使うカメラ。未指定時はCanvas.worldCamera、次にCamera.mainを使います。")]
    [SerializeField] private Camera sourceCamera;
    [Tooltip("FixedBelowInputField: 入力欄の下（空きがない場合は上/左右）に固定配置。NearHandPosition: 手位置基準配置。")]
    [SerializeField] private KanaSummonPlacementMode placementMode = KanaSummonPlacementMode.FixedBelowInputField;
    [Tooltip("入力欄と文字盤の間に確保する余白（Canvasローカル単位）。")]
    [SerializeField] private float inputFieldGap = 14f;
    [Tooltip("NearHandPositionモード時のCanvasローカル座標オフセット。")]
    [SerializeField] private Vector2 summonOffset = new Vector2(0f, -40f);
    [Tooltip("カメラ実表示領域およびCanvas境界からの余白（Canvasローカル単位）。")]
    [SerializeField] private float boundsMargin = 12f;

    [Header("Fixed Size Policy (Phase 2.7)")]
    [Tooltip("既定OFF（固定サイズモード）。ONにした場合のみ領域不足時に自動縮小します。")]
    [SerializeField] private bool allowAutoScale = false;
    [Tooltip("allowAutoScale=true時の最小縮小率。固定サイズモードでは使用しません。")]
    [SerializeField] private float minAutoScale = 0.65f;

    private bool isShown;
    private bool ownsInteractionLock;
    private bool configurationWarningShown;
    private Vector3 initialKeyboardScale = Vector3.one;
    private bool capturedInitialScale;
    private KISHand? lastSummonHand;
    private TMP_InputField activeInputField;

    public bool IsShown => isShown;
    public bool AllowAutoScale => allowAutoScale;
    public RectTransform KeyboardRect => keyboardRect;
    public KISHand? LastSummonHand => lastSummonHand;
    public TMP_InputField ActiveInputField => activeInputField;
    public event Action OnKeyboardShown;
    public event Action<KISHand> OnKeyboardShownWithHand;
    public event Action OnKeyboardHidden;

    private void Awake()
    {
        ResolveReferences();

        if (keyboardRoot == gameObject)
        {
            Debug.LogWarning("[KanaKeyboardPresenter] keyboardRoot と Presenter 自身を同じGameObjectにしないでください。PresenterはkeyboardRootの外側に置く必要があります。", this);
            return;
        }

        CaptureInitialScaleIfNeeded();
        SetKeyboardVisible(false);
        ReleaseInteractionLock();
    }

    private void Update()
    {
        if (isShown && (keyboardRoot == null || !keyboardRoot.activeInHierarchy))
        {
            isShown = false;
            lastSummonHand = null;
            activeInputField = null;
            ReleaseInteractionLock();
            OnKeyboardHidden?.Invoke();
        }
    }

    private void OnDisable()
    {
        ForceHideAndRelease();
    }

    private void OnDestroy()
    {
        ForceHideAndRelease();
    }

    private void OnApplicationQuit()
    {
        ReleaseInteractionLock();
    }

    public bool Show(Vector3 handPosition)
    {
        return Show(handPosition, null, null, null);
    }

    public bool Show(Vector3 handPosition, TextInputController targetTextInputController)
    {
        return Show(handPosition, targetTextInputController, null, targetTextInputController != null ? targetTextInputController.InputField : null);
    }

    /// <summary>
    /// 召喚を成立させた手と対象入力欄を受け取り、固定サイズ（既定）で入力欄を覆わず
    /// カメラ実表示領域内に収まる位置へ文字盤を表示します。召喚後は手の位置に追従しません。
    /// </summary>
    public bool Show(
        Vector3 handPosition,
        TextInputController targetTextInputController,
        KISHand? summonHand,
        TMP_InputField sourceInputField = null)
    {
        if (isShown)
            return false;

        ResolveReferences();
        CaptureInitialScaleIfNeeded();

        if (keyboardRoot == null || keyboardRoot == gameObject)
        {
            WarnConfiguration();
            return false;
        }

        if (ringController != null && targetTextInputController != null)
            ringController.SetTargetTextInputController(targetTextInputController);

        TMP_InputField effectiveInputField = sourceInputField != null
            ? sourceInputField
            : targetTextInputController != null ? targetTextInputController.InputField : null;

        activeInputField = effectiveInputField;

        if (!TrySetKeyboardPositionAndFit(handPosition, effectiveInputField))
        {
            WarnConfiguration();
            return false;
        }

        UIInteractionLock.Acquire(this);
        ownsInteractionLock = UIInteractionLock.IsOwnedBy(this);

        lastSummonHand = summonHand;
        SetKeyboardVisible(true);
        if (!keyboardRoot.activeInHierarchy)
        {
            lastSummonHand = null;
            activeInputField = null;
            ReleaseInteractionLock();
            return false;
        }

        isShown = true;
        OnKeyboardShown?.Invoke();
        if (summonHand.HasValue)
            OnKeyboardShownWithHand?.Invoke(summonHand.Value);
        return true;
    }

    public void Hide()
    {
        bool wasShown = isShown;
        isShown = false;
        lastSummonHand = null;
        activeInputField = null;
        RestoreInitialScale();
        ReleaseInteractionLock();
        SetKeyboardVisible(false);

        if (wasShown)
            OnKeyboardHidden?.Invoke();
    }

    /// <summary>
    /// ワールド座標を指定RectTransformのローカル2D座標へ変換します。
    /// </summary>
    public bool TryWorldToRectLocal(Vector3 worldPosition, RectTransform targetRect, out Vector2 localPosition)
    {
        ResolveReferences();
        if (targetRect == null)
        {
            localPosition = Vector2.zero;
            return false;
        }

        if (targetCanvas == null || targetCanvas.renderMode == RenderMode.WorldSpace)
        {
            Vector3 inv = targetRect.InverseTransformPoint(worldPosition);
            localPosition = new Vector2(inv.x, inv.y);
            return true;
        }

        Camera worldToScreenCamera = GetEffectiveCamera();
        if (worldToScreenCamera == null)
        {
            localPosition = Vector2.zero;
            return false;
        }

        Vector2 screenPosition = worldToScreenCamera.WorldToScreenPoint(worldPosition);
        Camera canvasEventCamera = targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : targetCanvas.worldCamera != null ? targetCanvas.worldCamera : worldToScreenCamera;

        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            targetRect, screenPosition, canvasEventCamera, out localPosition);
    }

    public bool TryWorldToKeyboardLocal(Vector3 worldPosition, out Vector2 localPosition)
    {
        ResolveReferences();
        return TryWorldToRectLocal(worldPosition, keyboardRect, out localPosition);
    }

    /// <summary>
    /// カメラ実表示領域とCanvas領域の共通範囲を、指定RectTransformのローカル空間Rectとして返します。
    /// </summary>
    public bool TryGetVisibleBoundsInRect(RectTransform targetRect, out Rect visibleBounds)
    {
        ResolveReferences();
        visibleBounds = default;
        if (targetRect == null)
            return false;

        Rect canvasBoundsInTarget = GetCanvasBoundsInTarget(targetRect);
        if (TryGetCameraVisibleBoundsInTarget(targetRect, out Rect cameraBoundsInTarget))
        {
            visibleBounds = KanaRingLayoutMath.IntersectRects(
                canvasBoundsInTarget, cameraBoundsInTarget, cameraBoundsInTarget);
            return true;
        }

        visibleBounds = canvasBoundsInTarget;
        return true;
    }

    /// <summary>
    /// 召喚元の入力欄矩形を指定RectTransformのローカル座標として取得します（サブリング展開時の重複回避用）。
    /// </summary>
    public bool TryGetActiveInputFieldBoundsInRect(RectTransform targetRect, out Rect bounds)
    {
        bounds = default;
        if (activeInputField == null || targetRect == null)
            return false;

        RectTransform inputRt = activeInputField.GetComponent<RectTransform>();
        return inputRt != null && TryGetRectBoundsInTarget(inputRt, targetRect, out bounds);
    }

    private void ForceHideAndRelease()
    {
        bool wasShown = isShown;
        isShown = false;
        lastSummonHand = null;
        activeInputField = null;
        RestoreInitialScale();
        ReleaseInteractionLock();

        if (keyboardRoot != null && keyboardRoot != gameObject)
            keyboardRoot.SetActive(false);

        if (wasShown)
            OnKeyboardHidden?.Invoke();
    }

    private void ResolveReferences()
    {
        if (keyboardRect == null && keyboardRoot != null)
            keyboardRect = keyboardRoot.GetComponent<RectTransform>();

        if (targetCanvas == null && keyboardRect != null)
            targetCanvas = keyboardRect.GetComponentInParent<Canvas>();

        if (ringLayout == null && keyboardRoot != null)
            ringLayout = keyboardRoot.GetComponentInChildren<KanaRingLayout>(true);

        if (ringController == null && keyboardRoot != null)
            ringController = keyboardRoot.GetComponentInChildren<KanaRingController>(true);
    }

    private void CaptureInitialScaleIfNeeded()
    {
        if (capturedInitialScale || keyboardRect == null)
            return;

        initialKeyboardScale = keyboardRect.localScale;
        if (initialKeyboardScale == Vector3.zero)
            initialKeyboardScale = Vector3.one;
        capturedInitialScale = true;
    }

    private void RestoreInitialScale()
    {
        if (capturedInitialScale && keyboardRect != null)
            keyboardRect.localScale = initialKeyboardScale;
    }

    private bool TrySetKeyboardPositionAndFit(Vector3 handWorldPosition, TMP_InputField inputField)
    {
        if (keyboardRect == null || targetCanvas == null)
            return false;

        RectTransform parentRect = keyboardRect.parent as RectTransform;
        if (parentRect == null)
            return false;

        if (!TryGetVisibleBoundsInRect(parentRect, out Rect visibleBounds))
            return false;

        // 毎回初期スケールへ戻し、過去の自動縮小率が持ち越されないようにする
        keyboardRect.localScale = initialKeyboardScale;

        // サブリング非表示時のメインリング（回転最大外接円）＋編集キーのみで必要領域を算出
        Vector2 localMin;
        Vector2 localMax;
        if (ringLayout != null)
        {
            ringLayout.GetMainLayoutLocalBounds(out localMin, out localMax);
        }
        else
        {
            localMin = new Vector2(-115f, -115f);
            localMax = new Vector2(215f, 115f);
        }

        float baseScaleX = Mathf.Max(0.01f, Mathf.Abs(initialKeyboardScale.x));
        float baseScaleY = Mathf.Max(0.01f, Mathf.Abs(initialKeyboardScale.y));
        Vector2 scaledLocalMin = new Vector2(localMin.x * baseScaleX, localMin.y * baseScaleY);
        Vector2 scaledLocalMax = new Vector2(localMax.x * baseScaleX, localMax.y * baseScaleY);

        Vector2 fittedCenter;
        float fittedScale = 1f;

        RectTransform inputFieldRectTransform = inputField != null ? inputField.GetComponent<RectTransform>() : null;
        if (placementMode == KanaSummonPlacementMode.FixedBelowInputField &&
            inputFieldRectTransform != null &&
            TryGetRectBoundsInTarget(inputFieldRectTransform, parentRect, out Rect inputBoundsInParent))
        {
            if (!allowAutoScale)
            {
                bool fits = KanaRingLayoutMath.CalculateFixedSizePlacementAroundInputField(
                    visibleBounds,
                    inputBoundsInParent,
                    scaledLocalMin,
                    scaledLocalMax,
                    boundsMargin,
                    inputFieldGap,
                    out fittedCenter,
                    out float shortfallW,
                    out float shortfallH);

                if (!fits)
                {
                    Vector2 neededSize = scaledLocalMax - scaledLocalMin;
                    Debug.LogWarning(
                        $"[KanaKeyboardPresenter] 固定サイズ（scale=1.0）の文字盤（必要サイズ: {neededSize.x:F1}x{neededSize.y:F1}）が、" +
                        $"可視領域（{visibleBounds.width:F1}x{visibleBounds.height:F1}）内で入力欄を避けて収まりません" +
                        $"（不足: W={shortfallW:F1}, H={shortfallH:F1}）。自動縮小は行いません。入力欄を上部に配置するか、Tools > Kalmia > TextInput > Migrate Kana Keyboard To Phase 2.7 を実行してください。",
                        this);
                }
            }
            else
            {
                KanaRingLayoutMath.CalculatePlacementAroundInputField(
                    visibleBounds,
                    inputBoundsInParent,
                    scaledLocalMin,
                    scaledLocalMax,
                    boundsMargin,
                    inputFieldGap,
                    minAutoScale,
                    out fittedCenter,
                    out fittedScale);
            }
        }
        else
        {
            if (!TryWorldToRectLocal(handWorldPosition, parentRect, out Vector2 handLocal))
                return false;

            float effectiveMinScale = allowAutoScale ? minAutoScale : 1f;
            KanaRingLayoutMath.FitBoundsInParent(
                visibleBounds,
                handLocal + summonOffset,
                scaledLocalMin,
                scaledLocalMax,
                boundsMargin,
                effectiveMinScale,
                out fittedCenter,
                out fittedScale);

            if (!allowAutoScale)
                fittedScale = 1f;
        }

        keyboardRect.localScale = initialKeyboardScale * fittedScale;
        keyboardRect.anchoredPosition = fittedCenter;
        return true;
    }

    private Rect GetCanvasBoundsInTarget(RectTransform targetRect)
    {
        if (targetCanvas != null)
        {
            RectTransform canvasRect = targetCanvas.transform as RectTransform;
            if (canvasRect != null && TryGetRectBoundsInTarget(canvasRect, targetRect, out Rect rect))
                return rect;
        }

        return targetRect.rect;
    }

    private bool TryGetCameraVisibleBoundsInTarget(RectTransform targetRect, out Rect bounds)
    {
        bounds = default;
        Camera cam = GetEffectiveCamera();
        if (cam == null || targetRect == null)
            return false;

        Plane targetPlane = new Plane(targetRect.forward, targetRect.position);
        Vector2[] viewCorners =
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        int validHits = 0;

        for (int i = 0; i < viewCorners.Length; i++)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(viewCorners[i].x, viewCorners[i].y, 0f));
            if (targetPlane.Raycast(ray, out float enter))
            {
                Vector3 worldHit = ray.GetPoint(enter);
                Vector3 localHit = targetRect.InverseTransformPoint(worldHit);
                minX = Mathf.Min(minX, localHit.x);
                minY = Mathf.Min(minY, localHit.y);
                maxX = Mathf.Max(maxX, localHit.x);
                maxY = Mathf.Max(maxY, localHit.y);
                validHits++;
            }
        }

        if (validHits < 4 || maxX <= minX || maxY <= minY)
            return false;

        bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
        return true;
    }

    private static bool TryGetRectBoundsInTarget(RectTransform source, RectTransform target, out Rect bounds)
    {
        bounds = default;
        if (source == null || target == null)
            return false;

        Vector3[] corners = new Vector3[4];
        source.GetWorldCorners(corners);

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;

        for (int i = 0; i < 4; i++)
        {
            Vector3 local = target.InverseTransformPoint(corners[i]);
            minX = Mathf.Min(minX, local.x);
            minY = Mathf.Min(minY, local.y);
            maxX = Mathf.Max(maxX, local.x);
            maxY = Mathf.Max(maxY, local.y);
        }

        bounds = Rect.MinMaxRect(minX, minY, maxX, maxY);
        return true;
    }

    private Camera GetEffectiveCamera()
    {
        if (sourceCamera != null)
            return sourceCamera;
        if (targetCanvas != null && targetCanvas.worldCamera != null)
            return targetCanvas.worldCamera;
        return Camera.main;
    }

    private void SetKeyboardVisible(bool visible)
    {
        if (keyboardRoot != null && keyboardRoot != gameObject)
            keyboardRoot.SetActive(visible);
    }

    private void ReleaseInteractionLock()
    {
        if (!ownsInteractionLock && !UIInteractionLock.IsOwnedBy(this))
            return;

        UIInteractionLock.Release(this);
        ownsInteractionLock = false;
    }

    private void WarnConfiguration()
    {
        if (configurationWarningShown)
            return;

        configurationWarningShown = true;
        Debug.LogWarning("[KanaKeyboardPresenter] keyboardRoot、RectTransform、Canvas、またはカメラの参照が不足しています。", this);
    }
}
