using System;
using System.Collections.Generic;
using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P07（Block Sorting 簡易デモ）：
    /// 元ゲームの Sphere.prefab / Cube.prefab の3D見た目（Mesh・Material）を安全に流用し、
    /// 上部に分類枠、下部に丸・四角ブロック各2〜3個を配置する。
    /// Grabで掴み、同じ手で移動し、Releaseで分類。左右同時保持・奪い合い防止・追跡喪失解除を保証。
    /// GrabbableSimple / ClassificationZone / SortGameManager には一切依存しない。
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

        [Header("Prefab Visuals (3D Sphere / Cube)")]
        public RectTransform demoAreaRect;
        public GameObject spherePrefab;
        public GameObject cubePrefab;
        [Range(1, 4)] public int countPerShape = 2;
        [Tooltip("3Dブロックの表示スケール")]
        public float blockVisualScale = 14f;
        [Tooltip("Grabヒット判定半径（Canvasローカル単位）")]
        public float grabHitRadius = 24f;
        public float localZOffset = -4f;
        public string correctSeKey = "success";
        public string wrongSeKey = "fail";

        [Header("Zones & Status")]
        public SortItem[] items;
        public SortZone[] zones;
        public TMP_Text statusText;

        private sealed class DynamicBlock
        {
            public ShapeKind shape;
            public GameObject go;
            public Vector2 homePos;
            public Vector2 currentPos;
            public Vector2 grabOffset;
            public bool isHeld;
            public bool isClassified;
            public KISHand heldByHand;
            public Vector3 baseScale;
        }

        private readonly List<DynamicBlock> dynamicBlocks = new List<DynamicBlock>();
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
            ClearDynamicBlocks();
        }

        private void Update()
        {
            if (kisManager == null)
                return;

            if (UIInteractionLock.IsLocked)
            {
                ReleaseAllHeldItems(returnToHome: true);
                return;
            }

            if (dynamicBlocks.Count > 0 && demoAreaRect != null)
            {
                UpdateDynamicBlocks();
                return;
            }

            // フォールバック（従来UIアイテム）
            if (items == null)
                return;

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null || !item.isHeld || item.itemRect == null)
                    continue;

                if (!kisManager.TryGetHandState(item.heldByHand, out KISHandState state) || !state.isTracked)
                {
                    ReleaseFallbackItem(item, Vector3.zero, checkZone: false);
                    continue;
                }

                if (!state.isGrabbing)
                {
                    ReleaseFallbackItem(item, state.position, checkZone: true);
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
            ClearDynamicBlocks();

            if (zones != null)
            {
                for (int i = 0; i < zones.Length; i++)
                {
                    SortZone zone = zones[i];
                    if (zone != null && zone.graphic != null)
                        zone.graphic.color = zone.defaultColor;
                }
            }

            if (spherePrefab != null && cubePrefab != null && demoAreaRect != null)
            {
                SetFallbackItemsActive(false);
                SpawnDynamicBlocks();
            }
            else
            {
                SetFallbackItemsActive(true);
                ResetFallbackItems();
            }

            RefreshStatus();
        }

        public void ExitDemo()
        {
            ReleaseAllHeldItems(returnToHome: true);
            Unsubscribe();
            ClearDynamicBlocks();
        }

        private void SpawnDynamicBlocks()
        {
            int perShape = Mathf.Clamp(countPerShape, 1, 4);
            int total = perShape * 2;
            float spanX = Mathf.Min(280f, demoAreaRect.rect.width - 70f);
            float baseY = -42f;

            // 丸と四角を交互に下部へ配置
            for (int i = 0; i < total; i++)
            {
                ShapeKind shape = (i % 2 == 0) ? ShapeKind.Circle : ShapeKind.Square;
                GameObject prefab = (shape == ShapeKind.Circle) ? spherePrefab : cubePrefab;

                GameObject instance = Instantiate(prefab, demoAreaRect, false);
                instance.name = shape == ShapeKind.Circle ? $"DemoSphere_{i / 2 + 1}" : $"DemoCube_{i / 2 + 1}";
                StripUnsafeGameComponents(instance);

                float t = total > 1 ? (float)i / (total - 1) : 0.5f;
                float x = Mathf.Lerp(-spanX * 0.5f, spanX * 0.5f, t);
                float y = baseY + ((i % 2 == 0) ? 8f : -8f);
                Vector2 homePos = new Vector2(x, y);

                instance.transform.localPosition = new Vector3(homePos.x, homePos.y, localZOffset);
                instance.transform.localRotation = Quaternion.Euler(15f, 25f, 0f);
                Vector3 scale = Vector3.one * blockVisualScale;
                instance.transform.localScale = scale;
                instance.SetActive(true);

                dynamicBlocks.Add(new DynamicBlock
                {
                    shape = shape,
                    go = instance,
                    homePos = homePos,
                    currentPos = homePos,
                    baseScale = scale
                });
            }
        }

        private static void StripUnsafeGameComponents(GameObject root)
        {
            GrabbableSimple[] grabbables = root.GetComponentsInChildren<GrabbableSimple>(true);
            for (int i = 0; i < grabbables.Length; i++) Destroy(grabbables[i]);

            Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++) Destroy(rbs[i]);

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
        }

        private void UpdateDynamicBlocks()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < dynamicBlocks.Count; i++)
            {
                DynamicBlock b = dynamicBlocks[i];
                if (b == null || b.isClassified || b.go == null)
                    continue;

                if (!b.isHeld)
                {
                    b.go.transform.Rotate(0f, 25f * dt, 0f, Space.Self);
                    continue;
                }

                if (!kisManager.TryGetHandState(b.heldByHand, out KISHandState state) || !state.isTracked)
                {
                    // 追跡喪失時は保持解除して元の位置へ戻す
                    ReleaseDynamicBlock(b, Vector3.zero, checkZone: false);
                    continue;
                }

                if (!state.isGrabbing)
                {
                    ReleaseDynamicBlock(b, state.position, checkZone: true);
                    continue;
                }

                if (TryWorldToLocal(state.position, demoAreaRect, out Vector2 localPos))
                {
                    b.currentPos = localPos + b.grabOffset;
                    b.go.transform.localPosition = new Vector3(b.currentPos.x, b.currentPos.y, localZOffset - 2f);
                }
            }
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled || !data.isTracked || UIInteractionLock.IsLocked)
                return;

            if (dynamicBlocks.Count > 0 && demoAreaRect != null)
            {
                // 同じ手が既に別ブロックを保持していれば新規把持しない
                for (int i = 0; i < dynamicBlocks.Count; i++)
                {
                    if (dynamicBlocks[i] != null && dynamicBlocks[i].isHeld && dynamicBlocks[i].heldByHand == data.hand)
                        return;
                }

                if (!TryWorldToLocal(data.position, demoAreaRect, out Vector2 handLocal))
                    return;

                DynamicBlock best = null;
                float bestDistSq = grabHitRadius * grabHitRadius;

                for (int i = 0; i < dynamicBlocks.Count; i++)
                {
                    DynamicBlock b = dynamicBlocks[i];
                    // 他方の手が保持中のブロックは奪わない
                    if (b == null || b.isClassified || b.isHeld || b.go == null)
                        continue;

                    float distSq = (b.currentPos - handLocal).sqrMagnitude;
                    if (distSq <= bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = b;
                    }
                }

                if (best != null)
                {
                    best.isHeld = true;
                    best.heldByHand = data.hand;
                    best.grabOffset = best.currentPos - handLocal;
                    best.go.transform.localScale = best.baseScale * 1.15f;
                    RefreshStatus();
                }
                return;
            }

            // フォールバックUIアイテム把持
            if (items == null)
                return;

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
            if (dynamicBlocks.Count > 0)
            {
                for (int i = 0; i < dynamicBlocks.Count; i++)
                {
                    DynamicBlock b = dynamicBlocks[i];
                    if (b != null && b.isHeld && b.heldByHand == data.hand)
                    {
                        ReleaseDynamicBlock(b, data.position, checkZone: data.isTracked);
                    }
                }
                return;
            }

            if (items == null)
                return;

            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item != null && item.isHeld && item.heldByHand == data.hand)
                {
                    ReleaseFallbackItem(item, data.position, checkZone: data.isTracked);
                }
            }
        }

        private void ReleaseDynamicBlock(DynamicBlock b, Vector3 releaseWorldPos, bool checkZone)
        {
            b.isHeld = false;
            b.grabOffset = Vector2.zero;
            if (b.go != null)
                b.go.transform.localScale = b.baseScale;

            if (checkZone && b.go != null && zones != null)
            {
                Vector3 blockWorld = b.go.transform.position;
                for (int i = 0; i < zones.Length; i++)
                {
                    SortZone zone = zones[i];
                    if (zone == null || zone.zoneRect == null)
                        continue;

                    bool inZone = IsWorldPositionInRect(blockWorld, zone.zoneRect) ||
                                  IsWorldPositionInRect(releaseWorldPos, zone.zoneRect);
                    if (!inZone)
                        continue;

                    if (zone.acceptedShape == b.shape)
                    {
                        // 正解枠：分類完了（非表示にして枠をフィードバック着色）
                        b.isClassified = true;
                        b.go.SetActive(false);
                        if (zone.graphic != null)
                            zone.graphic.color = zone.completedColor;
                        PlaySe(correctSeKey);
                        RefreshStatus();
                        return;
                    }
                    else
                    {
                        // 誤分類：SEのみ鳴らし安全に元位置へ戻す
                        PlaySe(wrongSeKey);
                        break;
                    }
                }
            }

            // 枠外または誤枠：元位置へ戻す
            b.currentPos = b.homePos;
            if (b.go != null)
                b.go.transform.localPosition = new Vector3(b.homePos.x, b.homePos.y, localZOffset);

            RefreshStatus();
        }

        private void ReleaseFallbackItem(SortItem item, Vector3 releaseWorldPos, bool checkZone)
        {
            item.isHeld = false;
            item.grabOffset = Vector2.zero;

            if (checkZone && item.itemRect != null && zones != null)
            {
                Vector3 itemCenterWorld = item.itemRect.TransformPoint(item.itemRect.rect.center);
                for (int i = 0; i < zones.Length; i++)
                {
                    SortZone zone = zones[i];
                    if (zone == null || zone.zoneRect == null || zone.acceptedShape != item.shape)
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
                        if (item.graphic != null) item.graphic.color = item.placedColor;
                        if (zone.graphic != null) zone.graphic.color = zone.completedColor;
                        PlaySe(correctSeKey);
                        RefreshStatus();
                        return;
                    }
                }
            }

            if (item.itemRect != null)
                item.itemRect.anchoredPosition = item.homeAnchoredPosition;

            RefreshStatus();
        }

        private void ReleaseAllHeldItems(bool returnToHome)
        {
            for (int i = 0; i < dynamicBlocks.Count; i++)
            {
                DynamicBlock b = dynamicBlocks[i];
                if (b == null || !b.isHeld) continue;
                b.isHeld = false;
                b.grabOffset = Vector2.zero;
                if (b.go != null)
                {
                    b.go.transform.localScale = b.baseScale;
                    if (returnToHome && !b.isClassified)
                    {
                        b.currentPos = b.homePos;
                        b.go.transform.localPosition = new Vector3(b.homePos.x, b.homePos.y, localZOffset);
                    }
                }
            }

            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null || !item.isHeld) continue;
                item.isHeld = false;
                item.grabOffset = Vector2.zero;
                if (returnToHome && !item.isPlaced && item.itemRect != null)
                    item.itemRect.anchoredPosition = item.homeAnchoredPosition;
            }
        }

        private void ClearDynamicBlocks()
        {
            for (int i = 0; i < dynamicBlocks.Count; i++)
            {
                if (dynamicBlocks[i] != null && dynamicBlocks[i].go != null)
                    Destroy(dynamicBlocks[i].go);
            }
            dynamicBlocks.Clear();
        }

        private void SetFallbackItemsActive(bool active)
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && items[i].itemRect != null)
                    items[i].itemRect.gameObject.SetActive(active);
            }
        }

        private void ResetFallbackItems()
        {
            if (items == null) return;
            for (int i = 0; i < items.Length; i++)
            {
                SortItem item = items[i];
                if (item == null) continue;
                item.isPlaced = false;
                item.isHeld = false;
                item.grabOffset = Vector2.zero;
                if (item.itemRect != null) item.itemRect.anchoredPosition = item.homeAnchoredPosition;
                if (item.graphic != null) item.graphic.color = item.defaultColor;
            }
        }

        private void RefreshStatus()
        {
            if (statusText == null)
                return;

            statusText.color = new Color(0.10f, 0.12f, 0.16f, 1f);

            int total;
            int placed = 0;

            if (dynamicBlocks.Count > 0)
            {
                total = dynamicBlocks.Count;
                for (int i = 0; i < dynamicBlocks.Count; i++)
                {
                    if (dynamicBlocks[i] != null && dynamicBlocks[i].isClassified)
                        placed++;
                }
            }
            else
            {
                total = items != null ? items.Length : 0;
                if (items != null)
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        if (items[i] != null && items[i].isPlaced)
                            placed++;
                    }
                }
            }

            statusText.text = placed >= total && total > 0
                ? "分類完了！"
                : $"丸・四角を上の枠へGrabして分類（{placed} / {total}）";
        }

        private static void PlaySe(string key)
        {
            if (SoundManager.Instance != null && !string.IsNullOrEmpty(key))
                SoundManager.Instance.PlaySE(key);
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
            if (demoAreaRect == null)
                demoAreaRect = GetComponent<RectTransform>();
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisManager == null)
                kisManager = FindObjectOfType<KISManager>(true);
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
