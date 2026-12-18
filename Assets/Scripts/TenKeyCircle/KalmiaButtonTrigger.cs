using UnityEngine;
using UnityEngine.Events;
using KIS.Output;

public class KalmiaButtonTrigger : MonoBehaviour
{
    [Header("Event")]
    public UnityEvent onClick;

    [Header("KIS")]
    public UnityUIOutputAdapter kisAdapter;

    [Header("Optional")]
    public UIHoverEffectPulsing effect;
    public string clickSEKey = "click";

    [Header("Interaction Lock")]
    [Tooltip("かな文字盤などのグローバルUIロック中も、このUIだけは操作を許可します。")]
    public bool ignoreGlobalInteractionLock = false;

    private bool isHovering;
    private bool clickedDuringCurrentGrab;

    private bool CanReceiveInteraction()
    {
        return ignoreGlobalInteractionLock || !UIInteractionLock.IsLocked;
    }

    private void Awake()
    {
        if (kisAdapter == null)
            kisAdapter = FindObjectOfType<UnityUIOutputAdapter>();
    }

    private void OnEnable()
    {
        if (kisAdapter == null)
            return;

        kisAdapter.OnGrabDetected += HandleGrab;
        kisAdapter.OnReleaseDetected += HandleRelease;
        UIInteractionLock.OnLockStateChanged += HandleLockStateChanged;
    }

    private void OnDisable()
    {
        if (kisAdapter != null)
        {
            kisAdapter.OnGrabDetected -= HandleGrab;
            kisAdapter.OnReleaseDetected -= HandleRelease;
        }

        UIInteractionLock.OnLockStateChanged -= HandleLockStateChanged;

        isHovering = false;
        clickedDuringCurrentGrab = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!CanReceiveInteraction() || !IsPointer(other))
            return;

        isHovering = true;
        effect?.SetHover(true);
    }

    private void OnTriggerStay(Collider other)
    {
        if (!CanReceiveInteraction() || !IsPointer(other))
            return;

        isHovering = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsPointer(other))
            return;

        isHovering = false;
        effect?.SetHover(false);
    }

    private void HandleGrab(Vector3 position)
    {
        if (!CanReceiveInteraction() || !isHovering)
            return;

        if (clickedDuringCurrentGrab)
            return;

        clickedDuringCurrentGrab = true;

        effect?.PlayClickEffect();

        if (!string.IsNullOrEmpty(clickSEKey) &&
            SoundManager.Instance != null)
        {
            SoundManager.Instance.PlaySE(clickSEKey);
        }

        onClick?.Invoke();
    }

    private void HandleRelease(Vector3 position)
    {
        clickedDuringCurrentGrab = false;
    }

    private bool IsPointer(Collider other)
    {
        return other.name.Contains("Right")
            || other.name.Contains("Left")
            || other.name.Contains("Mouse");
    }

    private void HandleLockStateChanged(bool locked)
    {
        if (!locked || ignoreGlobalInteractionLock)
            return;

        isHovering = false;
        clickedDuringCurrentGrab = false;
        effect?.SetHover(false);
    }
}
