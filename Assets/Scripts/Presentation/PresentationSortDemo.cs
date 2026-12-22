using System;
using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P07（Block Sorting 簡易デモ）：
    /// 丸・四角の各1個をGrabで掴み、同じ手の追跡位置で追従し、Releaseで対応枠へ分類する独立デモ。
    /// 既存の GrabbableSimple / ClassificationZone / SortGameManager には一切依存しない。
    /// </summary>
    public class PresentationSortDemo : MonoBehaviour
    {
        public enum ShapeKind
        {
            Circle = 0,
            Square = 1
        }

        [Serializable]
        public class SortItem
        {
            public string label;
            public ShapeKind shape;
            public RectTransform itemRect;
            public Graphic graphic;
            public Vector2 homeAnchoredPosition;
            public Color defaultColor = Color.white;
            public Color placedColor = new Color(0.32f, 0.88f, 0.48f, 1f);

            [NonSerialized] public bool isPlaced;
            [NonSerialized] public bool isHeld;
            [NonSerialized] public KISHand heldByHand;
            [NonSerialized] public Vector2 grabOffset;
        }

        [Serializable]
        public class SortZone
        {
            public ShapeKind acceptedShape;
            public RectTransform zoneRect;
            public Graphic graphic;
            public Color defaultColor = new Color(0.22f, 0.28f, 0.38f, 0.75f);
            public Color completedColor = new Color(0.18f, 0.55f, 0.34f, 0.85f);
        }

        [Header("KIS References")]
        public KISManager kisManager;
        public UnityUIOutputAdapter kisAdapter;
        public Canvas slideCanvas;

        [Header("Demo Elements")]
        public SortItem[] items;
        public SortZone[] zones;
        public TMP_Text statusText;

        private bool subscribed;

        private void OnEnable()
        {
            ResolveReferences();
            Subscribe();
            ResetDemo();
        }

        private void OnDisable()
        {
            ReleaseAllHeldItems(returnToHome: true);
            Unsubscribe();
        }

        private void Update()
        {
            if (items == null || kisManager == null)
                return;

            if (UIInteractionLock.IsLocked)
            {
                ReleaseAllHeldItems(returnToHome: true);
                return;
            }

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null || !item.isHeld || item.itemRect == null)
                    continue;

                if (!kisManager.TryGetHandState(item.heldByHand, out KISHandState state) || !state.isTracked)
                {
                    // 追跡喪失時は保持解除して元の位置へ戻す
                    ReleaseItem(item, Vector3.zero, checkZone: false);
                    continue;
                }

                if (!state.isGrabbing)
                {
                    // Releaseイベント取りこぼし時のフォールバック
                    ReleaseItem(item, state.position, checkZone: true);
                    continue;
                }

                RectTransform parentRect = item.itemRect.parent as RectTransform;
                if (parentRect != null && TryWorldToLocal(state.position, parentRect, out Vector2 localPos))
                {
                    item.itemRect.anchoredPosition = localPos + item.grabOffset;
                }
            }
        }

        public void ResetDemo()
        {
            ResolveReferences();
            Subscribe();

            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    SortItem item = items[i];
                    if (item == null) continue;
                    item.isPlaced = false;
                    item.isHeld = false;
                    item.grabOffset = Vector2.zero;
                    if (item.itemRect != null)
                        item.itemRect.anchoredPosition = item.homeAnchoredPosition;
                    if (item.graphic != null)
                        item.graphic.color = item.defaultColor;
                }
            }

            if (zones != null)
            {
                for (int i = 0; i < zones.Length; i++)
                {
                    SortZone zone = zones[i];
                    if (zone != null && zone.graphic != null)
                        zone.graphic.color = zone.defaultColor;
                }
            }

            RefreshStatus();
        }

        public void ExitDemo()
        {
            ReleaseAllHeldItems(returnToHome: true);
            Unsubscribe();
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled || !data.isTracked || UIInteractionLock.IsLocked || items == null)
                return;

            // 同じ手がすでに別のアイテムを掴んでいれば新規把持しない
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && items[i].isHeld && items[i].heldByHand == data.hand)
                    return;
            }

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null || item.isPlaced || item.isHeld || item.itemRect == null)
                    continue;

                if (!item.itemRect.gameObject.activeInHierarchy)
                    continue;

                if (IsWorldPositionInRect(data.position, item.itemRect))
                {
                    item.isHeld = true;
                    item.heldByHand = data.hand;
                    RectTransform parentRect = item.itemRect.parent as RectTransform;
                    if (parentRect != null && TryWorldToLocal(data.position, parentRect, out Vector2 localPos))
                        item.grabOffset = item.itemRect.anchoredPosition - localPos;
                    else
                        item.grabOffset = Vector2.zero;

                    item.itemRect.SetAsLastSibling();
                    RefreshStatus();
                    break;
                }
            }
        }

        private void HandleReleaseWithHand(HandData data)
        {
            if (items == null)
                return;

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item != null && item.isHeld && item.heldByHand == data.hand)
                {
                    ReleaseItem(item, data.position, checkZone: data.isTracked);
                }
            }
        }

        private void ReleaseItem(SortItem item, Vector3 releaseWorldPos, bool checkZone)
        {
            item.isHeld = false;
            item.grabOffset = Vector2.zero;

            if (checkZone && item.itemRect != null && zones != null)
            {
                Vector3 itemCenterWorld = item.itemRect.TransformPoint(item.itemRect.rect.center);
                for (int i = 0; i < zones.Length; i++)
                {
                    SortZone zone = zones[i];
                    if (zone == null || zone.zoneRect == null)
                        continue;

                    if (zone.acceptedShape != item.shape)
                        continue;

                    if (IsWorldPositionInRect(itemCenterWorld, zone.zoneRect) ||
                        IsWorldPositionInRect(releaseWorldPos, zone.zoneRect))
                    {
                        item.isPlaced = true;
                        RectTransform parentRect = item.itemRect.parent as RectTransform;
                        if (parentRect != null)
                        {
                            Vector3 zoneCenterWorld = zone.zoneRect.TransformPoint(zone.zoneRect.rect.center);
                            if (TryWorldToLocal(zoneCenterWorld, parentRect, out Vector2 snapPos))
                                item.itemRect.anchoredPosition = snapPos;
                        }

                        if (item.graphic != null)
                            item.graphic.color = item.placedColor;
                        if (zone.graphic != null)
                            zone.graphic.color = zone.completedColor;

                        RefreshStatus();
                        return;
                    }
                }
            }

            // 正しい枠外なら元の位置へ戻す
            if (item.itemRect != null)
                item.itemRect.anchoredPosition = item.homeAnchoredPosition;

            RefreshStatus();
        }

        private void ReleaseAllHeldItems(bool returnToHome)
        {
            if (items == null)
                return;

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null || !item.isHeld)
                    continue;

                item.isHeld = false;
                item.grabOffset = Vector2.zero;
                if (returnToHome && !item.isPlaced && item.itemRect != null)
                    item.itemRect.anchoredPosition = item.homeAnchoredPosition;
            }
        }

        private void RefreshStatus()
        {
            if (statusText == null || items == null)
                return;

            int placed = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && items[i].isPlaced)
                    placed++;
            }

            statusText.text = placed >= items.Length
                ? "分類完了！"
                : $"丸と四角を対応する枠へ分類（{placed} / {items.Length}）";
        }

        private bool IsWorldPositionInRect(Vector3 worldPosition, RectTransform targetRect)
        {
            return TryWorldToLocal(worldPosition, targetRect, out Vector2 localPoint)
                && targetRect.rect.Contains(localPoint);
        }

        private bool TryWorldToLocal(Vector3 worldPosition, RectTransform targetRect, out Vector2 localPoint)
        {
            localPoint = Vector2.zero;
            if (targetRect == null)
                return false;

            if (slideCanvas == null || slideCanvas.renderMode == RenderMode.WorldSpace)
            {
                Vector3 local = targetRect.InverseTransformPoint(worldPosition);
                localPoint = new Vector2(local.x, local.y);
                return true;
            }

            Camera cam = slideCanvas.worldCamera != null ? slideCanvas.worldCamera : Camera.main;
            if (cam == null)
                return false;

            Vector2 screenPos = cam.WorldToScreenPoint(worldPosition);
            Camera eventCam = slideCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(targetRect, screenPos, eventCam, out localPoint);
        }

        private void Subscribe()
        {
            if (subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand += HandleGrabWithHand;
            kisAdapter.OnReleaseDetectedWithHand += HandleReleaseWithHand;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed || kisAdapter == null)
                return;

            kisAdapter.OnGrabDetectedWithHand -= HandleGrabWithHand;
            kisAdapter.OnReleaseDetectedWithHand -= HandleReleaseWithHand;
            subscribed = false;
        }

        private void ResolveReferences()
        {
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisManager == null)
                kisManager = FindObjectOfType<KISManager>(true);
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
