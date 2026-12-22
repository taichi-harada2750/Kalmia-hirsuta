using KIS.Core;
using KIS.Output;
using UnityEngine;
using UnityEngine.Events;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P11終了ボタンやP03全面表示ボタンなど、スライド内の単発アクション用KIS Grabボタン。
    /// 既存IconTriggerやUnity Buttonを使わず、手別Grabとクールダウンで二重発火を防止する。
    /// </summary>
    public class PresentationGrabActionButton : MonoBehaviour
    {
        public UnityUIOutputAdapter kisAdapter;
        public Canvas slideCanvas;
        public RectTransform hitRect;
        public float cooldown = 0.5f;
        public UnityEvent onTriggered;

        private bool subscribed;
        private float lastTriggerUnscaledTime = -999f;

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        public void TriggerNow()
        {
            if (Time.unscaledTime - lastTriggerUnscaledTime < cooldown)
                return;

            lastTriggerUnscaledTime = Time.unscaledTime;
            onTriggered?.Invoke();
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled || !data.isTracked || UIInteractionLock.IsLocked)
                return;

            if (Time.unscaledTime - lastTriggerUnscaledTime < cooldown)
                return;

            if (hitRect == null || !hitRect.gameObject.activeInHierarchy)
                return;

            if (!IsWorldPositionInRect(data.position, hitRect))
                return;

            lastTriggerUnscaledTime = Time.unscaledTime;
            onTriggered?.Invoke();
        }

        private bool IsWorldPositionInRect(Vector3 worldPosition, RectTransform targetRect)
        {
            if (slideCanvas == null || slideCanvas.renderMode == RenderMode.WorldSpace)
            {
                Vector3 local = targetRect.InverseTransformPoint(worldPosition);
                return targetRect.rect.Contains(new Vector2(local.x, local.y));
            }

            Camera cam = slideCanvas.worldCamera != null ? slideCanvas.worldCamera : Camera.main;
            if (cam == null)
                return false;

            Vector2 screenPos = cam.WorldToScreenPoint(worldPosition);
            Camera eventCam = slideCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(targetRect, screenPos, eventCam, out Vector2 localPoint)
                && targetRect.rect.Contains(localPoint);
        }

        private void Subscribe()
        {
            if (subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand += HandleGrabWithHand;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand -= HandleGrabWithHand;
            subscribed = false;
        }

        private void ResolveReferences()
        {
            if (hitRect == null)
                hitRect = GetComponent<RectTransform>();
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
