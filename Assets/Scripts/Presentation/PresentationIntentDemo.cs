using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P04（KISライブ表示）：左右それぞれの追跡状態・OPEN/GRAB/HOLD・holdProgress(0-1)と
    /// 直近Intentイベント（約1秒）を表示する。
    /// </summary>
    public class PresentationIntentDemo : MonoBehaviour
    {
        [Header("KIS References")]
        public KISManager kisManager;
        public UnityUIOutputAdapter kisAdapter;

        [Header("Left Hand UI")]
        public TMP_Text leftStateText;
        public Image leftHoldGauge;

        [Header("Right Hand UI")]
        public TMP_Text rightStateText;
        public Image rightHoldGauge;

        [Header("Recent Intent Display (Optional)")]
        public TMP_Text recentEventText;
        public float eventDisplayDuration = 1.0f;

        private static readonly Color ColorUntracked = new Color(0.55f, 0.58f, 0.65f, 1f);
        private static readonly Color ColorOpen = new Color(0.28f, 0.78f, 0.92f, 1f);
        private static readonly Color ColorGrab = new Color(0.95f, 0.72f, 0.22f, 1f);
        private static readonly Color ColorHold = new Color(0.32f, 0.88f, 0.48f, 1f);

        private bool subscribed;
        private float eventClearUnscaledTime;

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
            ResetDisplay();
        }

        private void OnDisable()
        {
            Unsubscribe();
            ResetDisplay();
        }

        private void Update()
        {
            if (kisManager != null)
            {
                UpdateHandUI(KISHand.Left, "LEFT", leftStateText, leftHoldGauge);
                UpdateHandUI(KISHand.Right, "RIGHT", rightStateText, rightHoldGauge);
            }

            if (recentEventText != null && eventClearUnscaledTime > 0f && Time.unscaledTime >= eventClearUnscaledTime)
            {
                eventClearUnscaledTime = 0f;
                recentEventText.text = "直近イベント: -";
            }
        }

        public void EnterDemo()
        {
            ResolveReferences();
            Subscribe();
            ResetDisplay();
        }

        public void ExitDemo()
        {
            Unsubscribe();
            ResetDisplay();
        }

        private void UpdateHandUI(KISHand hand, string labelPrefix, TMP_Text stateText, Image holdGauge)
        {
            if (!kisManager.TryGetHandState(hand, out KISHandState state))
            {
                ApplyVisual(labelPrefix, "未認識", 0f, ColorUntracked, stateText, holdGauge);
                return;
            }

            if (!state.isTracked)
            {
                ApplyVisual(labelPrefix, "未認識", 0f, ColorUntracked, stateText, holdGauge);
                return;
            }

            // Hold を最優先表示
            if (state.isHolding)
            {
                ApplyVisual(labelPrefix, "HOLD", 1f, ColorHold, stateText, holdGauge);
            }
            else if (state.isGrabbing)
            {
                ApplyVisual(labelPrefix, "GRAB", Mathf.Clamp01(state.holdProgress), ColorGrab, stateText, holdGauge);
            }
            else
            {
                ApplyVisual(labelPrefix, "OPEN", 0f, ColorOpen, stateText, holdGauge);
            }
        }

        private static void ApplyVisual(
            string prefix,
            string stateLabel,
            float progress,
            Color color,
            TMP_Text text,
            Image gauge)
        {
            if (text != null)
            {
                text.text = $"{prefix}: {stateLabel}";
                text.color = color;
            }

            if (gauge != null)
            {
                gauge.fillAmount = Mathf.Clamp01(progress);
                gauge.color = color;
            }
        }

        private void ResetDisplay()
        {
            ApplyVisual("LEFT", "未認識", 0f, ColorUntracked, leftStateText, leftHoldGauge);
            ApplyVisual("RIGHT", "未認識", 0f, ColorUntracked, rightStateText, rightHoldGauge);
            eventClearUnscaledTime = 0f;
            if (recentEventText != null)
                recentEventText.text = "直近イベント: -";
        }

        private void HandleGrab(HandData data) => ShowRecentEvent(data.hand, "GRAB");
        private void HandleRelease(HandData data) => ShowRecentEvent(data.hand, "RELEASE");
        private void HandleHold(HandData data) => ShowRecentEvent(data.hand, "HOLD");

        private void ShowRecentEvent(KISHand hand, string intentName)
        {
            if (recentEventText == null)
                return;

            recentEventText.text = $"直近イベント: {hand} - {intentName}";
            eventClearUnscaledTime = Time.unscaledTime + eventDisplayDuration;
        }

        private void Subscribe()
        {
            if (subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand += HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand += HandleRelease;
            kisAdapter.OnHoldDetectedWithHand += HandleHold;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand -= HandleGrab;
            kisAdapter.OnReleaseDetectedWithHand -= HandleRelease;
            kisAdapter.OnHoldDetectedWithHand -= HandleHold;
            subscribed = false;
        }

        private void ResolveReferences()
        {
            if (kisManager == null)
                kisManager = FindObjectOfType<KISManager>(true);
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
