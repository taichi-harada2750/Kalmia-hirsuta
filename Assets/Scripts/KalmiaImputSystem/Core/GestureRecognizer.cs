using UnityEngine;

namespace KIS.Core
{
    public enum IntentType { None, Grab, Release, Hover, Swipe, Hold }

    public class GestureRecognizer
    {
        private const float swipeThreshold = 0.25f;
        private const float holdTime = 1.0f;
        private const float hoverDistance = 0.02f;

        private bool wasGrabbing = false;
        private float grabStartTime = 0f;
        private bool isFirstFrame = true;

        private bool holdTriggered = false;

        // KISが保持している状態をUIなどが読み取るための公開情報。
        // Grabの経過時間や成立判定をBridge側で再計算しない。
        public bool IsGrabbing => wasGrabbing;
        public bool IsHolding => holdTriggered;
        public float GrabStartTime => grabStartTime;
        public float HoldTime => holdTime;
        public float GrabElapsed => GetGrabElapsed(Time.time);
        public float HoldProgress => GetHoldProgress(Time.time);

        public float GetGrabElapsed(float currentTime) => wasGrabbing
            ? Mathf.Max(0f, currentTime - grabStartTime)
            : 0f;

        public float GetHoldProgress(float currentTime) => Mathf.Clamp01(GetGrabElapsed(currentTime) / holdTime);

        public IntentType Recognize(HandData current, Vector3 targetPosition)
        {
            return Recognize(current, targetPosition, Time.time);
        }

        public IntentType Recognize(HandData current, Vector3 targetPosition, float currentTime)
        {
            // Mouseの追跡喪失・フォーカス喪失時は擬似Releaseを発行せず取消として内部状態をリセットする
            if (current.hand == KISHand.Mouse && !current.isTracked)
            {
                wasGrabbing = false;
                holdTriggered = false;
                grabStartTime = 0f;
                isFirstFrame = false;
                return IntentType.None;
            }

            if (isFirstFrame)
            {
                wasGrabbing = current.isGrabbing;
                if (current.isGrabbing)
                {
                    grabStartTime = currentTime;
                }
                isFirstFrame = false;
                // 初回フレームで既に握っていた場合は、今回発火させずにホールド状態として扱う
            }

            // Grab / Release
            if (current.isGrabbing && !wasGrabbing)
            {
                grabStartTime = currentTime;
                holdTriggered = false;
                wasGrabbing = true;

                return IntentType.Grab;
            }
            else if (!current.isGrabbing && wasGrabbing)
            {
                wasGrabbing = false;
                holdTriggered = false;
                grabStartTime = 0f;
                return IntentType.Release;
            }

            // Hold
            if (current.isGrabbing && !holdTriggered && currentTime - grabStartTime >= holdTime)
            {
                holdTriggered = true;
                return IntentType.Hold;
            }

            // Swipe
            if (current.isGrabbing && current.velocity.magnitude > swipeThreshold)
                return IntentType.Swipe;

            // Hover
            if (Vector3.Distance(current.position, targetPosition) < hoverDistance && !current.isGrabbing)
                return IntentType.Hover;

            return IntentType.None;
        }
    }
}
