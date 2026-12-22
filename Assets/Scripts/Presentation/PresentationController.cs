using System;
using System.Collections.Generic;
using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Kalmia.Presentation
{
    [Serializable]
    public class PresentationPage
    {
        [Tooltip("ページ識別用タイトル（画像未指定時のプレースホルダー表示にも使用）")]
        public string title;
        public Sprite image;
        public GameObject[] activeObjects;
        public UnityEvent onEnter;
        public UnityEvent onExit;
    }

    /// <summary>
    /// 卒業研究発表用11ページインタラクティブスライドの統括コントローラ。
    /// 背景PNG表示、ページライフサイクル（onExit/onEnter）、手別KISナビゲーション、
    /// キーボード退避（PageDown/PageUp/Home）を管理する。
    /// </summary>
    public class PresentationController : MonoBehaviour
    {
        [Header("Slide Pages")]
        public PresentationPage[] pages = Array.Empty<PresentationPage>();

        [Header("UI References")]
        public Image slideImage;
        public TMP_Text pageCounter;
        [Tooltip("画像未指定時にページタイトルと番号を表示する任意テキスト")]
        public TMP_Text placeholderLabel;
        public RectTransform previousRect;
        public RectTransform nextRect;
        public Canvas slideCanvas;

        [Header("KIS References")]
        public UnityUIOutputAdapter kisAdapter;
        public KISManager kisManager;

        [Header("Optional Integrations")]
        public KanaKeyboardPresenter kanaPresenter;
        public CommonAppLauncher launcher;

        [Header("Navigation Settings")]
        [Tooltip("ページ送り共通クールダウン（秒、unscaledTime）")]
        public float cooldown = 0.35f;
        [Tooltip("右手（およびマウス）のGrabのみでナビ送りするページ番号（0始まり。既定はP01=0）")]
        public int[] rightHandOnlyPages = { 0 };
        [Tooltip("ナビボタンのヒット判定に足す余白（Canvasローカル単位）")]
        public float navHitPadding = 12f;
        [Tooltip("ONにするとナビ判定が拒否された理由をConsoleへ出力します")]
        public bool enableNavigationDiagnosticLogs = false;

        private int currentPageIndex = -1;
        private float lastNavigationUnscaledTime = -999f;
        private bool subscribed;
        private bool emptyPagesWarningLogged;

        private readonly Dictionary<KISHand, HandNavState> handNavStates = new Dictionary<KISHand, HandNavState>
        {
            { KISHand.Left, new HandNavState() },
            { KISHand.Right, new HandNavState() },
            { KISHand.Mouse, new HandNavState() }
        };

        private sealed class HandNavState
        {
            public bool wasTracked;
            public bool armedForGrab;
            public bool consumedCurrentGrab;
        }

        public int CurrentPageIndex => currentPageIndex;
        public int PageCount => pages != null ? pages.Length : 0;

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeEvents();
            ResetHandArmingStates();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            ExitCurrentPageIfNeeded();
        }

        private void Update()
        {
            UpdateHandArmingStates();
            HandleKeyboardNavigation();
        }

        /// <summary>
        /// CommonAppLauncher.LaunchApp() からリフレクションで呼ばれる起動エントリ。
        /// </summary>
        public void StartApp()
        {
            ResolveReferences();
            SubscribeEvents();
            ResetHandArmingStates();
            lastNavigationUnscaledTime = Time.unscaledTime;

            if (pages == null || pages.Length == 0)
            {
                if (!emptyPagesWarningLogged)
                {
                    emptyPagesWarningLogged = true;
                    Debug.LogWarning("[PresentationController] pages が空のためスライドを開始できません。", this);
                }
                return;
            }

            if (kanaPresenter != null && kanaPresenter.IsShown)
            {
                kanaPresenter.Hide();
            }

            currentPageIndex = -1;
            DeactivateAllPageObjects();
            ShowPage(0);
        }

        public void NextPage()
        {
            if (pages == null || pages.Length == 0)
                return;

            if (currentPageIndex < 0)
            {
                ShowPage(0);
                return;
            }

            if (currentPageIndex >= pages.Length - 1)
                return;

            ShowPage(currentPageIndex + 1);
        }

        public void PreviousPage()
        {
            if (pages == null || pages.Length == 0)
                return;

            if (currentPageIndex <= 0)
                return;

            ShowPage(currentPageIndex - 1);
        }

        public void ShowPage(int index)
        {
            if (pages == null || pages.Length == 0)
                return;

            if (index < 0 || index >= pages.Length)
                return;

            if (index == currentPageIndex)
                return;

            PresentationPage previousPage = (currentPageIndex >= 0 && currentPageIndex < pages.Length)
                ? pages[currentPageIndex]
                : null;
            PresentationPage nextPage = pages[index];

            // 1. 前ページの終了処理（文字盤の退避→onExit→固有UI非表示）
            if (kanaPresenter != null && kanaPresenter.IsShown)
            {
                kanaPresenter.Hide();
            }

            if (previousPage != null)
            {
                previousPage.onExit?.Invoke();
                SetPageObjectsActive(previousPage, false, nextPage);
            }

            currentPageIndex = index;

            // 2. 背景画像とページ番号の更新
            UpdateSlideVisuals(nextPage, index);

            // 3. 新ページの固有UI表示→onEnter
            if (nextPage != null)
            {
                SetPageObjectsActive(nextPage, true, null);
                nextPage.onEnter?.Invoke();
            }
        }

        public void ResetPresentation()
        {
            if (pages == null || pages.Length == 0)
                return;

            ExitCurrentPageIfNeeded();
            DeactivateAllPageObjects();
            ShowPage(0);
        }

        /// <summary>
        /// P11の終了ボタンなどから呼び出し、現在ページを安全に閉じて通常UIへ戻る。
        /// </summary>
        public void ClosePresentation()
        {
            ExitCurrentPageIfNeeded();
            if (launcher != null)
            {
                launcher.CloseApp();
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private void ExitCurrentPageIfNeeded()
        {
            if (kanaPresenter != null && kanaPresenter.IsShown)
            {
                kanaPresenter.Hide();
            }

            if (pages != null && currentPageIndex >= 0 && currentPageIndex < pages.Length)
            {
                PresentationPage current = pages[currentPageIndex];
                currentPageIndex = -1;
                current?.onExit?.Invoke();
                SetPageObjectsActive(current, false, null);
            }
            else
            {
                currentPageIndex = -1;
            }
        }

        private void UpdateSlideVisuals(PresentationPage page, int index)
        {
            if (pageCounter != null)
            {
                int total = pages != null ? pages.Length : 0;
                pageCounter.text = $"{index + 1} / {total}";
            }

            bool hasSprite = page != null && page.image != null;
            if (slideImage != null)
            {
                slideImage.sprite = hasSprite ? page.image : null;
                slideImage.preserveAspect = true;
                slideImage.raycastTarget = false;
                slideImage.color = hasSprite ? Color.white : new Color(0.11f, 0.14f, 0.20f, 0.95f);
            }

            if (placeholderLabel != null)
            {
                placeholderLabel.gameObject.SetActive(!hasSprite);
                if (!hasSprite)
                {
                    string pageTitle = page != null && !string.IsNullOrWhiteSpace(page.title)
                        ? page.title
                        : $"Slide {index + 1:00}";
                    placeholderLabel.text = $"[仮スライド {index + 1:00}]\n{pageTitle}\n<size=60%>PNG未割当（InspectorでSpriteを設定）</size>";
                    Debug.Log($"[PresentationController] Page {index + 1} ({pageTitle}) のSpriteが未指定のためプレースホルダー表示で続行します。", this);
                }
            }
        }

        private void HandleKeyboardNavigation()
        {
            // キーボード退避は UIInteractionLock 中でも許可する（F4/F5/F6/F7・Space・矢印キーは奪わない）
            if (Input.GetKeyDown(KeyCode.PageDown))
            {
                ForceHideKeyboardIfShown();
                NextPage();
                lastNavigationUnscaledTime = Time.unscaledTime;
            }
            else if (Input.GetKeyDown(KeyCode.PageUp))
            {
                ForceHideKeyboardIfShown();
                PreviousPage();
                lastNavigationUnscaledTime = Time.unscaledTime;
            }
            else if (Input.GetKeyDown(KeyCode.Home))
            {
                ForceHideKeyboardIfShown();
                ShowPage(0);
                lastNavigationUnscaledTime = Time.unscaledTime;
            }
        }

        private void ForceHideKeyboardIfShown()
        {
            if (kanaPresenter != null && kanaPresenter.IsShown)
            {
                kanaPresenter.Hide();
            }
        }

        private void UpdateHandArmingStates()
        {
            if (kisManager == null)
                return;

            UpdateSingleHandArming(KISHand.Left);
            UpdateSingleHandArming(KISHand.Right);
            UpdateSingleHandArming(KISHand.Mouse);
        }

        private void UpdateSingleHandArming(KISHand hand)
        {
            if (!handNavStates.TryGetValue(hand, out HandNavState navState))
                return;

            if (!kisManager.TryGetHandState(hand, out KISHandState state) || !state.isTracked)
            {
                navState.wasTracked = false;
                navState.armedForGrab = false;
                navState.consumedCurrentGrab = false;
                return;
            }

            if (!navState.wasTracked)
            {
                // 追跡復帰直後は、一度開いていることを確認してから有効化する
                navState.wasTracked = true;
                navState.armedForGrab = !state.isGrabbing;
                navState.consumedCurrentGrab = state.isGrabbing;
                return;
            }

            if (!state.isGrabbing)
            {
                navState.armedForGrab = true;
                navState.consumedCurrentGrab = false;
            }
        }

        private void ResetHandArmingStates()
        {
            foreach (KeyValuePair<KISHand, HandNavState> kv in handNavStates)
            {
                kv.Value.wasTracked = false;
                kv.Value.armedForGrab = false;
                kv.Value.consumedCurrentGrab = false;
            }

            // 起動時に既に握っている手は、一度開くまで無効にする
            if (kisManager != null)
            {
                UpdateHandArmingStates();
            }
        }

        private void HandleGrabWithHand(HandData data)
        {
            if (!isActiveAndEnabled)
                return;

            // 文字盤表示中などUIロック中は身体ナビ無効
            if (UIInteractionLock.IsLocked)
            {
                LogNavDiag($"Grab ignored (UIInteractionLock.IsLocked, hand={data.hand}, page={currentPageIndex})");
                return;
            }

            if (!data.isTracked)
            {
                LogNavDiag($"Grab ignored (untracked, hand={data.hand}, page={currentPageIndex})");
                return;
            }

            // P01など左手リング回転ページは左手をナビに使わない（右手・マウスのみ許可）
            if (data.hand == KISHand.Left && IsRightHandOnlyPage(currentPageIndex))
            {
                LogNavDiag($"Grab ignored (left hand excluded on page={currentPageIndex})");
                return;
            }

            if (!handNavStates.TryGetValue(data.hand, out HandNavState navState))
                return;

            // KISManager.Update() が PresentationController.Update() より先に走った場合でも、
            // 直前に未追跡→新規Grabでなければ、ここでarming状態を確認する
            if (!navState.armedForGrab || navState.consumedCurrentGrab)
            {
                LogNavDiag($"Grab ignored (armed={navState.armedForGrab}, consumed={navState.consumedCurrentGrab}, hand={data.hand}, page={currentPageIndex})");
                return;
            }

            // 共通クールダウン（unscaledTime）
            if (Time.unscaledTime - lastNavigationUnscaledTime < cooldown)
            {
                LogNavDiag($"Grab ignored (cooldown, hand={data.hand}, page={currentPageIndex})");
                return;
            }

            bool hitNext = IsWorldPositionInRect(data.position, nextRect, navHitPadding);
            bool hitPrev = !hitNext && IsWorldPositionInRect(data.position, previousRect, navHitPadding);

            if (!hitNext && !hitPrev)
            {
                LogNavDiag($"Grab ignored (outside nav rects, hand={data.hand}, pos={data.position}, page={currentPageIndex})");
                return;
            }

            navState.consumedCurrentGrab = true;
            navState.armedForGrab = false;
            lastNavigationUnscaledTime = Time.unscaledTime;

            if (hitNext)
                NextPage();
            else
                PreviousPage();
        }

        private void LogNavDiag(string message)
        {
            if (enableNavigationDiagnosticLogs)
                Debug.Log($"[PresentationNav] {message}", this);
        }

        private void HandleReleaseWithHand(HandData data)
        {
            if (!handNavStates.TryGetValue(data.hand, out HandNavState navState))
                return;

            navState.consumedCurrentGrab = false;
            if (data.isTracked)
            {
                navState.wasTracked = true;
                navState.armedForGrab = true;
            }
        }

        private bool IsRightHandOnlyPage(int pageIndex)
        {
            if (rightHandOnlyPages == null)
                return false;

            for (int i = 0; i < rightHandOnlyPages.Length; i++)
            {
                if (rightHandOnlyPages[i] == pageIndex)
                    return true;
            }

            return false;
        }

        private bool IsWorldPositionInRect(Vector3 worldPosition, RectTransform targetRect, float padding = 0f)
        {
            if (targetRect == null || !targetRect.gameObject.activeInHierarchy)
                return false;

            Rect expandedRect = targetRect.rect;
            if (padding > 0f)
            {
                expandedRect.xMin -= padding;
                expandedRect.xMax += padding;
                expandedRect.yMin -= padding;
                expandedRect.yMax += padding;
            }

            if (slideCanvas == null || slideCanvas.renderMode == RenderMode.WorldSpace)
            {
                Vector3 local = targetRect.InverseTransformPoint(worldPosition);
                return expandedRect.Contains(new Vector2(local.x, local.y));
            }

            Camera cam = slideCanvas.worldCamera != null ? slideCanvas.worldCamera : Camera.main;
            if (cam == null)
                return false;

            Vector2 screenPos = cam.WorldToScreenPoint(worldPosition);
            Camera eventCam = slideCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(targetRect, screenPos, eventCam, out Vector2 localPoint)
                && expandedRect.Contains(localPoint);
        }

        private void DeactivateAllPageObjects()
        {
            if (pages == null)
                return;

            for (int i = 0; i < pages.Length; i++)
            {
                SetPageObjectsActive(pages[i], false, null);
            }
        }

        private static void SetPageObjectsActive(PresentationPage page, bool active, PresentationPage keepIfSharedWith)
        {
            if (page == null || page.activeObjects == null)
                return;

            for (int i = 0; i < page.activeObjects.Length; i++)
            {
                GameObject obj = page.activeObjects[i];
                if (obj == null)
                    continue;

                if (!active && keepIfSharedWith != null && ContainsObject(keepIfSharedWith.activeObjects, obj))
                    continue;

                if (obj.activeSelf != active)
                    obj.SetActive(active);
            }
        }

        private static bool ContainsObject(GameObject[] list, GameObject target)
        {
            if (list == null || target == null)
                return false;

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == target)
                    return true;
            }

            return false;
        }

        private void SubscribeEvents()
        {
            if (subscribed)
                return;

            if (kisAdapter != null)
            {
                kisAdapter.OnGrabDetectedWithHand += HandleGrabWithHand;
                kisAdapter.OnReleaseDetectedWithHand += HandleReleaseWithHand;
            }
            if (kisManager != null)
            {
                kisManager.OnHandStateUpdated += HandleHandStateUpdated;
            }
            subscribed = kisAdapter != null || kisManager != null;
        }

        private void UnsubscribeEvents()
        {
            if (!subscribed)
                return;

            if (kisAdapter != null)
            {
                kisAdapter.OnGrabDetectedWithHand -= HandleGrabWithHand;
                kisAdapter.OnReleaseDetectedWithHand -= HandleReleaseWithHand;
            }
            if (kisManager != null)
            {
                kisManager.OnHandStateUpdated -= HandleHandStateUpdated;
            }
            subscribed = false;
        }

        private void HandleHandStateUpdated(KISHandState state)
        {
            if (!handNavStates.TryGetValue(state.hand, out HandNavState navState))
                return;

            if (!state.isTracked)
            {
                navState.wasTracked = false;
                navState.armedForGrab = false;
                navState.consumedCurrentGrab = false;
                return;
            }

            if (!navState.wasTracked)
            {
                navState.wasTracked = true;
                navState.armedForGrab = !state.isGrabbing;
                navState.consumedCurrentGrab = state.isGrabbing;
                return;
            }

            if (!state.isGrabbing)
            {
                navState.armedForGrab = true;
                navState.consumedCurrentGrab = false;
            }
        }

        private void ResolveReferences()
        {
            if (slideCanvas == null)
                slideCanvas = GetComponentInParent<Canvas>();
            if (kisAdapter == null)
                kisAdapter = FindObjectOfType<UnityUIOutputAdapter>(true);
            if (kisManager == null)
                kisManager = FindObjectOfType<KISManager>(true);
        }
    }
}
