using System;
using System.IO;
using KIS.Core;
using KIS.Output;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Kalmia.Presentation.Editor
{
    /// <summary>
    /// KIS DEV.unity に卒業研究発表用インタラクティブスライド（Presentation アプリ）を
    /// 既存アプリ・元RingUI・元Scratcher・元TextInputを破壊せずに一括構築するEditorツール。
    /// </summary>
    public static class PresentationSceneSetupEditor
    {
        private const string PresentationAssetRoot = "Assets/Presentation";
        private const string PresentationMaterialsDir = "Assets/Presentation/Materials";
        private const string PresentationSpritesDir = "Assets/Textures/Presentation";

        private const string SourceScratchMatPath = "Assets/Scripts/Kalmia(mediapipe)/kalmiaCopy/ScratchMaterialold.mat";
        private const string SourceScratchRtPath = "Assets/Scripts/Kalmia(mediapipe)/kalmiaCopy/ScratchMaskRT.renderTexture";
        private const string DestScratchMatPath = PresentationMaterialsDir + "/PresentationScratchMaterial.mat";
        private const string DestScratchRtPath = PresentationMaterialsDir + "/PresentationScratchMaskRT.renderTexture";

        private const float SlideWidth = 480f;
        private const float SlideHeight = 360f;
        private const float PngWidth = 1600f;
        private const float PngHeight = 1200f;

        private static readonly string[] SlideTitles =
        {
            "01. PROJECT:KALMIA / 目次",
            "02. 研究背景と目的",
            "03. 開発経緯（Scratcher）",
            "04. Kalmia Input System",
            "05. 展示で得られた課題と改善",
            "06. Dual Aim Shooting",
            "07. Block Sorting",
            "08. Fluid Slime",
            "09. 非接触文字入力の設計",
            "10. 非接触文字入力の実演",
            "11. まとめ"
        };

        private static readonly string[] TocLabels =
        {
            "研究背景",
            "開発経緯",
            "入力システム",
            "展示と改善",
            "実装コンテンツ",
            "文字入力",
            "まとめ"
        };

        private const string GoodTargetPrefabPath = "Assets/Scripts/Dual Aim Shooting/Target - Copy.prefab";
        private const string BadTargetPrefabPath = "Assets/Scripts/Dual Aim Shooting/Target 1 - Copy.prefab";
        private const string DestroyEffectPrefabPath = "Assets/Prefabs/DestroyEffect.prefab";
        private const string SortSpherePrefabPath = "Assets/Scripts/SortSphere/Sphere.prefab";
        private const string SortCubePrefabPath = "Assets/Scripts/SortSphere/Cube.prefab";

        /// <summary>
        /// 既存 KIS DEV.unity の PresentationLauncher（手動割当済みの11枚Spriteや配置）を保持したまま、
        /// 本番直前の不具合修正・見た目改善だけを差分適用する（冪等・PlayMode実行禁止）。
        /// </summary>
        [MenuItem("Tools/Kalmia/Presentation/Apply Runtime Fixes")]
        public static void ApplyRuntimeFixesToCurrentScene()
        {
            if (Application.isPlaying)
            {
                EditorUtility.DisplayDialog("Apply Runtime Fixes", "Play Mode 中は実行できません。停止してから実行してください。", "OK");
                return;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                EditorUtility.DisplayDialog("Apply Runtime Fixes", "有効なシーンが開かれていません。KIS DEV.unity を開いて実行してください。", "OK");
                return;
            }

            PresentationController controller = UnityEngine.Object.FindObjectOfType<PresentationController>(true);
            if (controller == null)
            {
                EditorUtility.DisplayDialog("Apply Runtime Fixes", "シーン内に PresentationController が見つかりません。", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Presentation Runtime Fixes");

            Transform launcherTf = controller.transform.parent;
            Transform slideFrame = controller.transform.Find("SlideFrame");
            KISManager kisManager = UnityEngine.Object.FindObjectOfType<KISManager>(true);
            UnityUIOutputAdapter kisAdapter = UnityEngine.Object.FindObjectOfType<UnityUIOutputAdapter>(true);
            Canvas mainCanvas = controller.slideCanvas != null ? controller.slideCanvas : controller.GetComponentInParent<Canvas>();

            // 1.1 共通ナビゲーション（< / >、richText無効、ページ番号は黒系、最前面配置）
            Undo.RecordObject(controller, "Update PresentationController Settings");
            controller.navHitPadding = 12f;
            if (slideFrame != null)
            {
                Transform navTf = slideFrame.Find("Navigation");
                if (navTf != null)
                {
                    navTf.SetAsLastSibling();
                    UpdateNavButtonLabel(navTf.Find("Previous"), "<");
                    UpdateNavButtonLabel(navTf.Find("Next"), ">");
                }
            }
            if (controller.pageCounter != null)
            {
                Undo.RecordObject(controller.pageCounter, "Update PageCounter Color");
                controller.pageCounter.color = new Color(0.10f, 0.12f, 0.16f, 1f);
                controller.pageCounter.richText = false;
                EditorUtility.SetDirty(controller.pageCounter);
            }

            // 1.2 P01 目次リングの簡素化（アイコンImage非表示、黒文字中央揃え7項目）
            PresentationRingTocHelper tocHelper = controller.GetComponentInChildren<PresentationRingTocHelper>(true);
            if (tocHelper != null)
            {
                RingUIController ringCtrl = tocHelper.GetComponent<RingUIController>();
                if (ringCtrl != null && ringCtrl.appIcons != null)
                {
                    for (int i = 0; i < ringCtrl.appIcons.Length && i < TocLabels.Length; i++)
                    {
                        RectTransform iconRt = ringCtrl.appIcons[i];
                        if (iconRt == null) continue;

                        Image iconImg = iconRt.GetComponent<Image>();
                        if (iconImg != null)
                        {
                            Undo.RecordObject(iconImg, "Hide TOC Icon Image");
                            iconImg.enabled = false;
                            EditorUtility.SetDirty(iconImg);
                        }

                        TMP_Text label = iconRt.GetComponentInChildren<TMP_Text>(true);
                        if (label != null)
                        {
                            Undo.RecordObject(label, "Style TOC Label");
                            Undo.RecordObject(label.rectTransform, "Center TOC Label");
                            label.text = TocLabels[i];
                            label.color = Color.black;
                            label.alignment = TextAlignmentOptions.Center;
                            label.fontSize = 13.5f;
                            label.enableWordWrapping = true;
                            label.richText = false;
                            label.rectTransform.anchoredPosition = Vector2.zero;
                            label.rectTransform.sizeDelta = new Vector2(108f, 42f);
                            EditorUtility.SetDirty(label);
                        }
                    }
                }
            }

            // 2. P03 Scratcher の廃止（pages[2].image のSpriteは保持）
            if (controller.pages != null && controller.pages.Length > 2 && controller.pages[2] != null)
            {
                PresentationPage p03 = controller.pages[2];
                RemovePersistentListenersByTargetType<PresentationScratcherHelper>(p03.onEnter);
                RemovePersistentListenersByTargetType<PresentationScratcherHelper>(p03.onExit);
                p03.activeObjects = Array.Empty<GameObject>();
            }
            if (slideFrame != null)
            {
                Transform p03Controls = slideFrame.Find("P03_Controls");
                if (p03Controls != null)
                {
                    Undo.RecordObject(p03Controls.gameObject, "Disable P03_Controls");
                    p03Controls.gameObject.SetActive(false);
                }
            }
            if (launcherTf != null)
            {
                Transform p03Root = launcherTf.Find("P03_ScratchRoot");
                if (p03Root != null)
                {
                    Undo.RecordObject(p03Root.gameObject, "Disable P03_ScratchRoot");
                    p03Root.gameObject.SetActive(false);
                }
                Transform p03Helper = launcherTf.Find("P03_ScratcherHelper");
                if (p03Helper != null)
                {
                    Undo.RecordObject(p03Helper.gameObject, "Disable P03_ScratcherHelper");
                    p03Helper.gameObject.SetActive(false);
                }
            }

            // 3. P10 文字入力の方式切替修正（standaloneWithoutEvaluation + KISInputAdapter再接続）とハンド最前面化
            GameObject cursorGroupGo = launcherTf != null && launcherTf.Find("PresentationCursorGroup") != null
                ? launcherTf.Find("PresentationCursorGroup").gameObject
                : null;
            if (cursorGroupGo != null)
            {
                SpriteRenderer[] renderers = cursorGroupGo.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                    {
                        Undo.RecordObject(renderers[i], "Raise Presentation Cursor SortingOrder");
                        renderers[i].sortingOrder = 50;
                        EditorUtility.SetDirty(renderers[i]);
                    }
                }
            }

            Transform p10KbTf = controller.transform.Find("P10_KanaKeyboard");
            if (p10KbTf != null)
            {
                // World Z = -9.1(Canvas) + 4(AppData) - 2(Window) - 1.5 = -8.6（カーソル -9.1 より奥、スライド -7.1 より手前）
                Undo.RecordObject(p10KbTf, "Adjust P10_KanaKeyboard Z");
                Vector3 lp = p10KbTf.localPosition;
                p10KbTf.localPosition = new Vector3(lp.x, lp.y, -1.5f);

                PresentationTextInputHelper textHelper = p10KbTf.GetComponent<PresentationTextInputHelper>();
                if (textHelper != null)
                {
                    Undo.RecordObject(textHelper, "Wire CursorGroup to P10 Helper");
                    textHelper.presentationCursorGroup = cursorGroupGo;
                    EditorUtility.SetDirty(textHelper);
                }

                KanaKeyboardPresenter p10Presenter = p10KbTf.GetComponentInChildren<KanaKeyboardPresenter>(true);
                KanaRingController p10RingCtrl = p10KbTf.GetComponentInChildren<KanaRingController>(true);
                KanaRingLayout p10RingLayout = p10KbTf.GetComponentInChildren<KanaRingLayout>(true);
                KanaTextInputModeSwitcherView p10Switcher = p10KbTf.GetComponentInChildren<KanaTextInputModeSwitcherView>(true);
                if (p10Switcher != null)
                {
                    KanaEvaluationKISInputAdapter p10KisInputAdapter = p10Switcher.GetComponent<KanaEvaluationKISInputAdapter>();
                    if (p10KisInputAdapter != null)
                    {
                        Undo.RecordObject(p10KisInputAdapter, "Rewire P10 KanaEvaluationKISInputAdapter");
                        SerializedObject adapterSo = new SerializedObject(p10KisInputAdapter);
                        SetObjectPropIfExists(adapterSo, "kisAdapter", kisAdapter);
                        SetObjectPropIfExists(adapterSo, "kisManager", kisManager);
                        SetObjectPropIfExists(adapterSo, "keyboardPresenter", p10Presenter);
                        SetObjectPropIfExists(adapterSo, "ringController", p10RingCtrl);
                        adapterSo.ApplyModifiedProperties();
                        EditorUtility.SetDirty(p10KisInputAdapter);
                    }

                    Undo.RecordObject(p10Switcher, "Configure P10 ModeSwitcher Standalone");
                    SerializedObject swSo = new SerializedObject(p10Switcher);
                    SetObjectPropIfExists(swSo, "ringController", p10RingCtrl);
                    SetObjectPropIfExists(swSo, "ringLayout", p10RingLayout);
                    SetObjectPropIfExists(swSo, "keyboardPresenter", p10Presenter);
                    SetObjectPropIfExists(swSo, "evaluationController", null);
                    SetObjectPropIfExists(swSo, "evaluationView", null);
                    SetObjectPropIfExists(swSo, "kisInputAdapter", p10KisInputAdapter);
                    SetObjectPropIfExists(swSo, "targetCanvas", mainCanvas);
                    SerializedProperty standaloneProp = swSo.FindProperty("standaloneWithoutEvaluation");
                    if (standaloneProp != null) standaloneProp.boolValue = true;
                    swSo.ApplyModifiedProperties();
                    EditorUtility.SetDirty(p10Switcher);
                }
            }

            // 4. P06 Dual Aim（元Prefab参照接続・ステータス黒系）
            PresentationTargetDemo p06Demo = controller.GetComponentInChildren<PresentationTargetDemo>(true);
            if (p06Demo != null)
            {
                Undo.RecordObject(p06Demo, "Configure P06 Prefabs");
                p06Demo.demoAreaRect = p06Demo.GetComponent<RectTransform>();
                p06Demo.goodTargetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GoodTargetPrefabPath);
                p06Demo.badTargetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BadTargetPrefabPath);
                p06Demo.hitEffectPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DestroyEffectPrefabPath);
                p06Demo.targetCount = 6;
                if (p06Demo.statusText != null)
                {
                    Undo.RecordObject(p06Demo.statusText, "Style P06 StatusText");
                    p06Demo.statusText.color = new Color(0.10f, 0.12f, 0.16f, 1f);
                    EditorUtility.SetDirty(p06Demo.statusText);
                }
                EditorUtility.SetDirty(p06Demo);
            }

            // 5. P07 Block Sorting（元Sphere/Cube Prefab参照接続・上部枠配置・ステータス黒系）
            PresentationSortDemo p07Demo = controller.GetComponentInChildren<PresentationSortDemo>(true);
            if (p07Demo != null)
            {
                Undo.RecordObject(p07Demo, "Configure P07 Prefabs");
                p07Demo.demoAreaRect = p07Demo.GetComponent<RectTransform>();
                p07Demo.spherePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SortSpherePrefabPath);
                p07Demo.cubePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SortCubePrefabPath);
                p07Demo.countPerShape = 2;
                if (p07Demo.zones != null)
                {
                    for (int i = 0; i < p07Demo.zones.Length; i++)
                    {
                        PresentationSortDemo.SortZone z = p07Demo.zones[i];
                        if (z != null && z.zoneRect != null)
                        {
                            Undo.RecordObject(z.zoneRect, "Reposition P07 Zone To Top");
                            float x = z.acceptedShape == PresentationSortDemo.ShapeKind.Circle ? -110f : 110f;
                            z.zoneRect.anchoredPosition = new Vector2(x, 42f);
                            z.zoneRect.sizeDelta = new Vector2(112f, 76f);
                        }
                    }
                }
                if (p07Demo.statusText != null)
                {
                    Undo.RecordObject(p07Demo.statusText, "Style P07 StatusText");
                    p07Demo.statusText.color = new Color(0.10f, 0.12f, 0.16f, 1f);
                    p07Demo.statusText.rectTransform.anchoredPosition = new Vector2(0f, -84f);
                    EditorUtility.SetDirty(p07Demo.statusText);
                }
                EditorUtility.SetDirty(p07Demo);
            }

            // 6. P08 Fluid Slime（初期サイズ1.4倍設定）
            PresentationSlimeDemo p08Demo = controller.GetComponentInChildren<PresentationSlimeDemo>(true);
            if (p08Demo != null)
            {
                Undo.RecordObject(p08Demo, "Configure P08 Slime Radius Multiplier");
                p08Demo.demoRadiusMultiplier = 1.4f;
                EditorUtility.SetDirty(p08Demo);
            }

            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(activeScene);
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log("[PresentationSceneSetupEditor] Apply Runtime Fixes が完了しました（既存11ページのSprite割当・配置はすべて保持）。Ctrl+S でシーンを保存してください。");
        }

        private static void UpdateNavButtonLabel(Transform buttonTf, string newText)
        {
            if (buttonTf == null) return;
            TMP_Text label = buttonTf.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            Undo.RecordObject(label, $"Update Nav Label {newText}");
            label.richText = false;
            label.text = newText;
            label.fontSize = 14f;
            EditorUtility.SetDirty(label);
        }

        private static void RemovePersistentListenersByTargetType<T>(UnityEvent unityEvent) where T : UnityEngine.Object
        {
            if (unityEvent == null) return;
            for (int i = unityEvent.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                if (unityEvent.GetPersistentTarget(i) is T)
                {
                    UnityEventTools.RemovePersistentListener(unityEvent, i);
                }
            }
        }

        private static void SetObjectPropIfExists(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null) prop.objectReferenceValue = value;
        }

        [MenuItem("Tools/Kalmia/Presentation/Setup Presentation In KIS DEV")]
        public static void SetupPresentationInCurrentScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                EditorUtility.DisplayDialog("Presentation Setup", "有効なシーンが開かれていません。KIS DEV.unity を開いて実行してください。", "OK");
                return;
            }

            Canvas mainCanvas = FindSceneObjectByName<Canvas>("Canvas");
            Transform appData = FindSceneTransformByName("AppData");
            GameObject originalRingUI = FindSceneGameObjectByName("RingUI");
            GameObject originalUiCursorGroup = FindSceneGameObjectByName("UICursorGroup");
            KISManager kisManager = UnityEngine.Object.FindObjectOfType<KISManager>(true);
            UnityUIOutputAdapter kisAdapter = UnityEngine.Object.FindObjectOfType<UnityUIOutputAdapter>(true);
            HandIndicatorManager handIndicatorManager = UnityEngine.Object.FindObjectOfType<HandIndicatorManager>(true);

            if (mainCanvas == null || appData == null || originalRingUI == null || kisManager == null || kisAdapter == null)
            {
                EditorUtility.DisplayDialog(
                    "Presentation Setup",
                    "KIS DEV.unity の必須オブジェクト（Canvas / AppData / RingUI / KISManager / UnityUIOutputAdapter）が見つかりませんでした。\nKIS DEV.unity を開いた状態で実行してください。",
                    "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Setup Presentation App In KIS DEV");

            // 既存の PresentationLauncher があれば再構築のため削除（冪等性確保）
            Transform existingLauncher = appData.Find("PresentationLauncher");
            if (existingLauncher != null)
            {
                Undo.DestroyObjectImmediate(existingLauncher.gameObject);
            }

            TMP_FontAsset sharedFont = ResolveJapaneseFont();

            // 1. PresentationLauncher (CommonAppLauncher)
            GameObject launcherGo = new GameObject("PresentationLauncher", typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(launcherGo, "Create PresentationLauncher");
            launcherGo.transform.SetParent(appData, false);
            RectTransform launcherRt = launcherGo.GetComponent<RectTransform>();
            launcherRt.anchorMin = new Vector2(0.5f, 0.5f);
            launcherRt.anchorMax = new Vector2(0.5f, 0.5f);
            launcherRt.anchoredPosition = Vector2.zero;
            launcherRt.sizeDelta = new Vector2(100f, 100f);

            CommonAppLauncher launcher = Undo.AddComponent<CommonAppLauncher>(launcherGo);
            launcher.ringUI = originalRingUI;
            launcher.cursorManager = originalUiCursorGroup != null ? originalUiCursorGroup.GetComponent<PalmCursorManager>() : null;
            launcher.handIndicatorManager = handIndicatorManager;
            launcher.showHoldIndicator = true;

            // 2. PresentationCursorGroup（既存UICursorGroupを複製、初期Inactive）
            GameObject presentationCursorGroup = null;
            if (originalUiCursorGroup != null)
            {
                presentationCursorGroup = UnityEngine.Object.Instantiate(originalUiCursorGroup, launcherGo.transform, true);
                presentationCursorGroup.name = "PresentationCursorGroup";
                Undo.RegisterCreatedObjectUndo(presentationCursorGroup, "Create PresentationCursorGroup");
                presentationCursorGroup.SetActive(false);
                launcher.gameCursorGroup = presentationCursorGroup;
            }

            // 3. PresentationWindow（初期Inactive、PresentationController）
            GameObject windowGo = new GameObject("PresentationWindow", typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(windowGo, "Create PresentationWindow");
            windowGo.transform.SetParent(launcherGo.transform, false);
            RectTransform windowRt = windowGo.GetComponent<RectTransform>();
            windowRt.anchorMin = new Vector2(0.5f, 0.5f);
            windowRt.anchorMax = new Vector2(0.5f, 0.5f);
            windowRt.anchoredPosition = Vector2.zero;
            windowRt.localPosition = new Vector3(0f, 0f, -2f);
            windowRt.sizeDelta = new Vector2(SlideWidth, SlideHeight);
            windowRt.localScale = Vector3.one;

            PresentationController controller = Undo.AddComponent<PresentationController>(windowGo);
            controller.slideCanvas = mainCanvas;
            controller.kisAdapter = kisAdapter;
            controller.kisManager = kisManager;
            controller.launcher = launcher;
            controller.cooldown = 0.35f;
            controller.rightHandOnlyPages = new[] { 0 };

            launcher.gameWindow = windowGo;
            launcher.gameLogicScript = controller;
            launcher.closeButtonObject = null; // 途中誤爆防止のためP11終了ボタンからClosePresentation()を呼ぶ

            // 4. SlideFrame (4:3, 480x360)
            GameObject slideFrameGo = CreateUiObject("SlideFrame", windowGo.transform, Vector2.zero, new Vector2(SlideWidth, SlideHeight));

            // 4-1. Background Image (preserveAspect=true, raycastTarget=false)
            GameObject bgGo = CreateUiObject("Background", slideFrameGo.transform, Vector2.zero, new Vector2(SlideWidth, SlideHeight));
            Image bgImage = bgGo.AddComponent<Image>();
            bgImage.preserveAspect = true;
            bgImage.raycastTarget = false;
            bgImage.color = new Color(0.11f, 0.14f, 0.20f, 0.95f);
            controller.slideImage = bgImage;

            // 4-2. PlaceholderLabel（PNG未割当時に表示）
            TMP_Text placeholderText = CreateTmpText(
                "PlaceholderLabel",
                slideFrameGo.transform,
                new Vector2(0f, 115f),
                new Vector2(420f, 80f),
                "",
                18f,
                TextAlignmentOptions.Center,
                sharedFont,
                Color.white);
            controller.placeholderLabel = placeholderText;

            // 5. 各ページ専用オブジェクト構築
            // P01: Ring TOC（既存RingUI複製、7項目、イベント無効化）
            PresentationRingTocHelper p01RingToc = BuildP01RingToc(originalRingUI, slideFrameGo.transform, sharedFont);

            // P03: Scratcher（既存Kalmiasystem-core複製、専用RT/マテリアル、World座標維持）
            PresentationScratcherHelper p03Scratcher = BuildP03Scratcher(launcherGo.transform, presentationCursorGroup);
            GameObject p03Controls = BuildP03RevealButton(slideFrameGo.transform, kisAdapter, mainCanvas, p03Scratcher, sharedFont);

            // P04: KIS Intent Demo（右側 x=850~1520, y=250~1000）
            PresentationIntentDemo p04Intent = BuildP04IntentDemo(slideFrameGo.transform, kisManager, kisAdapter, sharedFont);

            // P06: Dual Aim Demo（中央実演域 x=150~1450, y=380~1000）
            PresentationTargetDemo p06Target = BuildP06TargetDemo(slideFrameGo.transform, kisAdapter, mainCanvas, sharedFont);

            // P07: Block Sorting Demo（中央実演域）
            PresentationSortDemo p07Sort = BuildP07SortDemo(slideFrameGo.transform, kisManager, kisAdapter, mainCanvas, sharedFont);

            // P08: Fluid Slime Demo（既存Slimeインスタンスを安全借用）
            PresentationSlimeDemo p08Slime = BuildP08SlimeDemo(slideFrameGo.transform);

            // P10: 文字入力（現行KIS DEVの実寸を完全流用）
            PresentationTextInputHelper p10TextInput = BuildP10TextInput(
                windowGo.transform,
                slideFrameGo.transform,
                mainCanvas,
                kisAdapter,
                out KanaKeyboardPresenter duplicatedPresenter,
                out GameObject p10TextFieldRoot);
            controller.kanaPresenter = duplicatedPresenter;

            // P11: まとめ終了ボタン
            GameObject p11EndControls = BuildP11EndControls(slideFrameGo.transform, kisAdapter, mainCanvas, controller, sharedFont);

            // 6. 共通 Navigation（下部 y=1060~1200、Prev / Next / PageNumber）
            BuildNavigation(slideFrameGo.transform, sharedFont, out RectTransform prevRect, out RectTransform nextRect, out TMP_Text pageCounter);
            controller.previousRect = prevRect;
            controller.nextRect = nextRect;
            controller.pageCounter = pageCounter;

            // 7. 11ページ構成の登録とUnityEvent配線
            controller.pages = new PresentationPage[11];
            for (int i = 0; i < 11; i++)
            {
                controller.pages[i] = new PresentationPage
                {
                    title = SlideTitles[i],
                    image = null,
                    activeObjects = Array.Empty<GameObject>(),
                    onEnter = new UnityEvent(),
                    onExit = new UnityEvent()
                };
            }

            // P01
            if (p01RingToc != null)
            {
                controller.pages[0].activeObjects = new[] { p01RingToc.gameObject };
                UnityEventTools.AddPersistentListener(controller.pages[0].onEnter, p01RingToc.EnterToc);
                UnityEventTools.AddPersistentListener(controller.pages[0].onExit, p01RingToc.ExitToc);
            }

            // P03
            if (p03Scratcher != null)
            {
                controller.pages[2].activeObjects = p03Controls != null
                    ? new[] { p03Controls }
                    : Array.Empty<GameObject>();
                UnityEventTools.AddPersistentListener(controller.pages[2].onEnter, p03Scratcher.EnterScratchPage);
                UnityEventTools.AddPersistentListener(controller.pages[2].onExit, p03Scratcher.ExitScratchPage);
            }

            // P04
            if (p04Intent != null)
            {
                controller.pages[3].activeObjects = new[] { p04Intent.gameObject };
                UnityEventTools.AddPersistentListener(controller.pages[3].onEnter, p04Intent.EnterDemo);
                UnityEventTools.AddPersistentListener(controller.pages[3].onExit, p04Intent.ExitDemo);
            }

            // P06
            if (p06Target != null)
            {
                controller.pages[5].activeObjects = new[] { p06Target.gameObject };
                UnityEventTools.AddPersistentListener(controller.pages[5].onEnter, p06Target.ResetDemo);
                UnityEventTools.AddPersistentListener(controller.pages[5].onExit, p06Target.ExitDemo);
            }

            // P07
            if (p07Sort != null)
            {
                controller.pages[6].activeObjects = new[] { p07Sort.gameObject };
                UnityEventTools.AddPersistentListener(controller.pages[6].onEnter, p07Sort.ResetDemo);
                UnityEventTools.AddPersistentListener(controller.pages[6].onExit, p07Sort.ExitDemo);
            }

            // P08
            if (p08Slime != null)
            {
                controller.pages[7].activeObjects = new[] { p08Slime.gameObject };
                UnityEventTools.AddPersistentListener(controller.pages[7].onEnter, p08Slime.EnterSlimeDemo);
                UnityEventTools.AddPersistentListener(controller.pages[7].onExit, p08Slime.ExitSlimeDemo);
            }

            // P10
            if (p10TextInput != null)
            {
                controller.pages[9].activeObjects = p10TextFieldRoot != null
                    ? new[] { p10TextFieldRoot }
                    : Array.Empty<GameObject>();
                UnityEventTools.AddPersistentListener(controller.pages[9].onEnter, p10TextInput.EnterTextInputPage);
                UnityEventTools.AddPersistentListener(controller.pages[9].onExit, p10TextInput.ExitTextInputPage);
            }

            // P11
            if (p11EndControls != null)
            {
                controller.pages[10].activeObjects = new[] { p11EndControls };
            }

            // 8. ShortCutUtill に起動キー（Alpha3 = '3'キー）を登録（元RingUI配列は変更しない）
            RegisterLaunchShortcut(launcher);

            // 初期状態は非表示
            windowGo.SetActive(false);

            EditorUtility.SetDirty(launcher);
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(activeScene);
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log("[PresentationSceneSetupEditor] Presentation アプリのセットアップが完了しました。キー '3' で CommonAppLauncher.LaunchApp() を起動できます。");
        }

        [MenuItem("Tools/Kalmia/Presentation/Auto Assign Slide Sprites From Folder")]
        public static void AutoAssignSlideSprites()
        {
            PresentationController controller = UnityEngine.Object.FindObjectOfType<PresentationController>(true);
            if (controller == null)
            {
                EditorUtility.DisplayDialog("Auto Assign Slides", "シーン内に PresentationController が見つかりません。先に Setup Presentation In KIS DEV を実行してください。", "OK");
                return;
            }

            if (!Directory.Exists(PresentationSpritesDir))
            {
                Directory.CreateDirectory(PresentationSpritesDir);
                AssetDatabase.Refresh();
                EditorUtility.DisplayDialog(
                    "Auto Assign Slides",
                    $"{PresentationSpritesDir} フォルダを作成しました。\nslide_01.png～slide_11.png、toc_01.png～toc_07.png、scratch_cover.png を配置して再実行してください。",
                    "OK");
                return;
            }

            Undo.RecordObject(controller, "Assign Slide Sprites");
            int assignedSlides = 0;

            for (int i = 0; i < controller.pages.Length && i < 11; i++)
            {
                string path = $"{PresentationSpritesDir}/slide_{i + 1:00}.png";
                Sprite sprite = LoadAsFullResSprite(path);
                if (sprite != null)
                {
                    controller.pages[i].image = sprite;
                    assignedSlides++;
                }
            }

            // P01 TOC アイコン差し替え
            int assignedTocs = 0;
            PresentationRingTocHelper tocHelper = controller.GetComponentInChildren<PresentationRingTocHelper>(true);
            if (tocHelper != null)
            {
                RingUIController ringCtrl = tocHelper.GetComponent<RingUIController>();
                if (ringCtrl != null && ringCtrl.appIcons != null)
                {
                    for (int i = 0; i < ringCtrl.appIcons.Length && i < 7; i++)
                    {
                        string path = $"{PresentationSpritesDir}/toc_{i + 1:00}.png";
                        Sprite sprite = LoadAsFullResSprite(path);
                        if (sprite != null && ringCtrl.appIcons[i] != null)
                        {
                            Image img = ringCtrl.appIcons[i].GetComponent<Image>();
                            if (img != null)
                            {
                                Undo.RecordObject(img, "Assign TOC Sprite");
                                img.sprite = sprite;
                                img.preserveAspect = true;
                                assignedTocs++;
                            }
                        }
                    }
                }
            }

            // P03 Scratcher 表面（scratch_cover.png）と下層年表（slide_03.png）差し替え
            PresentationScratcherHelper scratchHelper = controller.transform.parent != null
                ? controller.transform.parent.GetComponentInChildren<PresentationScratcherHelper>(true)
                : null;
            if (scratchHelper != null && scratchHelper.scratchRoot != null)
            {
                Texture2D coverTex = LoadAsFullResTexture($"{PresentationSpritesDir}/scratch_cover.png");
                if (coverTex != null && scratchHelper.floorRenderer != null && scratchHelper.floorRenderer.sharedMaterial != null)
                {
                    Material mat = scratchHelper.floorRenderer.sharedMaterial;
                    Undo.RecordObject(mat, "Assign Scratch Cover Texture");
                    mat.SetTexture("_MainTex", coverTex);
                    EditorUtility.SetDirty(mat);
                }

                Sprite slide03Sprite = LoadAsFullResSprite($"{PresentationSpritesDir}/slide_03.png");
                if (slide03Sprite != null)
                {
                    Transform designIt = FindChildRecursive(scratchHelper.scratchRoot.transform, "DesignIT");
                    if (designIt != null)
                    {
                        SpriteRenderer sr = designIt.GetComponent<SpriteRenderer>();
                        if (sr != null)
                        {
                            Undo.RecordObject(sr, "Assign Scratch Underlay Sprite");
                            sr.sprite = slide03Sprite;
                            EditorUtility.SetDirty(sr);
                        }
                    }
                }
            }

            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();

            Debug.Log($"[PresentationSceneSetupEditor] 画像割当完了: Slide={assignedSlides}/11, TOC={assignedTocs}/7");
        }

        private static PresentationRingTocHelper BuildP01RingToc(GameObject originalRingUI, Transform slideFrame, TMP_FontAsset font)
        {
            GameObject tocGo = UnityEngine.Object.Instantiate(originalRingUI, slideFrame, false);
            tocGo.name = "P01_RingToc";
            Undo.RegisterCreatedObjectUndo(tocGo, "Create P01_RingToc");

            RectTransform tocRt = tocGo.GetComponent<RectTransform>();
            if (tocRt != null)
            {
                tocRt.anchorMin = new Vector2(0.5f, 0.5f);
                tocRt.anchorMax = new Vector2(0.5f, 0.5f);
                tocRt.anchoredPosition = new Vector2(0f, -10f);
                tocRt.localPosition = new Vector3(0f, -10f, 0f);
                tocRt.localRotation = Quaternion.identity;
                tocRt.localScale = Vector3.one;
            }

            // 既存アイコンを7個に調整
            if (tocGo.transform.childCount == 0)
            {
                Debug.LogWarning("[PresentationSceneSetupEditor] 元RingUIに子アイコンがありません。");
                tocGo.SetActive(false);
                return tocGo.AddComponent<PresentationRingTocHelper>();
            }

            GameObject templateIcon = tocGo.transform.GetChild(0).gameObject;
            while (tocGo.transform.childCount < 7)
            {
                GameObject extra = UnityEngine.Object.Instantiate(templateIcon, tocGo.transform, false);
                Undo.RegisterCreatedObjectUndo(extra, "Create TOC Icon");
            }
            while (tocGo.transform.childCount > 7)
            {
                Undo.DestroyObjectImmediate(tocGo.transform.GetChild(tocGo.transform.childCount - 1).gameObject);
            }

            RectTransform[] iconRects = new RectTransform[7];
            for (int i = 0; i < 7; i++)
            {
                GameObject iconGo = tocGo.transform.GetChild(i).gameObject;
                iconGo.name = $"TocIcon_{i + 1:00}_{TocLabels[i]}";
                iconGo.SetActive(true);

                // 起動イベント・クリック判定・不要な子を削除/無効化
                RemoveAllComponents<IconTrigger>(iconGo);
                RemoveAllComponents<IconTriggerWithClose>(iconGo);
                RemoveAllComponents<PalmHoverDetector>(iconGo);
                RemoveAllComponents<Collider>(iconGo);
                RemoveAllComponents<AudioSource>(iconGo);
                RemoveAllComponents<Button>(iconGo);

                for (int c = iconGo.transform.childCount - 1; c >= 0; c--)
                {
                    Undo.DestroyObjectImmediate(iconGo.transform.GetChild(c).gameObject);
                }

                // 姿勢補正コンポーネントの親参照を複製先に向け直す
                AppIconPendulumUI pendulum = iconGo.GetComponent<AppIconPendulumUI>();
                if (pendulum != null)
                {
                    SerializedObject so = new SerializedObject(pendulum);
                    SerializedProperty prop = so.FindProperty("parentRing");
                    if (prop != null)
                    {
                        prop.objectReferenceValue = tocGo.transform;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                AppIconStabilizer stabilizer = iconGo.GetComponent<AppIconStabilizer>();
                if (stabilizer != null)
                {
                    SerializedObject so = new SerializedObject(stabilizer);
                    SerializedProperty prop = so.FindProperty("parentRing");
                    if (prop != null)
                    {
                        prop.objectReferenceValue = tocGo.transform;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                RectTransform iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.sizeDelta = new Vector2(56f, 56f);
                iconRt.localScale = Vector3.one;
                iconRects[i] = iconRt;

                // 仮アイコンでも読めるようにラベルを下に配置
                CreateTmpText(
                    "Label",
                    iconGo.transform,
                    new Vector2(0f, -34f),
                    new Vector2(84f, 20f),
                    $"{i + 1}. {TocLabels[i]}",
                    9f,
                    TextAlignmentOptions.Center,
                    font,
                    Color.white);
            }

            // RingUIController / RingUIAnimator_RectTransform / RingScrollController_Angular の参照を複製先に再設定
            RingUIController ringCtrl = tocGo.GetComponent<RingUIController>();
            if (ringCtrl != null)
            {
                ringCtrl.appIcons = iconRects;
                ringCtrl.radius = 105f;
            }

            RingUIAnimator_RectTransform ringAnim = tocGo.GetComponent<RingUIAnimator_RectTransform>();
            if (ringAnim != null)
            {
                ringAnim.iconRects = iconRects;
                ringAnim.radius = 105f;
                ringAnim.animationDuration = 0.5f;
            }

            RingScrollController_Angular scrollCtrl = tocGo.GetComponent<RingScrollController_Angular>();
            if (scrollCtrl != null)
            {
                scrollCtrl.ringUI = tocGo.transform;
                scrollCtrl.enabled = true;
            }

            // 古いRingScrollControllerやAutoActivator等があれば無効化
            RingScrollController oldScroll = tocGo.GetComponent<RingScrollController>();
            if (oldScroll != null) oldScroll.enabled = false;
            RingUIAutoActivator autoAct = tocGo.GetComponent<RingUIAutoActivator>();
            if (autoAct != null) autoAct.enabled = false;

            PresentationRingTocHelper helper = tocGo.AddComponent<PresentationRingTocHelper>();
            helper.ringAnimator = ringAnim;
            helper.ringTransform = tocGo.transform;

            tocGo.SetActive(false);
            return helper;
        }

        private static PresentationScratcherHelper BuildP03Scratcher(Transform launcherTransform, GameObject presentationCursorGroup)
        {
            GameObject originalCore = FindSceneGameObjectByName("Kalmiasystem-core");
            if (originalCore == null)
            {
                Debug.LogWarning("[PresentationSceneSetupEditor] 既存の Kalmiasystem-core が見つからないため P03 Scratcher の複製をスキップします。");
                return null;
            }

            // 専用 Material と専用 RenderTexture を複製（元のアセットには書き込まない）
            EnsureDirectory(PresentationAssetRoot);
            EnsureDirectory(PresentationMaterialsDir);

            if (!AssetDatabase.LoadAssetAtPath<RenderTexture>(DestScratchRtPath))
            {
                AssetDatabase.CopyAsset(SourceScratchRtPath, DestScratchRtPath);
            }
            if (!AssetDatabase.LoadAssetAtPath<Material>(DestScratchMatPath))
            {
                AssetDatabase.CopyAsset(SourceScratchMatPath, DestScratchMatPath);
            }
            AssetDatabase.Refresh();

            RenderTexture dedicatedRt = AssetDatabase.LoadAssetAtPath<RenderTexture>(DestScratchRtPath);
            Material dedicatedMat = AssetDatabase.LoadAssetAtPath<Material>(DestScratchMatPath);

            if (dedicatedMat != null && dedicatedRt != null)
            {
                dedicatedMat.SetTexture("_MaskTex", dedicatedRt);
                EditorUtility.SetDirty(dedicatedMat);
                AssetDatabase.SaveAssets();
            }

            // World座標・物理構成を維持したまま複製（SlideFrameの子にはしない）
            GameObject scratchRoot = UnityEngine.Object.Instantiate(originalCore, launcherTransform, true);
            scratchRoot.name = "P03_ScratchRoot";
            Undo.RegisterCreatedObjectUndo(scratchRoot, "Create P03_ScratchRoot");

            // CloseButton はページ内で誤爆しないよう削除
            Transform closeBtn = FindChildRecursive(scratchRoot.transform, "CloseButton");
            if (closeBtn != null)
            {
                Undo.DestroyObjectImmediate(closeBtn.gameObject);
            }

            // ScratchExitHandler 等の元アプリ終了系コンポーネントがあれば除去
            RemoveAllComponents<ScratchExitHandler>(scratchRoot);

            // Floor_Scrach に専用マテリアルを割当
            Renderer floorRenderer = null;
            Transform floorTf = FindChildRecursive(scratchRoot.transform, "Floor_Scrach");
            if (floorTf != null)
            {
                floorRenderer = floorTf.GetComponent<Renderer>();
                if (floorRenderer != null && dedicatedMat != null)
                {
                    floorRenderer.sharedMaterial = dedicatedMat;
                }
            }

            // ScratchPainter に専用RenderTextureを割当
            ScratchPainter painter = scratchRoot.GetComponentInChildren<ScratchPainter>(true);
            if (painter != null && dedicatedRt != null)
            {
                SerializedObject so = new SerializedObject(painter);
                SerializedProperty rtProp = so.FindProperty("maskRT");
                if (rtProp != null)
                {
                    rtProp.objectReferenceValue = dedicatedRt;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Helperは親（launcherTransform配下の常時ActiveまたはWindow配下）に置かず、独立コントローラとして配置
            GameObject helperGo = new GameObject("P03_ScratcherHelper");
            Undo.RegisterCreatedObjectUndo(helperGo, "Create P03_ScratcherHelper");
            helperGo.transform.SetParent(launcherTransform, false);
            PresentationScratcherHelper helper = helperGo.AddComponent<PresentationScratcherHelper>();
            helper.scratchRoot = scratchRoot;
            helper.scratchPainter = painter;
            helper.floorRenderer = floorRenderer;
            helper.presentationCursorGroup = presentationCursorGroup;
            helper.enableRevealHotkey = true;
            helper.revealKey = KeyCode.R;

            scratchRoot.SetActive(false);
            return helper;
        }

        private static GameObject BuildP03RevealButton(
            Transform slideFrame,
            UnityUIOutputAdapter kisAdapter,
            Canvas canvas,
            PresentationScratcherHelper scratchHelper,
            TMP_FontAsset font)
        {
            if (scratchHelper == null)
                return null;

            GameObject root = CreateUiObject("P03_Controls", slideFrame, Vector2.zero, new Vector2(SlideWidth, SlideHeight));

            // 下部ナビの中央やや上に邪魔にならない全面表示ボタンを配置
            GameObject btnGo = CreatePanelWithLabel(
                "RevealAllButton",
                root.transform,
                new Vector2(0f, -118f),
                new Vector2(130f, 24f),
                new Color(0.16f, 0.36f, 0.56f, 0.90f),
                "年表を全面表示 [R]",
                11f,
                font);

            PresentationGrabActionButton grabBtn = btnGo.AddComponent<PresentationGrabActionButton>();
            grabBtn.kisAdapter = kisAdapter;
            grabBtn.slideCanvas = canvas;
            grabBtn.hitRect = btnGo.GetComponent<RectTransform>();
            grabBtn.onTriggered = new UnityEvent();
            UnityEventTools.AddPersistentListener(grabBtn.onTriggered, scratchHelper.RevealAll);

            root.SetActive(false);
            return root;
        }

        private static PresentationIntentDemo BuildP04IntentDemo(
            Transform slideFrame,
            KISManager kisManager,
            UnityUIOutputAdapter kisAdapter,
            TMP_FontAsset font)
        {
            // 右側 x=850~1520, y=250~1000
            Rect area = PngRectToFrame(850f, 250f, 1520f, 1000f);
            GameObject root = CreateUiObject("P04_IntentDemo", slideFrame, area.center, area.size);

            Image panelBg = root.AddComponent<Image>();
            panelBg.color = new Color(0.08f, 0.11f, 0.16f, 0.85f);
            panelBg.raycastTarget = false;

            CreateTmpText("Header", root.transform, new Vector2(0f, 92f), new Vector2(185f, 24f), "KIS LIVE MONITOR", 12f, TextAlignmentOptions.Center, font, new Color(0.75f, 0.88f, 1f));

            // Left Hand Block
            TMP_Text leftText = CreateTmpText("LeftStateText", root.transform, new Vector2(0f, 55f), new Vector2(180f, 26f), "LEFT: 未認識", 14f, TextAlignmentOptions.Left, font, Color.white);
            Image leftGauge = CreateFillGauge("LeftHoldGauge", root.transform, new Vector2(0f, 28f), new Vector2(176f, 14f));

            // Right Hand Block
            TMP_Text rightText = CreateTmpText("RightStateText", root.transform, new Vector2(0f, -15f), new Vector2(180f, 26f), "RIGHT: 未認識", 14f, TextAlignmentOptions.Left, font, Color.white);
            Image rightGauge = CreateFillGauge("RightHoldGauge", root.transform, new Vector2(0f, -42f), new Vector2(176f, 14f));

            // Recent Event
            TMP_Text recentText = CreateTmpText("RecentEventText", root.transform, new Vector2(0f, -84f), new Vector2(184f, 28f), "直近イベント: -", 10f, TextAlignmentOptions.Center, font, new Color(0.85f, 0.9f, 0.95f));

            PresentationIntentDemo demo = root.AddComponent<PresentationIntentDemo>();
            demo.kisManager = kisManager;
            demo.kisAdapter = kisAdapter;
            demo.leftStateText = leftText;
            demo.leftHoldGauge = leftGauge;
            demo.rightStateText = rightText;
            demo.rightHoldGauge = rightGauge;
            demo.recentEventText = recentText;

            root.SetActive(false);
            return demo;
        }

        private static PresentationTargetDemo BuildP06TargetDemo(
            Transform slideFrame,
            UnityUIOutputAdapter kisAdapter,
            Canvas canvas,
            TMP_FontAsset font)
        {
            // 中央実演域 x=150~1450, y=380~1000
            Rect area = PngRectToFrame(150f, 380f, 1450f, 1000f);
            GameObject root = CreateUiObject("P06_DualDemo", slideFrame, area.center, area.size);

            Sprite targetSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Textures/target_texture.psd");
            Vector2[] positions =
            {
                new Vector2(-120f, 10f),
                new Vector2(0f, 25f),
                new Vector2(120f, 10f)
            };

            RectTransform[] targetRects = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                GameObject tGo = CreateUiObject($"Target_{i + 1}", root.transform, positions[i], new Vector2(64f, 64f));
                Image img = tGo.AddComponent<Image>();
                img.sprite = targetSprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.color = targetSprite != null ? Color.white : new Color(0.95f, 0.35f, 0.35f, 1f);

                if (targetSprite == null)
                {
                    CreateTmpText("Label", tGo.transform, Vector2.zero, new Vector2(60f, 30f), $"T{i + 1}", 16f, TextAlignmentOptions.Center, font, Color.white);
                }

                targetRects[i] = tGo.GetComponent<RectTransform>();
            }

            TMP_Text statusText = CreateTmpText("StatusText", root.transform, new Vector2(0f, -72f), new Vector2(360f, 24f), "残りターゲット: 3 / 3", 12f, TextAlignmentOptions.Center, font, Color.white);

            PresentationTargetDemo demo = root.AddComponent<PresentationTargetDemo>();
            demo.kisAdapter = kisAdapter;
            demo.slideCanvas = canvas;
            demo.targets = targetRects;
            demo.statusText = statusText;

            root.SetActive(false);
            return demo;
        }

        private static PresentationSortDemo BuildP07SortDemo(
            Transform slideFrame,
            KISManager kisManager,
            UnityUIOutputAdapter kisAdapter,
            Canvas canvas,
            TMP_FontAsset font)
        {
            Rect area = PngRectToFrame(150f, 380f, 1450f, 1000f);
            GameObject root = CreateUiObject("P07_SortDemo", slideFrame, area.center, area.size);

            // 分類枠（左: 丸枠 / 右: 四角枠）
            GameObject circleZoneGo = CreatePanelWithLabel(
                "Zone_Circle", root.transform, new Vector2(-115f, -15f), new Vector2(104f, 88f),
                new Color(0.18f, 0.28f, 0.42f, 0.78f), "● 丸の枠", 12f, font);
            GameObject squareZoneGo = CreatePanelWithLabel(
                "Zone_Square", root.transform, new Vector2(115f, -15f), new Vector2(104f, 88f),
                new Color(0.28f, 0.22f, 0.38f, 0.78f), "■ 四角の枠", 12f, font);

            // 把持アイテム（上部中央付近に丸・四角を各1個）
            Vector2 circleHome = new Vector2(55f, 52f);
            Vector2 squareHome = new Vector2(-55f, 52f);

            GameObject circleItemGo = CreatePanelWithLabel(
                "Item_Circle", root.transform, circleHome, new Vector2(50f, 50f),
                new Color(0.28f, 0.78f, 0.96f, 1f), "●", 22f, font);
            GameObject squareItemGo = CreatePanelWithLabel(
                "Item_Square", root.transform, squareHome, new Vector2(50f, 50f),
                new Color(0.96f, 0.68f, 0.24f, 1f), "■", 22f, font);

            TMP_Text statusText = CreateTmpText("StatusText", root.transform, new Vector2(0f, -78f), new Vector2(360f, 24f), "丸と四角を対応する枠へ分類", 12f, TextAlignmentOptions.Center, font, Color.white);

            PresentationSortDemo demo = root.AddComponent<PresentationSortDemo>();
            demo.kisManager = kisManager;
            demo.kisAdapter = kisAdapter;
            demo.slideCanvas = canvas;
            demo.statusText = statusText;
            demo.items = new[]
            {
                new PresentationSortDemo.SortItem
                {
                    label = "Circle",
                    shape = PresentationSortDemo.ShapeKind.Circle,
                    itemRect = circleItemGo.GetComponent<RectTransform>(),
                    graphic = circleItemGo.GetComponent<Image>(),
                    homeAnchoredPosition = circleHome,
                    defaultColor = new Color(0.28f, 0.78f, 0.96f, 1f)
                },
                new PresentationSortDemo.SortItem
                {
                    label = "Square",
                    shape = PresentationSortDemo.ShapeKind.Square,
                    itemRect = squareItemGo.GetComponent<RectTransform>(),
                    graphic = squareItemGo.GetComponent<Image>(),
                    homeAnchoredPosition = squareHome,
                    defaultColor = new Color(0.96f, 0.68f, 0.24f, 1f)
                }
            };
            demo.zones = new[]
            {
                new PresentationSortDemo.SortZone
                {
                    acceptedShape = PresentationSortDemo.ShapeKind.Circle,
                    zoneRect = circleZoneGo.GetComponent<RectTransform>(),
                    graphic = circleZoneGo.GetComponent<Image>()
                },
                new PresentationSortDemo.SortZone
                {
                    acceptedShape = PresentationSortDemo.ShapeKind.Square,
                    zoneRect = squareZoneGo.GetComponent<RectTransform>(),
                    graphic = squareZoneGo.GetComponent<Image>()
                }
            };

            root.SetActive(false);
            return demo;
        }

        private static PresentationSlimeDemo BuildP08SlimeDemo(Transform slideFrame)
        {
            GameObject root = CreateUiObject("P08_SlimeDemo", slideFrame, Vector2.zero, new Vector2(100f, 100f));
            PresentationSlimeDemo demo = root.AddComponent<PresentationSlimeDemo>();

            // 既存の SlimeFluid-Launcher 配下の Slime を複製せず参照のみ紐付ける
            GameObject slimeLauncher = FindSceneGameObjectByName("SlimeFluid-Launcher");
            if (slimeLauncher != null)
            {
                Transform slimeTf = FindChildRecursive(slimeLauncher.transform, "Slime");
                if (slimeTf != null)
                {
                    demo.existingSlimeObject = slimeTf.gameObject;
                }
            }

            root.SetActive(false);
            return demo;
        }

        private static PresentationTextInputHelper BuildP10TextInput(
            Transform windowTransform,
            Transform slideFrame,
            Canvas mainCanvas,
            UnityUIOutputAdapter kisAdapter,
            out KanaKeyboardPresenter duplicatedPresenter,
            out GameObject textFieldRoot)
        {
            duplicatedPresenter = null;
            textFieldRoot = null;

            GameObject origTextInputApp = FindSceneGameObjectByName("TextInputApp");
            if (origTextInputApp == null)
            {
                Debug.LogWarning("[PresentationSceneSetupEditor] 既存の TextInputApp が見つからないため P10 文字入力の複製をスキップします。");
                return null;
            }

            Transform origKeyboard = origTextInputApp.transform.Find("KanaKeyBoard");
            Transform origControllerObj = origTextInputApp.transform.Find("TextInputController");
            Transform origModeSwitcher = origTextInputApp.transform.Find("TextInputModeSwitcher");
            Transform origInputField = FindChildRecursive(origTextInputApp.transform, "InputField (TMP)");

            if (origKeyboard == null || origControllerObj == null || origInputField == null)
            {
                Debug.LogWarning("[PresentationSceneSetupEditor] TextInputApp 内の必須子要素（KanaKeyBoard / TextInputController / InputField (TMP)）が不足しています。");
                return null;
            }

            // 1. P10_KanaKeyboard（PresentationWindow直下、等倍(1,1,1)で現行サイズ・レイアウトを完全維持）
            GameObject kbContainer = CreateUiObject("P10_KanaKeyboard", windowTransform, Vector2.zero, new Vector2(100f, 100f));
            kbContainer.transform.localPosition = new Vector3(0f, 0f, -4f);
            kbContainer.transform.localScale = Vector3.one;

            GameObject kbClone = UnityEngine.Object.Instantiate(origKeyboard.gameObject, kbContainer.transform, false);
            kbClone.name = "KanaKeyBoard";
            Undo.RegisterCreatedObjectUndo(kbClone, "Duplicate KanaKeyBoard");
            kbClone.SetActive(false);

            GameObject ctrlClone = UnityEngine.Object.Instantiate(origControllerObj.gameObject, kbContainer.transform, false);
            ctrlClone.name = "TextInputController";
            Undo.RegisterCreatedObjectUndo(ctrlClone, "Duplicate TextInputController");
            ctrlClone.SetActive(true);

            KanaTextInputModeSwitcherView modeSwitcherClone = null;
            if (origModeSwitcher != null)
            {
                GameObject swClone = UnityEngine.Object.Instantiate(origModeSwitcher.gameObject, kbContainer.transform, false);
                swClone.name = "TextInputModeSwitcher";
                Undo.RegisterCreatedObjectUndo(swClone, "Duplicate TextInputModeSwitcher");
                modeSwitcherClone = swClone.GetComponent<KanaTextInputModeSwitcherView>();
                swClone.SetActive(false);
            }

            // 2. P10_TextField（SlideFrame内に配置、等倍で既存InputFieldを流用）
            textFieldRoot = CreateUiObject("P10_TextField", slideFrame, Vector2.zero, new Vector2(SlideWidth, SlideHeight));
            GameObject inputClone = UnityEngine.Object.Instantiate(origInputField.gameObject, textFieldRoot.transform, false);
            inputClone.name = "InputField (TMP)";
            Undo.RegisterCreatedObjectUndo(inputClone, "Duplicate InputField");
            RectTransform inputRt = inputClone.GetComponent<RectTransform>();
            if (inputRt != null)
            {
                // 入力欄をやや上部に配置し、召喚後の実寸文字盤が下に展開できるようにする
                inputRt.anchoredPosition = new Vector2(0f, 88f);
                inputRt.localScale = Vector3.one;
            }

            // 3. 複製したコンポーネント同士の参照をすべて複製先へ再接続（元のTextInputAppには一切触れない）
            TMP_InputField tmpInputField = inputClone.GetComponent<TMP_InputField>();
            TextInputController textInputCtrl = ctrlClone.GetComponent<TextInputController>();
            duplicatedPresenter = ctrlClone.GetComponent<KanaKeyboardPresenter>();
            KanaRingLayout ringLayout = kbClone.GetComponent<KanaRingLayout>();
            KanaRingController ringController = kbClone.GetComponentInChildren<KanaRingController>(true);
            TextFieldKeyboardSummonTrigger summonTrigger = inputClone.GetComponent<TextFieldKeyboardSummonTrigger>();

            if (textInputCtrl != null && tmpInputField != null)
            {
                SerializedObject so = new SerializedObject(textInputCtrl);
                so.FindProperty("inputField").objectReferenceValue = tmpInputField;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (duplicatedPresenter != null)
            {
                SerializedObject so = new SerializedObject(duplicatedPresenter);
                so.FindProperty("keyboardRoot").objectReferenceValue = kbClone;
                so.FindProperty("keyboardRect").objectReferenceValue = kbClone.GetComponent<RectTransform>();
                so.FindProperty("ringLayout").objectReferenceValue = ringLayout;
                so.FindProperty("ringController").objectReferenceValue = ringController;
                so.FindProperty("targetCanvas").objectReferenceValue = mainCanvas;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (ringController != null)
            {
                SerializedObject so = new SerializedObject(ringController);
                so.FindProperty("keyboardPresenter").objectReferenceValue = duplicatedPresenter;
                so.FindProperty("ringLayout").objectReferenceValue = ringLayout;
                so.FindProperty("textInputController").objectReferenceValue = textInputCtrl;
                SerializedProperty adapterProp = so.FindProperty("kisAdapter");
                if (adapterProp != null) adapterProp.objectReferenceValue = kisAdapter;
                SerializedProperty managerProp = so.FindProperty("kisManager");
                if (managerProp != null) managerProp.objectReferenceValue = UnityEngine.Object.FindObjectOfType<KISManager>(true);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (summonTrigger != null)
            {
                SerializedObject so = new SerializedObject(summonTrigger);
                so.FindProperty("inputField").objectReferenceValue = tmpInputField;
                so.FindProperty("textInputController").objectReferenceValue = textInputCtrl;
                so.FindProperty("keyboardPresenter").objectReferenceValue = duplicatedPresenter;
                so.FindProperty("kisAdapter").objectReferenceValue = kisAdapter;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (modeSwitcherClone != null)
            {
                SerializedObject so = new SerializedObject(modeSwitcherClone);
                so.FindProperty("ringController").objectReferenceValue = ringController;
                so.FindProperty("ringLayout").objectReferenceValue = ringLayout;
                so.FindProperty("keyboardPresenter").objectReferenceValue = duplicatedPresenter;
                so.FindProperty("evaluationController").objectReferenceValue = null;
                so.FindProperty("evaluationView").objectReferenceValue = null;
                so.FindProperty("kisInputAdapter").objectReferenceValue = null;
                so.FindProperty("targetCanvas").objectReferenceValue = mainCanvas;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 4. PresentationTextInputHelper
            PresentationTextInputHelper helper = kbContainer.AddComponent<PresentationTextInputHelper>();
            helper.kanaPresenter = duplicatedPresenter;
            helper.textInputController = textInputCtrl;
            helper.modeSwitcher = modeSwitcherClone;
            helper.inputFieldRoot = textFieldRoot;
            helper.keyboardContainerRoot = kbContainer;

            textFieldRoot.SetActive(false);
            kbContainer.SetActive(false);
            return helper;
        }

        private static GameObject BuildP11EndControls(
            Transform slideFrame,
            UnityUIOutputAdapter kisAdapter,
            Canvas canvas,
            PresentationController controller,
            TMP_FontAsset font)
        {
            GameObject root = CreateUiObject("P11_EndControls", slideFrame, Vector2.zero, new Vector2(SlideWidth, SlideHeight));

            GameObject endBtnGo = CreatePanelWithLabel(
                "FinishPresentationButton",
                root.transform,
                new Vector2(0f, -110f),
                new Vector2(170f, 30f),
                new Color(0.72f, 0.24f, 0.24f, 0.94f),
                "発表を終了（通常UIへ）",
                12f,
                font);

            PresentationGrabActionButton grabBtn = endBtnGo.AddComponent<PresentationGrabActionButton>();
            grabBtn.kisAdapter = kisAdapter;
            grabBtn.slideCanvas = canvas;
            grabBtn.hitRect = endBtnGo.GetComponent<RectTransform>();
            grabBtn.onTriggered = new UnityEvent();
            UnityEventTools.AddPersistentListener(grabBtn.onTriggered, controller.ClosePresentation);

            root.SetActive(false);
            return root;
        }

        private static void BuildNavigation(
            Transform slideFrame,
            TMP_FontAsset font,
            out RectTransform prevRect,
            out RectTransform nextRect,
            out TMP_Text pageCounter)
        {
            GameObject navRoot = CreateUiObject("Navigation", slideFrame, Vector2.zero, new Vector2(SlideWidth, SlideHeight));

            // Prev: x=80~260, y=1060~1140
            Rect prevArea = PngRectToFrame(80f, 1060f, 260f, 1140f);
            GameObject prevGo = CreatePanelWithLabel(
                "Previous", navRoot.transform, prevArea.center, prevArea.size,
                new Color(0.16f, 0.22f, 0.30f, 0.88f), "<", 14f, font);
            TMP_Text prevLbl = prevGo.GetComponentInChildren<TMP_Text>(true);
            if (prevLbl != null) prevLbl.richText = false;
            prevRect = prevGo.GetComponent<RectTransform>();

            // Next: x=1340~1520, y=1060~1140
            Rect nextArea = PngRectToFrame(1340f, 1060f, 1520f, 1140f);
            GameObject nextGo = CreatePanelWithLabel(
                "Next", navRoot.transform, nextArea.center, nextArea.size,
                new Color(0.16f, 0.22f, 0.30f, 0.88f), ">", 14f, font);
            TMP_Text nextLbl = nextGo.GetComponentInChildren<TMP_Text>(true);
            if (nextLbl != null) nextLbl.richText = false;
            nextRect = nextGo.GetComponent<RectTransform>();

            // PageNumber: 中間（白背景で読める黒系）
            Rect counterArea = PngRectToFrame(600f, 1060f, 1000f, 1140f);
            pageCounter = CreateTmpText(
                "PageNumber", navRoot.transform, counterArea.center, counterArea.size,
                "1 / 11", 12f, TextAlignmentOptions.Center, font, new Color(0.10f, 0.12f, 0.16f, 1f));
            pageCounter.richText = false;
        }

        private static void RegisterLaunchShortcut(CommonAppLauncher presentationLauncher)
        {
            KeyEventTrigger trigger = UnityEngine.Object.FindObjectOfType<KeyEventTrigger>(true);
            if (trigger == null)
                return;

            Undo.RecordObject(trigger, "Register Presentation Shortcut");
            KeyEventTrigger.KeyEvent[] existing = trigger.keyEvents ?? Array.Empty<KeyEventTrigger.KeyEvent>();

            // 既存の Alpha3 登録があればターゲットを更新、なければ末尾に追加
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].key == KeyCode.Alpha3)
                {
                    existing[i].onKeyPress = new UnityEvent();
                    UnityEventTools.AddPersistentListener(existing[i].onKeyPress, presentationLauncher.LaunchApp);
                    EditorUtility.SetDirty(trigger);
                    return;
                }
            }

            KeyEventTrigger.KeyEvent[] expanded = new KeyEventTrigger.KeyEvent[existing.Length + 1];
            Array.Copy(existing, expanded, existing.Length);
            KeyEventTrigger.KeyEvent newEntry = new KeyEventTrigger.KeyEvent
            {
                key = KeyCode.Alpha3,
                onKeyPress = new UnityEvent()
            };
            UnityEventTools.AddPersistentListener(newEntry.onKeyPress, presentationLauncher.LaunchApp);
            expanded[existing.Length] = newEntry;
            trigger.keyEvents = expanded;
            EditorUtility.SetDirty(trigger);
        }

        private static Rect PngRectToFrame(float xMin, float yMin, float xMax, float yMax)
        {
            float scaleX = SlideWidth / PngWidth;
            float scaleY = SlideHeight / PngHeight;
            float centerX = ((xMin + xMax) * 0.5f - PngWidth * 0.5f) * scaleX;
            float centerY = (PngHeight * 0.5f - (yMin + yMax) * 0.5f) * scaleY;
            float width = (xMax - xMin) * scaleX;
            float height = (yMax - yMin) * scaleY;
            return new Rect(centerX - width * 0.5f, centerY - height * 0.5f, width, height);
        }

        private static GameObject CreateUiObject(string name, Transform parent, Vector2 anchoredPos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
            return go;
        }

        private static GameObject CreatePanelWithLabel(
            string name,
            Transform parent,
            Vector2 pos,
            Vector2 size,
            Color bgColor,
            string label,
            float fontSize,
            TMP_FontAsset font)
        {
            GameObject go = CreateUiObject(name, parent, pos, size);
            Image img = go.AddComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = false;

            CreateTmpText("Label", go.transform, Vector2.zero, size - new Vector2(6f, 4f), label, fontSize, TextAlignmentOptions.Center, font, Color.white);
            return go;
        }

        private static Image CreateFillGauge(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            GameObject bgGo = CreateUiObject(name + "_Bg", parent, pos, size);
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0.18f, 0.22f, 0.28f, 1f);
            bgImg.raycastTarget = false;

            GameObject fillGo = CreateUiObject(name, bgGo.transform, Vector2.zero, size);
            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(0.32f, 0.88f, 0.48f, 1f);
            fillImg.raycastTarget = false;
            return fillImg;
        }

        private static TMP_Text CreateTmpText(
            string name,
            Transform parent,
            Vector2 pos,
            Vector2 size,
            string text,
            float fontSize,
            TextAlignmentOptions alignment,
            TMP_FontAsset font,
            Color color)
        {
            GameObject go = CreateUiObject(name, parent, pos, size);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = true;
            if (font != null)
                tmp.font = font;
            return tmp;
        }

        private static Sprite LoadAsFullResSprite(string assetPath)
        {
            if (!File.Exists(assetPath))
                return null;

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    changed = true;
                }
                if (importer.maxTextureSize < 2048)
                {
                    importer.maxTextureSize = 2048;
                    changed = true;
                }
                if (importer.npotScale != TextureImporterNPOTScale.None)
                {
                    importer.npotScale = TextureImporterNPOTScale.None;
                    changed = true;
                }
                if (changed)
                {
                    importer.SaveAndReimport();
                }
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Texture2D LoadAsFullResTexture(string assetPath)
        {
            if (!File.Exists(assetPath))
                return null;

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null && importer.maxTextureSize < 2048)
            {
                importer.maxTextureSize = 2048;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static TMP_FontAsset ResolveJapaneseFont()
        {
            TMP_Text[] allTexts = UnityEngine.Object.FindObjectsOfType<TMP_Text>(true);
            for (int i = 0; i < allTexts.Length; i++)
            {
                if (allTexts[i] != null && allTexts[i].font != null &&
                    (allTexts[i].font.name.IndexOf("JP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     allTexts[i].font.name.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return allTexts[i].font;
                }
            }

            string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.IndexOf("JP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                    if (asset != null) return asset;
                }
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static void RemoveAllComponents<T>(GameObject root) where T : Component
        {
            T[] comps = root.GetComponentsInChildren<T>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null)
                    Undo.DestroyObjectImmediate(comps[i]);
            }
        }

        private static void EnsureDirectory(string assetDir)
        {
            if (!Directory.Exists(assetDir))
            {
                Directory.CreateDirectory(assetDir);
            }
        }

        private static T FindSceneObjectByName<T>(string name) where T : Component
        {
            T[] objs = UnityEngine.Object.FindObjectsOfType<T>(true);
            for (int i = 0; i < objs.Length; i++)
            {
                if (objs[i] != null && objs[i].name == name)
                    return objs[i];
            }
            return null;
        }

        private static Transform FindSceneTransformByName(string name)
        {
            return FindSceneObjectByName<Transform>(name);
        }

        private static GameObject FindSceneGameObjectByName(string name)
        {
            Transform tf = FindSceneTransformByName(name);
            return tf != null ? tf.gameObject : null;
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
