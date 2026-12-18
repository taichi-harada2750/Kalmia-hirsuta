using System;
using UnityEngine;

/// <summary>
/// かな文字盤の表示、Canvas座標への配置、通常UIの排他制御を管理します。
/// このコンポーネントは keyboardRoot の外側に置き、常に有効のままにしてください。
/// </summary>
public class KanaKeyboardPresenter : MonoBehaviour
{
    [Header("Keyboard")]
    [SerializeField] private GameObject keyboardRoot;
    [SerializeField] private RectTransform keyboardRect;

    [Header("Canvas Positioning")]
    [SerializeField] private Canvas targetCanvas;
    [Tooltip("手カーソルのワールド座標をスクリーン座標へ変換するカメラ。未指定時はCanvasのWorld Camera、次にCamera.mainを使います。")]
    [SerializeField] private Camera sourceCamera;
    [Tooltip("Canvasローカル座標での表示オフセット。右手の少し右下となる値をInspectorで調整します。")]
    [SerializeField] private Vector2 summonOffset = new Vector2(80f, -80f);

    private bool isShown;
    private bool ownsInteractionLock;
    private bool configurationWarningShown;

    public bool IsShown => isShown;
    public event Action OnKeyboardHidden;

    private void Awake()
    {
        ResolveReferences();

        if (keyboardRoot == gameObject)
        {
            Debug.LogWarning("[KanaKeyboardPresenter] keyboardRoot と Presenter 自身を同じGameObjectにしないでください。PresenterはkeyboardRootの外側に置く必要があります。", this);
            return;
        }

        SetKeyboardVisible(false);
        ReleaseInteractionLock();
    }

    private void Update()
    {
        // 外部のSetActive(false)でも、次フレームまでに必ず自分のロックを解放する。
        if (isShown && (keyboardRoot == null || !keyboardRoot.activeInHierarchy))
        {
            isShown = false;
            ReleaseInteractionLock();
            OnKeyboardHidden?.Invoke();
        }
    }

    private void OnDisable()
    {
        bool wasShown = isShown;
        isShown = false;
        ReleaseInteractionLock();

        if (keyboardRoot != null && keyboardRoot != gameObject)
            keyboardRoot.SetActive(false);

        if (wasShown)
            OnKeyboardHidden?.Invoke();
    }

    private void OnApplicationQuit()
    {
        ReleaseInteractionLock();
    }

    /// <summary>
    /// 指定された手カーソルのワールド座標を基準に文字盤を表示します。
    /// 配置できなかった場合は表示もロック取得もしません。
    /// </summary>
    public bool Show(Vector3 handPosition)
    {
        if (isShown)
            return false;

        ResolveReferences();
        if (keyboardRoot == null || keyboardRoot == gameObject ||
            !TrySetKeyboardPosition(handPosition))
        {
            WarnConfiguration();
            return false;
        }

        UIInteractionLock.Acquire(this);
        ownsInteractionLock = UIInteractionLock.IsOwnedBy(this);

        SetKeyboardVisible(true);
        if (!keyboardRoot.activeInHierarchy)
        {
            // 親Canvasが無効などで実際には表示できない場合、ロックを残さない。
            ReleaseInteractionLock();
            return false;
        }

        isShown = true;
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

    private void ResolveReferences()
    {
        if (keyboardRect == null && keyboardRoot != null)
            keyboardRect = keyboardRoot.GetComponent<RectTransform>();

        if (targetCanvas == null && keyboardRect != null)
            targetCanvas = keyboardRect.GetComponentInParent<Canvas>();
    }

    private bool TrySetKeyboardPosition(Vector3 handWorldPosition)
    {
        if (keyboardRect == null || targetCanvas == null)
            return false;

        RectTransform parentRect = keyboardRect.parent as RectTransform;
        if (parentRect == null)
            return false;

        Camera worldToScreenCamera = sourceCamera != null
            ? sourceCamera
            : targetCanvas.worldCamera != null ? targetCanvas.worldCamera : Camera.main;
        if (worldToScreenCamera == null)
            return false;

        Vector2 screenPosition = worldToScreenCamera.WorldToScreenPoint(handWorldPosition);
        Camera canvasEventCamera = targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : targetCanvas.worldCamera != null ? targetCanvas.worldCamera : worldToScreenCamera;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parentRect, screenPosition, canvasEventCamera, out Vector2 localPosition))
        {
            return false;
        }

        keyboardRect.anchoredPosition = localPosition + summonOffset;
        return true;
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
