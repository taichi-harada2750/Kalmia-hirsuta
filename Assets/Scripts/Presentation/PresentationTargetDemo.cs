using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P06（Dual Aim Shooting 簡易デモ）：
    /// 静止ターゲット3個を両手どちらのGrabでも選択消去（SetActive(false)）できる最小デモ。
    /// スコア・タイマー・Destroy・ランキングには一切依存しない。
    /// </summary>
    public class PresentationTargetDemo : MonoBehaviour
    {
        [Header("KIS References")]
        public UnityUIOutputAdapter kisAdapter;
        public Canvas slideCanvas;

        [Header("Targets")]
        public RectTransform[] targets;
        public TMP_Text statusText;
        [Tooltip("消去時の任意SEキー（SoundManager未存在時は無視）")]
        public string hitSeKey = "click";

        private bool subscribed;

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
            ResetDemo();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        public void ResetDemo()
        {
            ResolveReferences();
            Subscribe();

            if (targets != null)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] != null)
                        targets[i].gameObject.SetActive(true);
                }
            }

            RefreshStatus();
        }

        public void ExitDemo()
        {
            Unsubscribe();
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled || !data.isTracked || UIInteractionLock.IsLocked)
                return;

            if (targets == null)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                RectTransform target = targets[i];
                if (target == null || !target.gameObject.activeInHierarchy)
                    continue;

                if (IsWorldPositionInRect(data.position, target))
                {
                    target.gameObject.SetActive(false);
                    if (SoundManager.Instance != null && !string.IsNullOrEmpty(hitSeKey))
                    {
                        SoundManager.Instance.PlaySE(hitSeKey);
                    }
                    RefreshStatus();
                    break;
                }
            }
        }

        private void RefreshStatus()
        {
            if (statusText == null)
                return;

            int total = targets != null ? targets.Length : 0;
            int remaining = 0;
            if (targets != null)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    if (targets[i] != null && targets[i].gameObject.activeSelf)
                        remaining++;
                }
            }

            statusText.text = remaining > 0
                ? $"残りターゲット: {remaining} / {total}（両手でGrab）"
                : "すべて選択完了！";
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
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
