using System.Collections;
using DG.Tweening;
using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P01（目次リング）の入場アニメーションと退場時のクリーンアップを管理する。
    /// 既存 RingUIController / RingUIAnimator_RectTransform / RingScrollController_Angular をそのまま流用する。
    /// </summary>
    public class PresentationRingTocHelper : MonoBehaviour
    {
        public RingUIAnimator_RectTransform ringAnimator;
        public Transform ringTransform;

        private Coroutine summonCoroutine;

        public void EnterToc()
        {
            if (ringTransform == null)
                ringTransform = transform;
            if (ringAnimator == null)
                ringAnimator = GetComponent<RingUIAnimator_RectTransform>();

            KillTweens();
            ringTransform.localRotation = Quaternion.identity;

            if (ringAnimator != null && ringAnimator.iconRects != null)
            {
                for (int i = 0; i < ringAnimator.iconRects.Length; i++)
                {
                    RectTransform icon = ringAnimator.iconRects[i];
                    if (icon != null)
                    {
                        icon.localRotation = Quaternion.identity;
                    }
                }
            }

            if (summonCoroutine != null)
            {
                StopCoroutine(summonCoroutine);
                summonCoroutine = null;
            }

            if (gameObject.activeInHierarchy)
            {
                // 初回 Start() による RingUIController.Start() の位置設定と競合しないよう1フレーム待って展開
                summonCoroutine = StartCoroutine(PlaySummonNextFrame());
            }
        }

        public void ExitToc()
        {
            if (summonCoroutine != null)
            {
                StopCoroutine(summonCoroutine);
                summonCoroutine = null;
            }

            KillTweens();
            gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            if (summonCoroutine != null)
            {
                StopCoroutine(summonCoroutine);
                summonCoroutine = null;
            }

            KillTweens();
        }

        private IEnumerator PlaySummonNextFrame()
        {
            yield return null;
            summonCoroutine = null;

            if (ringAnimator != null && isActiveAndEnabled)
            {
                KillTweens();
                ringAnimator.PlaySummonAnimation();
            }
        }

        private void KillTweens()
        {
            if (ringAnimator == null || ringAnimator.iconRects == null)
                return;

            for (int i = 0; i < ringAnimator.iconRects.Length; i++)
            {
                RectTransform icon = ringAnimator.iconRects[i];
                if (icon != null)
                {
                    icon.DOKill();
                }
            }
        }
    }
}
