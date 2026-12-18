using System;
using TMPro;
using UnityEngine;
using KIS.Core;

/// <summary>
/// かな文字盤の表示、カメラ実表示範囲を考慮した入力欄回避配置、
/// セッション操作手と対象TextInputControllerの受け渡し、通常UIの排他制御を管理します。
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
    [Tooltip("文字盤全体が収まらない場合の最小縮小率。")]
    [SerializeField] private float minAutoScale = 0.65f;

    private bool isShown;
    private bool ownsInteractionLock;
    private bool configurationWarningShown;
    private Vector3 initialKeyboardScale = Vector3.one;
    private bool capturedInitialScale;
    private KISHand? lastSummonHand;

    public bool IsShown => isShown;
    public RectTransform KeyboardRect => keyboardRect;
    public KISHand? LastSummonHand => lastSummonHand;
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
    /// 召喚を成立させた手と対象入力欄を受け取り、入力欄を覆わずカメラ実表示領域内に収まる位置へ文字盤を表示します。
    /// 召喚後は手の位置に追従しません。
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

        if (ringController != null)
        {
            if (targetTextInputController != null)
                ringController.SetTargetTextInputController(targetTextInputController);
            if (summonHand.HasValue)
                ringController.SetActiveSessionHand(summonHand.Value);
        }

        TMP_InputField effectiveInputField = sourceInputField != null
            ? sourceInputField
            : targetTextInputController != null ? targetTextInputController.InputField : null;

        if (!TrySetKeyboardPositionAndFit(handPosition, effectiveInputField))
        {
            WarnConfiguration();
            return false;
        }

        UIInteractionLock.Acquire(this);
        ownsInteractionLock = UIInteractionLock.IsOwnedBy(this);

        SetKeyboardVisible(true);
        if (!keyboardRoot.activeInHierarchy)
        {
            ReleaseInteractionLock();
            return false;
        }

        isShown = true;
        lastSummonHand = summonHand;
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
        ReleaseInteractionLock();
        SetKeyboardVisible(false);

        if (wasShown)
            OnKeyboardHidden?.Invoke();
    }

    /// <summary>
    /// ワールド座標を指定RectTransformのローカル2D座標へ変換します。
    /// 文字盤の縮小・位置・Canvas種別をすべて含んだ正確な逆変換を行います。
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
    /// サブリング展開時の画面内クランプにも共通利用します。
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

    private void ForceHideAndRelease()
    {
        bool wasShown = isShown;
        isShown = false;
        lastSummonHand = null;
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

    private bool TrySetKeyboardPositionAndFit(Vector3 handWorldPosition, TMP_InputField inputField)
    {
        if (keyboardRect == null || targetCanvas == null)
            return false;

        RectTransform parentRect = keyboardRect.parent as RectTransform;
        if (parentRect == null)
            return false;

        if (!TryGetVisibleBoundsInRect(parentRect, out Rect visibleBounds))
            return false;

        Vector2 localMin;
        Vector2 localMax;
        if (ringLayout != null)
        {
            ringLayout.GetKeyboardLocalBounds(subRingAtCenter: false, out localMin, out localMax);
        }
        else
        {
            localMin = new Vector2(-130f, -130f);
            localMax = new Vector2(220f, 130f);
        }

        // 初期スケールが1以外の場合も二重縮小しないよう、ローカル外接矩形へ反映して判定する
        float baseScaleX = Mathf.Max(0.01f, Mathf.Abs(initialKeyboardScale.x));
        float baseScaleY = Mathf.Max(0.01f, Mathf.Abs(initialKeyboardScale.y));
        Vector2 scaledLocalMin = new Vector2(localMin.x * baseScaleX, localMin.y * baseScaleY);
        Vector2 scaledLocalMax = new Vector2(localMax.x * baseScaleX, localMax.y * baseScaleY);

        Vector2 fittedCenter;
        float fittedScale;

        RectTransform inputFieldRectTransform = inputField != null ? inputField.GetComponent<RectTransform>() : null;
        if (placementMode == KanaSummonPlacementMode.FixedBelowInputField &&
            inputFieldRectTransform != null &&
            TryGetRectBoundsInTarget(inputFieldRectTransform, parentRect, out Rect inputBoundsInParent))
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
        else
        {
            if (!TryWorldToRectLocal(handWorldPosition, parentRect, out Vector2 handLocal))
                return false;

            KanaRingLayoutMath.FitBoundsInParent(
                visibleBounds,
                handLocal + summonOffset,
                scaledLocalMin,
                scaledLocalMax,
                boundsMargin,
                minAutoScale,
                out fittedCenter,
                out fittedScale);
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
