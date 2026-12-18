
using UnityEngine;
using UnityEngine.UI;

public class HandHoldIndicator : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image progressFill;
    [SerializeField] private GameObject progressTrack;
    [SerializeField] private GameObject holdMarker;

    [Header("Timing")]
    [SerializeField] private float showDelay = 0.2f;
    [SerializeField] private float completeDuration = 0.2f;

    private enum State
    {
        Hidden,
        Charging,
        Completed,
        Holding
    }

    private State state = State.Hidden;
    private float completedAt;
    private bool configurationWarningShown;

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();

        if (canvasGroup != null)
        {
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        WarnIfUnconfigured();
        ResetIndicator();
    }

    public void SetProgress(float progress, float elapsed)
    {
        if (!IsConfigured())
            return;

        if (state == State.Completed ||
            state == State.Holding)
            return;

        if (elapsed < showDelay)
        {
            ResetIndicator();
            return;
        }

        state = State.Charging;
        canvasGroup.alpha = 1f;

        progressTrack.SetActive(true);
        holdMarker.SetActive(false);

        progressFill.fillAmount =
            Mathf.Clamp01(progress);
    }

    public void OnHold()
    {
        if (!IsConfigured())
            return;

        state = State.Completed;
        completedAt = Time.unscaledTime;

        canvasGroup.alpha = 1f;
        progressTrack.SetActive(true);
        holdMarker.SetActive(false);
        progressFill.fillAmount = 1f;
    }

    public void OnRelease()
    {
        ResetIndicator();
    }

    private void Update()
    {
        if (state == State.Completed &&
            Time.unscaledTime - completedAt >=
            completeDuration)
        {
            state = State.Holding;

            progressTrack.SetActive(false);
            holdMarker.SetActive(true);
        }
    }

    private void ResetIndicator()
    {
        state = State.Hidden;
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;

        if (progressTrack != null)
            progressTrack.SetActive(false);
        if (holdMarker != null)
            holdMarker.SetActive(false);
        if (progressFill != null)
            progressFill.fillAmount = 0f;
    }

    private bool IsConfigured()
    {
        bool configured = canvasGroup != null && progressFill != null &&
            progressTrack != null && holdMarker != null;
        if (!configured)
            WarnIfUnconfigured();
        return configured;
    }

    private void WarnIfUnconfigured()
    {
        if (configurationWarningShown || IsConfiguredWithoutWarning())
            return;

        configurationWarningShown = true;
        Debug.LogWarning("[HandHoldIndicator] CanvasGroup、ProgressFill、ProgressTrack、HoldMarkerの参照が不足しています。", this);
    }

    private bool IsConfiguredWithoutWarning()
    {
        return canvasGroup != null && progressFill != null &&
            progressTrack != null && holdMarker != null;
    }
}
