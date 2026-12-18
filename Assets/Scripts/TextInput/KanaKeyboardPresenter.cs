using System;
using UnityEngine;

/// <summary>
/// かな文字盤の表示、Canvas座標への配置（画面端クランプ・自動縮小）、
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

    [Header("Canvas Positioning")]
    [SerializeField] private Canvas targetCanvas;
    [Tooltip("手カーソルのワールド座標をスクリーン座標へ変換するカメラ。未指定時はCanvasのWorld Camera、次にCamera.mainを使います。")]
    [SerializeField] private Camera sourceCamera;
    [Tooltip("Canvasローカル座標での表示オフセット。")]
    [SerializeField] private Vector2 summonOffset = new Vector2(0f, -40f);
    [Tooltip("親RectTransform境界からの余白（Canvasローカル単位）。")]
    [SerializeField] private float boundsMargin = 12f;
    [Tooltip("文字盤全体が親RectTransformに収まらない場合の最小縮小率。")]
    [SerializeField] private float minAutoScale = 0.55f;

    private bool isShown;
    private bool ownsInteractionLock;
    private bool configurationWarningShown;
    private Vector3 initialKeyboardScale = Vector3.one;
    private bool capturedInitialScale;

    public bool IsShown => isShown;
    public RectTransform KeyboardRect => keyboardRect;
    public event Action OnKeyboardShown;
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
        // 外部のSetActive(false)や親の非表示でも、次フレームまでに必ず自分のロックを解放する。
        if (isShown && (keyboardRoot == null || !keyboardRoot.activeInHierarchy))
        {
            isShown = false;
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

    /// <summary>
    /// 既存呼び出し互換のオーバーロード。
    /// </summary>
    public bool Show(Vector3 handPosition)
    {
        return Show(handPosition, null);
    }

    /// <summary>
    /// 指定された手カーソルのワールド座標を基準に文字盤を表示し、対象TextInputControllerを紐付けます。
    /// 召喚後は手の位置に追従しません。
    /// </summary>
    public bool Show(Vector3 handPosition, TextInputController targetTextInputController)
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

        if (!TrySetKeyboardPositionAndFit(handPosition))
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
        OnKeyboardShown?.Invoke();
        return true;
    }

    /// <summary>
    /// Closeボタンや外部の終了処理から呼び出す、冪等な終了処理です。
    /// </summary>
    public void Hide()
    {
        bool wasShown = isShown;
        isShown = false;
        ReleaseInteractionLock();
        SetKeyboardVisible(false);

        if (wasShown)
            OnKeyboardHidden?.Invoke();
    }

    /// <summary>
    /// ワールド座標を keyboardRect のローカル2D座標へ変換します。
    /// 表示候補の座標系とフリック判定の座標系を一致させるために使用します。
    /// </summary>
    public bool TryWorldToKeyboardLocal(Vector3 worldPosition, out Vector2 localPosition)
    {
        ResolveReferences();
        if (keyboardRect == null)
        {
            localPosition = Vector2.zero;
            return false;
        }

        if (targetCanvas != null && TryWorldToRectLocal(worldPosition, keyboardRect, out localPosition))
            return true;

        Vector3 inv = keyboardRect.InverseTransformPoint(worldPosition);
        localPosition = new Vector2(inv.x, inv.y);
        return true;
    }

    private void ForceHideAndRelease()
    {
        bool wasShown = isShown;
        isShown = false;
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

    private bool TrySetKeyboardPositionAndFit(Vector3 handWorldPosition)
    {
        if (keyboardRect == null || targetCanvas == null)
            return false;

        RectTransform parentRect = keyboardRect.parent as RectTransform;
        if (parentRect == null)
            return false;

        if (!TryWorldToRectLocal(handWorldPosition, parentRect, out Vector2 localPosition))
            return false;

        Vector2 desiredPos = localPosition + summonOffset;

        // 親RectTransformの境界に文字盤全体（リング＋サブリング＋編集ボタン）を収める
        Rect clampBounds = GetEffectiveClampBounds(parentRect);
        Vector2 localMin;
        Vector2 localMax;

        if (ringLayout != null)
        {
            bool subAtCenter = ringController == null || ringController.SubRingAtCenter;
            ringLayout.GetKeyboardLocalBounds(subAtCenter, out localMin, out localMax);
        }
        else
        {
            localMin = new Vector2(-150f, -150f);
            localMax = new Vector2(220f, 150f);
        }

        KanaRingLayoutMath.FitBoundsInParent(
            clampBounds,
            desiredPos,
            localMin,
            localMax,
            boundsMargin,
            minAutoScale,
            out Vector2 fittedCenter,
            out float fittedScale);

        keyboardRect.localScale = initialKeyboardScale * fittedScale;
        keyboardRect.anchoredPosition = fittedCenter;
        return true;
    }

    private Rect GetEffectiveClampBounds(RectTransform parentRect)
    {
        // 親RectTransformのサイズが極小（100x100のダミー親など）の場合はCanvasのRectを使用する
        Rect rect = parentRect.rect;
        if (targetCanvas != null)
        {
            RectTransform canvasRect = targetCanvas.transform as RectTransform;
            if (canvasRect != null && (rect.width < 200f || rect.height < 200f))
            {
                // parentRectのローカル空間におけるCanvasの矩形に変換
                Vector3[] corners = new Vector3[4];
                canvasRect.GetWorldCorners(corners);
                Vector3 bl = parentRect.InverseTransformPoint(corners[0]);
                Vector3 tr = parentRect.InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(
                    Mathf.Min(bl.x, tr.x),
                    Mathf.Min(bl.y, tr.y),
                    Mathf.Max(bl.x, tr.x),
                    Mathf.Max(bl.y, tr.y));
            }
        }

        return rect;
    }

    private bool TryWorldToRectLocal(Vector3 worldPosition, RectTransform targetRect, out Vector2 localPosition)
    {
        if (targetCanvas == null || targetRect == null)
        {
            localPosition = Vector2.zero;
            return false;
        }

        if (targetCanvas.renderMode == RenderMode.WorldSpace)
        {
            Vector3 inv = targetRect.InverseTransformPoint(worldPosition);
            localPosition = new Vector2(inv.x, inv.y);
            return true;
        }

        Camera worldToScreenCamera = sourceCamera != null
            ? sourceCamera
            : targetCanvas.worldCamera != null ? targetCanvas.worldCamera : Camera.main;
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
        Debug.LogWarning("[KanaKeyboardPresenter] keyboardRoot、RectTransform、Canvas、または手カーソル変換用Cameraの参照が不足しています。", this);
    }
}
