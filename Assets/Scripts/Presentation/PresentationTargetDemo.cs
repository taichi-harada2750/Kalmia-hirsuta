using System.Collections.Generic;
using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;

namespace Kalmia.Presentation
{
    /// <summary>
    /// P06（Dual Aim Shooting 簡易デモ）：
    /// 元ゲームのターゲットPrefab（見た目・形状・色）を安全に流用し、
    /// デモ領域内で5〜8個の移動ターゲットを両手Grabで選択消去できる発表用デモ。
    /// 元Prefab資産・スコアSingleton・タイマー・ランキングには一切依存しない。
    /// </summary>
    public class PresentationTargetDemo : MonoBehaviour
    {
        [Header("KIS References")]
        public UnityUIOutputAdapter kisAdapter;
        public Canvas slideCanvas;

        [Header("Demo Area & Prefab Visuals")]
        [Tooltip("ターゲットが移動する領域（未指定時は自身のRectTransform）")]
        public RectTransform demoAreaRect;
        [Tooltip("元Dual AimのGoodターゲットPrefab（見た目のみ流用）")]
        public GameObject goodTargetPrefab;
        [Tooltip("元Dual AimのBadターゲットPrefab（任意・アクセント用）")]
        public GameObject badTargetPrefab;
        [Tooltip("任意：消滅エフェクトPrefab（DestroyEffect.prefab等）")]
        public GameObject hitEffectPrefab;

        [Header("Spawn & Motion Settings")]
        [Range(3, 12)] public int targetCount = 6;
        [Range(0f, 0.5f)] public float badTargetRatio = 0.25f;
        [Tooltip("ターゲット表示スケール（元Prefabの25.2スケールをスライド枠向けに調整）")]
        public float visualScale = 14f;
        [Tooltip("Grabヒット判定半径（Canvasローカル単位、当てやすさ優先）")]
        public float hitRadius = 26f;
        [Tooltip("移動速度（Canvasローカル単位/秒）")]
        public float moveSpeedMin = 35f;
        public float moveSpeedMax = 68f;
        [Tooltip("デモ領域端からの余白（ナビ領域や画面端へはみ出さない）")]
        public float areaPadding = 24f;
        [Tooltip("スライド面からのZオフセット（負＝カメラ側）")]
        public float localZOffset = -4f;

        [Header("Fallback & Status")]
        [Tooltip("Prefab未指定時のフォールバック用従来静止ターゲット")]
        public RectTransform[] targets;
        public TMP_Text statusText;
        public string hitSeKey = "success";

        private sealed class ActiveTarget
        {
            public GameObject go;
            public Vector2 localPos;
            public Vector2 velocity;
            public bool isHit;
        }

        private readonly List<ActiveTarget> spawnedTargets = new List<ActiveTarget>();
        private readonly List<GameObject> spawnedEffects = new List<GameObject>();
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
            ClearSpawnedObjects();
        }

        private void Update()
        {
            if (spawnedTargets.Count == 0 || demoAreaRect == null)
                return;

            Rect bounds = GetClampedLocalBounds();
            float dt = Time.deltaTime;

            for (int i = 0; i < spawnedTargets.Count; i++)
            {
                ActiveTarget t = spawnedTargets[i];
                if (t == null || t.isHit || t.go == null)
                    continue;

                t.localPos += t.velocity * dt;

                if (t.localPos.x < bounds.xMin)
                {
                    t.localPos.x = bounds.xMin;
                    t.velocity.x = Mathf.Abs(t.velocity.x);
                }
                else if (t.localPos.x > bounds.xMax)
                {
                    t.localPos.x = bounds.xMax;
                    t.velocity.x = -Mathf.Abs(t.velocity.x);
                }

                if (t.localPos.y < bounds.yMin)
                {
                    t.localPos.y = bounds.yMin;
                    t.velocity.y = Mathf.Abs(t.velocity.y);
                }
                else if (t.localPos.y > bounds.yMax)
                {
                    t.localPos.y = bounds.yMax;
                    t.velocity.y = -Mathf.Abs(t.velocity.y);
                }

                t.go.transform.localPosition = new Vector3(t.localPos.x, t.localPos.y, localZOffset);
                t.go.transform.Rotate(0f, 35f * dt, 20f * dt, Space.Self);
            }
        }

        public void ResetDemo()
        {
            ResolveReferences();
            Subscribe();
            ClearSpawnedObjects();

            if (goodTargetPrefab != null && demoAreaRect != null)
            {
                // 従来の静止フォールバックターゲットは隠す
                SetFallbackTargetsActive(false);
                SpawnMovingTargets();
            }
            else
            {
                // Prefab未設定時のみ従来フォールバックを利用
                SetFallbackTargetsActive(true);
            }

            RefreshStatus();
        }

        public void ExitDemo()
        {
            Unsubscribe();
            ClearSpawnedObjects();
        }

        private void SpawnMovingTargets()
        {
            Rect bounds = GetClampedLocalBounds();
            int count = Mathf.Clamp(targetCount, 1, 12);

            for (int i = 0; i < count; i++)
            {
                bool useBad = badTargetPrefab != null && badTargetRatio > 0f &&
                              i > 0 && ((float)i / count) >= (1f - badTargetRatio);
                GameObject prefab = useBad ? badTargetPrefab : goodTargetPrefab;

                GameObject instance = Instantiate(prefab, demoAreaRect, false);
                instance.name = useBad ? $"DemoBadTarget_{i + 1}" : $"DemoGoodTarget_{i + 1}";
                StripUnsafeGameComponents(instance);

                // グリッド＋ジッターで重なりにくく初期配置
                int cols = Mathf.CeilToInt(Mathf.Sqrt(count * 1.5f));
                int rows = Mathf.CeilToInt((float)count / cols);
                int col = i % cols;
                int row = i / cols;
                float u = (col + 0.5f) / cols;
                float v = (row + 0.5f) / rows;
                float x = Mathf.Lerp(bounds.xMin, bounds.xMax, u) + Random.Range(-14f, 14f);
                float y = Mathf.Lerp(bounds.yMin, bounds.yMax, v) + Random.Range(-10f, 10f);
                Vector2 startPos = new Vector2(
                    Mathf.Clamp(x, bounds.xMin, bounds.xMax),
                    Mathf.Clamp(y, bounds.yMin, bounds.yMax));

                instance.transform.localPosition = new Vector3(startPos.x, startPos.y, localZOffset);
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one * visualScale;
                instance.SetActive(true);

                float angle = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(moveSpeedMin, moveSpeedMax);
                Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;

                spawnedTargets.Add(new ActiveTarget
                {
                    go = instance,
                    localPos = startPos,
                    velocity = vel,
                    isHit = false
                });
            }
        }

        private static void StripUnsafeGameComponents(GameObject root)
        {
            // 元ゲーム側のスコア・Destroy・移動Tween・物理コンポーネントを除去して二重発火や副作用を防ぐ
            GrabbableDestroyer[] destroyers = root.GetComponentsInChildren<GrabbableDestroyer>(true);
            for (int i = 0; i < destroyers.Length; i++) Destroy(destroyers[i]);

            TargetObject[] movers = root.GetComponentsInChildren<TargetObject>(true);
            for (int i = 0; i < movers.Length; i++) Destroy(movers[i]);

            Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++) Destroy(rbs[i]);

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled || !data.isTracked || UIInteractionLock.IsLocked)
                return;

            if (spawnedTargets.Count > 0 && demoAreaRect != null)
            {
                if (!TryWorldToLocal(data.position, demoAreaRect, out Vector2 handLocal))
                    return;

                ActiveTarget bestTarget = null;
                float bestDistSq = hitRadius * hitRadius;

                for (int i = 0; i < spawnedTargets.Count; i++)
                {
                    ActiveTarget t = spawnedTargets[i];
                    if (t == null || t.isHit || t.go == null)
                        continue;

                    float distSq = (t.localPos - handLocal).sqrMagnitude;
                    if (distSq <= bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestTarget = t;
                    }
                }

                if (bestTarget != null)
                {
                    bestTarget.isHit = true;
                    Vector3 worldPos = bestTarget.go.transform.position;
                    bestTarget.go.SetActive(false);

                    SpawnHitEffect(worldPos);
                    PlayHitSe();
                    RefreshStatus();
                }
                return;
            }

            // フォールバック静止ターゲット判定
            if (targets == null)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                RectTransform target = targets[i];
                if (target == null || !target.gameObject.activeInHierarchy)
                    continue;

                if (TryWorldToLocal(data.position, target, out Vector2 lp) && target.rect.Contains(lp))
                {
                    target.gameObject.SetActive(false);
                    PlayHitSe();
                    RefreshStatus();
                    break;
                }
            }
        }

        private void SpawnHitEffect(Vector3 worldPos)
        {
            if (hitEffectPrefab == null)
                return;

            GameObject fx = Instantiate(hitEffectPrefab, worldPos, Quaternion.identity);
            spawnedEffects.Add(fx);
            Destroy(fx, 1.5f);
        }

        private void PlayHitSe()
        {
            if (SoundManager.Instance != null && !string.IsNullOrEmpty(hitSeKey))
            {
                SoundManager.Instance.PlaySE(hitSeKey);
            }
        }

        private void ClearSpawnedObjects()
        {
            for (int i = 0; i < spawnedTargets.Count; i++)
            {
                if (spawnedTargets[i] != null && spawnedTargets[i].go != null)
                    Destroy(spawnedTargets[i].go);
            }
            spawnedTargets.Clear();

            for (int i = 0; i < spawnedEffects.Count; i++)
            {
                if (spawnedEffects[i] != null)
                    Destroy(spawnedEffects[i]);
            }
            spawnedEffects.Clear();
        }

        private void SetFallbackTargetsActive(bool active)
        {
            if (targets == null)
                return;

            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] != null)
                    targets[i].gameObject.SetActive(active);
            }
        }

        private Rect GetClampedLocalBounds()
        {
            Rect r = demoAreaRect.rect;
            float padX = Mathf.Min(areaPadding, r.width * 0.25f);
            float padY = Mathf.Min(areaPadding, r.height * 0.25f);
            return Rect.MinMaxRect(r.xMin + padX, r.yMin + padY + 14f, r.xMax - padX, r.yMax - padY);
        }

        private void RefreshStatus()
        {
            if (statusText == null)
                return;

            statusText.color = new Color(0.10f, 0.12f, 0.16f, 1f);

            int total;
            int remaining = 0;

            if (spawnedTargets.Count > 0)
            {
                total = spawnedTargets.Count;
                for (int i = 0; i < spawnedTargets.Count; i++)
                {
                    if (spawnedTargets[i] != null && !spawnedTargets[i].isHit)
                        remaining++;
                }
            }
            else
            {
                total = targets != null ? targets.Length : 0;
                if (targets != null)
                {
                    for (int i = 0; i < targets.Length; i++)
                    {
                        if (targets[i] != null && targets[i].gameObject.activeSelf)
                            remaining++;
                    }
                }
            }

            statusText.text = remaining > 0
                ? $"残りターゲット: {remaining} / {total}（両手でGrab）"
                : "すべて選択完了！";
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
            if (demoAreaRect == null)
                demoAreaRect = GetComponent<RectTransform>();
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
        }
    }
}
