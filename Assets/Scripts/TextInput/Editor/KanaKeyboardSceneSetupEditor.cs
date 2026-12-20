using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 現在のシーン内の TextInputApp / KanaKeyBoard 階層に対して、
/// Phase 2 のかな文字盤（KanaRingLayout, KanaRingController, KanaKeyboardPresenter,
/// TextFieldKeyboardSummonTrigger）の参照接続とUI生成を一括セットアップするエディタユーティリティです。
/// Undo対応かつ既存の未関係オブジェクトを変更しません。
/// </summary>
public static class KanaKeyboardSceneSetupEditor
{
    [MenuItem("Tools/Kalmia/TextInput/Setup Kana Keyboard In Current Scene")]
    public static void SetupInCurrentScene()
    {
        KanaKeyboardPresenter presenter = Object.FindObjectOfType<KanaKeyboardPresenter>(true);
        KanaRingController controller = Object.FindObjectOfType<KanaRingController>(true);
        TextInputController textInput = Object.FindObjectOfType<TextInputController>(true);

        if (presenter == null || controller == null)
        {
            EditorUtility.DisplayDialog(
                "Kana Keyboard Setup",
                "現在のシーンに KanaKeyboardPresenter または KanaRingController が見つかりませんでした。\nKIS DEV シーンを開いた状態で実行してください。",
                "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup Kana Keyboard In Scene");

        // 1. keyboardRoot（KanaKeyBoard）の解決と KanaRingLayout の付与
        GameObject keyboardRoot = controller.transform.parent != null &&
            controller.transform.parent.name.Contains("KanaKeyBoard")
            ? controller.transform.parent.gameObject
            : controller.gameObject;

        KanaRingLayout layout = keyboardRoot.GetComponent<KanaRingLayout>();
        if (layout == null)
            layout = Undo.AddComponent<KanaRingLayout>(keyboardRoot);

        // 2. KanaKeyboardPresenter の参照接続
        SerializedObject presenterSo = new SerializedObject(presenter);
        presenterSo.FindProperty("keyboardRoot").objectReferenceValue = keyboardRoot;
        presenterSo.FindProperty("keyboardRect").objectReferenceValue = keyboardRoot.GetComponent<RectTransform>();
        presenterSo.FindProperty("ringLayout").objectReferenceValue = layout;
        presenterSo.FindProperty("ringController").objectReferenceValue = controller;
        presenterSo.ApplyModifiedProperties();

        // 3. KanaRingController の参照接続
        SerializedObject controllerSo = new SerializedObject(controller);
        controllerSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        controllerSo.FindProperty("ringLayout").objectReferenceValue = layout;
        if (textInput != null)
            controllerSo.FindProperty("textInputController").objectReferenceValue = textInput;
        controllerSo.ApplyModifiedProperties();

        // 4. TMP_InputField への TextFieldKeyboardSummonTrigger と BoxCollider 設定
        //    既存のBoxColliderがある場合はユーザー調整値（特にZ中心・厚み）を保持する。
        TMP_InputField targetField = textInput != null ? textInput.InputField : Object.FindObjectOfType<TMP_InputField>(true);
        if (targetField != null)
        {
            BoxCollider col = targetField.GetComponent<BoxCollider>();
            if (col == null)
            {
                col = Undo.AddComponent<BoxCollider>(targetField.gameObject);
                RectTransform fieldRt = targetField.GetComponent<RectTransform>();
                Vector2 fieldSize = fieldRt != null ? fieldRt.rect.size : new Vector2(160f, 30f);
                if (fieldSize.x < 1f) fieldSize.x = 160f;
                if (fieldSize.y < 1f) fieldSize.y = 30f;

                Undo.RecordObject(col, "Sync InputField Collider");
                col.isTrigger = true;
                col.center = Vector3.zero;
                col.size = new Vector3(fieldSize.x, fieldSize.y, 15f);
            }
            else if (!col.isTrigger)
            {
                Undo.RecordObject(col, "Ensure InputField Collider IsTrigger");
                col.isTrigger = true;
            }

            TextFieldKeyboardSummonTrigger summonTrigger = targetField.GetComponent<TextFieldKeyboardSummonTrigger>();
            if (summonTrigger == null)
                summonTrigger = Undo.AddComponent<TextFieldKeyboardSummonTrigger>(targetField.gameObject);

            SerializedObject summonSo = new SerializedObject(summonTrigger);
            summonSo.FindProperty("inputField").objectReferenceValue = targetField;
            if (textInput != null)
                summonSo.FindProperty("textInputController").objectReferenceValue = textInput;
            summonSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
            summonSo.ApplyModifiedProperties();
        }

        // 5. 全10行・閉じる・サブリング・編集キー群の自動生成
        layout.Rebuild(
            controller,
            controller.GetRowEntries(),
            created => Undo.RegisterCreatedObjectUndo(created, "Create Kana Key"),
            destroyed => Undo.DestroyObjectImmediate(destroyed));

        if (layout.SubRingContainer != null)
        {
            Undo.RecordObject(layout.SubRingContainer.gameObject, "Hide SubRing Initially");
            layout.SubRingContainer.gameObject.SetActive(false);
        }

        EditorUtility.SetDirty(presenter);
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(layout);
        Undo.CollapseUndoOperations(undoGroup);

        Debug.Log("[KanaKeyboardSceneSetupEditor] かな文字盤の参照接続とUI生成を完了しました。");
    }

    [MenuItem("Tools/Kalmia/TextInput/Migrate Kana Keyboard To Phase 2.7")]
    public static void MigrateToPhase27()
    {
        KanaKeyboardPresenter presenter = Object.FindObjectOfType<KanaKeyboardPresenter>(true);
        KanaRingController controller = Object.FindObjectOfType<KanaRingController>(true);
        KanaRingLayout layout = Object.FindObjectOfType<KanaRingLayout>(true);
        TextInputController textInput = Object.FindObjectOfType<TextInputController>(true);

        if (presenter == null || controller == null)
        {
            EditorUtility.DisplayDialog(
                "Phase 2.7 Migration",
                "現在のシーンに KanaKeyboardPresenter または KanaRingController が見つかりませんでした。",
                "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Migrate Kana Keyboard To Phase 2.7");

        // 1. Presenter を固定サイズモード＋入力欄下固定配置へ移行（既存の縮小設定を無効化）
        SerializedObject presenterSo = new SerializedObject(presenter);
        SerializedProperty allowAutoScaleProp = presenterSo.FindProperty("allowAutoScale");
        if (allowAutoScaleProp != null) allowAutoScaleProp.boolValue = false;
        SerializedProperty placementProp = presenterSo.FindProperty("placementMode");
        if (placementProp != null) placementProp.enumValueIndex = (int)KanaSummonPlacementMode.FixedBelowInputField;
        presenterSo.ApplyModifiedProperties();

        // 2. Controller の手の役割分離と既存リング準拠回転設定を反映
        SerializedObject controllerSo = new SerializedObject(controller);
        SerializedProperty rotHandProp = controllerSo.FindProperty("rotationHand");
        if (rotHandProp != null) rotHandProp.enumValueIndex = (int)KIS.Core.KISHand.Left;
        SerializedProperty enableRotProp = controllerSo.FindProperty("enableRingRotation");
        if (enableRotProp != null) enableRotProp.boolValue = true;
        controllerSo.ApplyModifiedProperties();

        // 3. 入力欄が画面中央付近(y≈0)にある場合、上部へ移動して固定サイズ文字盤の表示領域を確保
        //    ※既存のBoxCollider（Z厚み・中心）は絶対に上書きしない
        TMP_InputField targetField = textInput != null ? textInput.InputField : Object.FindObjectOfType<TMP_InputField>(true);
        if (targetField != null)
        {
            RectTransform fieldRt = targetField.GetComponent<RectTransform>();
            if (fieldRt != null && Mathf.Abs(fieldRt.anchoredPosition.y) < 40f)
            {
                Undo.RecordObject(fieldRt, "Move InputField To Top Area");
                fieldRt.anchoredPosition = new Vector2(fieldRt.anchoredPosition.x, 192f);
            }
        }

        // 4. TextInputApp に EditorOnly タグが付いている場合のみ Untagged へ修正（他のEditorOnlyは触らない）
        GameObject textInputApp = GameObject.Find("TextInputApp");
        if (textInputApp == null && presenter.transform.parent != null &&
            presenter.transform.parent.name == "TextInputApp")
        {
            textInputApp = presenter.transform.parent.gameObject;
        }

        if (textInputApp != null && textInputApp.CompareTag("EditorOnly"))
        {
            if (EditorUtility.DisplayDialog(
                "本番ビルド確認 (EditorOnly タグ)",
                "TextInputApp に 'EditorOnly' タグが付いているため、本番Playerビルドから除外されます。\nTextInputApp のタグを 'Untagged' に変更しますか？（他のオブジェクトのEditorOnlyタグは変更しません）",
                "Untagged に変更",
                "そのまま維持"))
            {
                Undo.RecordObject(textInputApp, "Remove EditorOnly Tag From TextInputApp");
                textInputApp.tag = "Untagged";
            }
        }

        // 5. 既存のKanaRingLayout寸法を保持したままCenterControls分離を適用し、旧試作ARowKeyを安全に非表示化
        if (layout != null)
        {
            layout.EnsureBuilt(controller, controller.GetRowEntries());
            if (layout.MainRingContainer != null)
            {
                Transform legacyARow = layout.MainRingContainer.Find("ARowKey");
                if (legacyARow != null && legacyARow.gameObject.activeSelf)
                {
                    Undo.RecordObject(legacyARow.gameObject, "Deactivate Legacy ARowKey");
                    legacyARow.gameObject.SetActive(false);
                }
            }
            EditorUtility.SetDirty(layout);
        }

        EditorUtility.SetDirty(presenter);
        EditorUtility.SetDirty(controller);
        Undo.CollapseUndoOperations(undoGroup);

        Debug.Log("[KanaKeyboardSceneSetupEditor] Phase 2.7 への移行を完了しました（既存ColliderのZ設定・文字盤寸法は保持済み）。");
    }

    [MenuItem("Tools/Kalmia/TextInput/Setup Evaluation Mode In Current Scene")]
    public static void SetupEvaluationModeInCurrentScene()
    {
        KanaKeyboardPresenter presenter = Object.FindObjectOfType<KanaKeyboardPresenter>(true);
        KanaRingController controller = Object.FindObjectOfType<KanaRingController>(true);
        KanaRingLayout layout = Object.FindObjectOfType<KanaRingLayout>(true);
        TextInputController textInput = Object.FindObjectOfType<TextInputController>(true);

        if (presenter == null || controller == null)
        {
            EditorUtility.DisplayDialog(
                "Evaluation Mode Setup",
                "現在のシーンに KanaKeyboardPresenter または KanaRingController が見つかりませんでした。\nKIS DEV シーンを開いた状態で実行してください。",
                "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup TextInput Evaluation Mode");

        KanaTextInputEvaluationController evalController = Object.FindObjectOfType<KanaTextInputEvaluationController>(true);
        GameObject hostObj;
        if (evalController != null)
        {
            hostObj = evalController.gameObject;
        }
        else
        {
            hostObj = new GameObject("TextInputEvaluationRoot");
            Undo.RegisterCreatedObjectUndo(hostObj, "Create TextInputEvaluationRoot");
            if (presenter.transform.parent != null)
                hostObj.transform.SetParent(presenter.transform.parent, false);
            evalController = Undo.AddComponent<KanaTextInputEvaluationController>(hostObj);
        }

        KanaRingInputMethodAdapter adapter = hostObj.GetComponent<KanaRingInputMethodAdapter>();
        if (adapter == null)
            adapter = Undo.AddComponent<KanaRingInputMethodAdapter>(hostObj);

        SerializedObject adapterSo = new SerializedObject(adapter);
        adapterSo.FindProperty("ringController").objectReferenceValue = controller;
        adapterSo.FindProperty("ringLayout").objectReferenceValue = layout;
        adapterSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        adapterSo.FindProperty("textInputController").objectReferenceValue = textInput;
        adapterSo.ApplyModifiedProperties();

        SerializedObject evalSo = new SerializedObject(evalController);
        evalSo.FindProperty("inputMethodAdapterComponent").objectReferenceValue = adapter;
        evalSo.ApplyModifiedProperties();

        KanaTextInputEvaluationView view = hostObj.GetComponent<KanaTextInputEvaluationView>();
        if (view == null)
            view = Undo.AddComponent<KanaTextInputEvaluationView>(hostObj);

        KanaEvaluationKISInputAdapter kisInputAdapter = hostObj.GetComponent<KanaEvaluationKISInputAdapter>();
        if (kisInputAdapter == null)
            kisInputAdapter = Undo.AddComponent<KanaEvaluationKISInputAdapter>(hostObj);

        SerializedObject kisInputSo = new SerializedObject(kisInputAdapter);
        kisInputSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        kisInputSo.FindProperty("ringController").objectReferenceValue = controller;
        kisInputSo.ApplyModifiedProperties();

        Canvas targetCanvas = presenter.KeyboardRect != null
            ? presenter.KeyboardRect.GetComponentInParent<Canvas>()
            : Object.FindObjectOfType<Canvas>(true);

        GameObject switcherObj = SetupModeSwitcherInternal(presenter, controller, layout, evalController, view, targetCanvas);
        KanaTextInputModeSwitcherView switcherView = switcherObj != null ? switcherObj.GetComponent<KanaTextInputModeSwitcherView>() : null;

        SerializedObject viewSo = new SerializedObject(view);
        viewSo.FindProperty("controller").objectReferenceValue = evalController;
        viewSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        viewSo.FindProperty("kisInputAdapter").objectReferenceValue = kisInputAdapter;
        viewSo.FindProperty("modeSwitcherView").objectReferenceValue = switcherView;
        viewSo.FindProperty("targetCanvas").objectReferenceValue = targetCanvas;
        viewSo.ApplyModifiedProperties();

        EditorUtility.SetDirty(hostObj);
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = hostObj;

        Debug.Log("[KanaKeyboardSceneSetupEditor] 文字入力評価モード（TextInputEvaluationRoot）およびゲーム内方式切替UI（TextInputModeSwitcher）をセットアップしました。既定は通常入力モード（startInEvaluationMode=false）です。");
    }

    [MenuItem("Tools/Kalmia/TextInput/Setup In-Game Mode Switcher In Current Scene")]
    public static void SetupInGameModeSwitcherInCurrentScene()
    {
        KanaKeyboardPresenter presenter = Object.FindObjectOfType<KanaKeyboardPresenter>(true);
        KanaRingController controller = Object.FindObjectOfType<KanaRingController>(true);
        KanaRingLayout layout = Object.FindObjectOfType<KanaRingLayout>(true);
        KanaTextInputEvaluationController evalController = Object.FindObjectOfType<KanaTextInputEvaluationController>(true);
        KanaTextInputEvaluationView evalView = Object.FindObjectOfType<KanaTextInputEvaluationView>(true);

        if (presenter == null || controller == null)
        {
            EditorUtility.DisplayDialog(
                "In-Game Mode Switcher Setup",
                "現在のシーンに KanaKeyboardPresenter または KanaRingController が見つかりませんでした。\nKIS DEV シーンを開いた状態で実行してください。",
                "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Setup In-Game TextInput Mode Switcher");

        Canvas targetCanvas = presenter.KeyboardRect != null
            ? presenter.KeyboardRect.GetComponentInParent<Canvas>()
            : Object.FindObjectOfType<Canvas>(true);

        GameObject switcherObj = SetupModeSwitcherInternal(presenter, controller, layout, evalController, evalView, targetCanvas);
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = switcherObj;

        Debug.Log("[KanaKeyboardSceneSetupEditor] ゲーム内方式切替UI（TextInputModeSwitcher）のセットアップと参照接続を完了しました。");
    }

    private static GameObject SetupModeSwitcherInternal(
        KanaKeyboardPresenter presenter,
        KanaRingController controller,
        KanaRingLayout layout,
        KanaTextInputEvaluationController evalController,
        KanaTextInputEvaluationView evalView,
        Canvas targetCanvas)
    {
        KanaTextInputModeSwitcherView switcher = Object.FindObjectOfType<KanaTextInputModeSwitcherView>(true);
        GameObject switcherObj;
        if (switcher != null)
        {
            switcherObj = switcher.gameObject;
        }
        else
        {
            switcherObj = new GameObject("TextInputModeSwitcher");
            Undo.RegisterCreatedObjectUndo(switcherObj, "Create TextInputModeSwitcher");
            if (presenter.transform.parent != null)
                switcherObj.transform.SetParent(presenter.transform.parent, false);
            switcher = Undo.AddComponent<KanaTextInputModeSwitcherView>(switcherObj);
        }

        KanaEvaluationKISInputAdapter switcherKis = switcherObj.GetComponent<KanaEvaluationKISInputAdapter>();
        if (switcherKis == null)
            switcherKis = Undo.AddComponent<KanaEvaluationKISInputAdapter>(switcherObj);

        SerializedObject kisSo = new SerializedObject(switcherKis);
        kisSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        kisSo.FindProperty("ringController").objectReferenceValue = controller;
        kisSo.ApplyModifiedProperties();

        SerializedObject swSo = new SerializedObject(switcher);
        swSo.FindProperty("ringController").objectReferenceValue = controller;
        swSo.FindProperty("ringLayout").objectReferenceValue = layout;
        swSo.FindProperty("keyboardPresenter").objectReferenceValue = presenter;
        swSo.FindProperty("evaluationController").objectReferenceValue = evalController;
        swSo.FindProperty("evaluationView").objectReferenceValue = evalView;
        swSo.FindProperty("kisInputAdapter").objectReferenceValue = switcherKis;
        swSo.FindProperty("targetCanvas").objectReferenceValue = targetCanvas;
        swSo.ApplyModifiedProperties();

        EditorUtility.SetDirty(switcherObj);
        return switcherObj;
    }
}
