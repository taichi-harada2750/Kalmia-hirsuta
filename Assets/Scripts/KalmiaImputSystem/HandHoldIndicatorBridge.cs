using UnityEngine;
using KIS.Core;
using KIS.Output;

public class HandHoldIndicatorBridge : MonoBehaviour
{
    [Header("KIS")]
    [SerializeField] private KISManager kisManager;
    [SerializeField] private UnityUIOutputAdapter outputAdapter;
    [SerializeField] private KISHand hand = KISHand.Right;
    [SerializeField] private HandIndicatorManager indicatorManager;

    [Header("Indicator")]
    [SerializeField] private HandHoldIndicator indicator;

    [Header("Follow")]
    [Tooltip("既存の手ポインタ。未指定の場合はKISのPointerManager座標を使用します。")]
    [SerializeField] private Transform handPointer;
    [Tooltip("HandPointerから下方向へずらす表示オフセット。UIではCanvas親のローカル座標です。")]
    [SerializeField] private Vector3 positionOffset = new Vector3(0f, -40f, 0f);
    [SerializeField] private bool useHandSpecificOffsets;
    [SerializeField] private Vector3 leftPositionOffset = new Vector3(0f, -40f, 0f);
    [SerializeField] private Vector3 rightPositionOffset = new Vector3(0f, -40f, 0f);
    [SerializeField] private RectTransform indicatorRect;
    [SerializeField] private Canvas targetCanvas;

    private bool subscribed;
    private bool grabActive;
    private bool holdNotified;
    private bool hasState;
    private bool suppressUntilNextGrab;
    private Vector3 lastKisPosition;

    private void OnEnable()
    {
        if (subscribed)
            return;

        ResolveReferences();

        if (kisManager != null)
        {
            kisManager.OnHandStateUpdated += HandleHandStateUpdated;
        }

        if (outputAdapter != null)
        {
            outputAdapter.OnGrabDetectedWithHand += HandleGrab;
            outputAdapter.OnHoldDetectedWithHand += HandleHold;
            outputAdapter.OnReleaseDetectedWithHand += HandleRelease;
        }

        if (indicatorManager != null)
            indicatorManager.OnConfigurationChanged += HandleIndicatorConfigurationChanged;

        subscribed = true;
        ResetIndicator();
    }

    private void OnDisable()
    {
        if (!subscribed)
            return;

        if (kisManager != null)
        {
            kisManager.OnHandStateUpdated -= HandleHandStateUpdated;
        }

        if (outputAdapter != null)
        {
            outputAdapter.OnGrabDetectedWithHand -= HandleGrab;
            outputAdapter.OnHoldDetectedWithHand -= HandleHold;
            outputAdapter.OnReleaseDetectedWithHand -= HandleRelease;
        }

        if (indicatorManager != null)
            indicatorManager.OnConfigurationChanged -= HandleIndicatorConfigurationChanged;

        subscribed = false;
        ResetIndicator();
    }

    private void LateUpdate()
    {
        // KISの状態を表示するだけで、ここでは経過時間を計測しない。
        // HandPointerが非表示でもTransformの座標は追従対象として利用する。
        if (hasState && grabActive && !suppressUntilNextGrab && CanDisplay())
        {
            if (!TryGetFollowPosition(out Vector3 followPosition) ||
                !ApplyPosition(followPosition))
            {
                suppressUntilNextGrab = true;
                ResetIndicator();
            }
        }
    }

    private void HandleGrab(HandData data)
    {
        if (data.hand != hand)
            return;

        suppressUntilNextGrab = false;
        grabActive = true;
        holdNotified = false;
        hasState = true;
        lastKisPosition = data.position;
        if (!CanDisplay() || !TryGetFollowPosition(out Vector3 followPosition) ||
            !ApplyPosition(followPosition))
        {
            suppressUntilNextGrab = true;
            ResetIndicator();
        }
    }

    private void HandleHold(HandData data)
    {
        if (data.hand != hand || holdNotified)
            return;

        grabActive = true;
        holdNotified = true;
        hasState = true;
        lastKisPosition = data.position;
        if (CanDisplay() && TryGetFollowPosition(out Vector3 followPosition) &&
            ApplyPosition(followPosition))
        {
            indicator?.OnHold();
        }
        else
        {
            suppressUntilNextGrab = true;
            ResetIndicator();
        }
    }

    private void HandleRelease(HandData data)
    {
        if (data.hand != hand)
            return;

        ResetIndicator();
    }

    private void HandleHandStateUpdated(KISHandState state)
    {
        if (state.hand != hand)
            return;

        hasState = true;
        lastKisPosition = state.position;

        if (!state.isTracked || !state.isGrabbing)
        {
            // Releaseイベントが無効化中に発生した場合や、追跡が途切れた場合も
            // staleな表示を残さない。
            if (grabActive || holdNotified)
            {
                ResetIndicator();
            }
            suppressUntilNextGrab = false;
            return;
        }

        if (!CanDisplay() || !TryGetFollowPosition(out Vector3 followPosition) ||
            !ApplyPosition(followPosition))
        {
            suppressUntilNextGrab = true;
            ResetIndicator();
            return;
        }

        if (suppressUntilNextGrab)
            return;

        if (!grabActive)
        {
            // Bridgeの再有効化がGrabイベントの後でも、KISの現在状態から復帰する。
            grabActive = true;
            holdNotified = false;
        }

        if (state.isHolding)
        {
            if (!holdNotified)
            {
                holdNotified = true;
                indicator?.OnHold();
            }
        }
        else if (!holdNotified)
        {
            indicator?.SetProgress(state.holdProgress, state.grabElapsed);
        }
    }

    private void ResolveReferences()
    {
        if (indicator == null)
            indicator = GetComponent<HandHoldIndicator>();

        if (outputAdapter == null)
            outputAdapter = FindObjectOfType<UnityUIOutputAdapter>();

        if (kisManager == null && outputAdapter != null)
            kisManager = outputAdapter.kisManager;

        if (kisManager == null)
            kisManager = FindObjectOfType<KISManager>();

        if (indicatorManager == null)
            indicatorManager = FindObjectOfType<HandIndicatorManager>();

        if (indicatorRect == null && indicator != null)
            indicatorRect = indicator.GetComponent<RectTransform>();

        if (targetCanvas == null && indicatorRect != null)
            targetCanvas = indicatorRect.GetComponentInParent<Canvas>();
    }

    private void HandleIndicatorConfigurationChanged()
    {
        suppressUntilNextGrab = true;
        ResetIndicator();
    }

    private bool CanDisplay()
    {
        return indicatorManager == null || indicatorManager.CanShow;
    }

    private void ResetIndicator()
    {
        grabActive = false;
        holdNotified = false;
        hasState = false;
        indicator?.OnRelease();
    }

    private bool TryGetFollowPosition(out Vector3 followPosition)
    {
        if (indicatorManager != null)
        {
            Transform cursor = indicatorManager.GetCursorTarget(hand);
            if (cursor == null || !cursor.gameObject.activeInHierarchy)
            {
                followPosition = Vector3.zero;
                return false;
            }

            followPosition = cursor.position;
            return true;
        }

        if (handPointer != null)
        {
            if (!handPointer.gameObject.activeInHierarchy)
            {
                followPosition = Vector3.zero;
                return false;
            }

            followPosition = handPointer.position;
            return true;
        }

        followPosition = lastKisPosition;
        return true;
    }

    private bool ApplyPosition(Vector3 worldPosition)
    {
        if (indicatorRect == null)
        {
            transform.position = worldPosition + GetPositionOffset();
            return true;
        }

        if (targetCanvas == null)
        {
            indicatorRect.position = worldPosition + GetPositionOffset();
            return true;
        }

        RectTransform parent = indicatorRect.parent as RectTransform;
        if (parent == null)
        {
            indicatorRect.position = worldPosition + GetPositionOffset();
            return true;
        }

        Camera sourceCamera = Camera.main;
        Camera eventCamera = targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : targetCanvas.worldCamera != null ? targetCanvas.worldCamera : sourceCamera;

        if (sourceCamera == null)
            return false;

        Vector2 screenPosition = sourceCamera.WorldToScreenPoint(worldPosition);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent, screenPosition, eventCamera, out Vector2 localPosition))
        {
            indicatorRect.anchoredPosition = localPosition +
                new Vector2(GetPositionOffset().x, GetPositionOffset().y);
            return true;
        }

        return false;
    }

    private Vector3 GetPositionOffset()
    {
        if (!useHandSpecificOffsets)
            return positionOffset;

        return hand == KISHand.Left ? leftPositionOffset : rightPositionOffset;
    }
}
