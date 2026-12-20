using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(KanaRingLayout))]
public class KanaRingLayoutEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        KanaRingLayout layout = (KanaRingLayout)target;
        EditorGUILayout.Space(8f);

        KanaRingController controller = layout.GetComponentInChildren<KanaRingController>(true);
        if (controller == null)
            controller = layout.GetComponentInParent<KanaRingController>();

        float hysteresis = controller != null ? controller.SubRingCandidateHysteresis : 4f;
        KanaLayoutDiagnosticReport report = layout.DiagnoseLayout(hysteresis);
        layout.GetMainLayoutLocalBounds(out Vector2 boundsMin, out Vector2 boundsMax);
        Vector2 totalSize = boundsMax - boundsMin;

        bool hasWarning = report.HasRowOverlap || report.HasSubRingOverlap || report.HasMainToEditOverlap;
        MessageType msgType = hasWarning ? MessageType.Warning : MessageType.Info;

        string sideLabel = layout.EditPanelSide == KanaEditPanelSide.Left ? "左配置" : "右配置";
        string shapeLabel = layout.IsDialMode
            ? $"Dial (黒電話ダイヤル / Circle表示流用 / 方向:{layout.DialDirection} / ストッパー:{layout.DialStopperAngleDeg:F1}°)"
            : (layout.KeyShape == KanaKeyShape.Sector ? "Sector (扇形)" : "Circle (円形)");
        string summary =
            $"[方式・形状] {shapeLabel}\n" +
            $"[メインリング] 隣接中心距離: {report.RowAdjacentCenterDistance:F1} / 直径: {layout.RowKeyDiameter:F1} / 余白: {report.RowGap:F1}\n" +
            $"[サブリング] 中央-周辺余白: {report.SubCenterToOuterGap:F1} / 周辺間余白: {report.SubOuterAdjacentGap:F1} (ヒステリシス: {hysteresis:F1})\n" +
            $"[干渉・外接 ({sideLabel})] リング-編集キー余白: {report.MainRingToEditPanelGap:F1} / メイン全体サイズ: {totalSize.x:F1} x {totalSize.y:F1}";

        if (layout.UsesSectorShape)
        {
            layout.GetMainSectorRadii(out float mIn, out float mOut);
            layout.GetSubSectorRadii(out float sCenter, out float sIn, out float sOut);
            summary += $"\n[Sector半径] メイン: 内R={mIn:F1} / 外R={mOut:F1} | サブ: 中央R={sCenter:F1} / 外周内R={sIn:F1} / 外周外R={sOut:F1}";
        }

        if (report.HasRowOverlap)
            summary += "\n⚠ 行キーの間隔が狭すぎます。mainRingRadiusを広げるかrowKeyDiameterを小さくしてください。";
        if (report.HasSubRingOverlap)
            summary += "\n⚠ サブリング候補が近接/重複しています。subRingRadiusとcandidateKeyDiameterを調整してください。";
        if (report.HasMainToEditOverlap)
            summary += $"\n⚠ メインリングと編集キー({sideLabel})が近接/干渉しています。editPanelOffset.xを調整してください。";

        EditorGUILayout.HelpBox(summary, msgType);

        if (GUILayout.Button("寸法・形状を既存キーへ反映（再生成なし）"))
        {
            ApplyLayoutOnlyWithUndo(layout, controller);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("キーボードUIを生成 / 再構築"))
        {
            RebuildWithUndo(layout, controller);
        }

        if (GUILayout.Button("生成物をクリア"))
        {
            ClearWithUndo(layout);
        }
        EditorGUILayout.EndHorizontal();
    }

    private static void ApplyLayoutOnlyWithUndo(KanaRingLayout layout, KanaRingController controller)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Apply Kana Ring Layout Dimensions");

        RectTransform[] rects = layout.GetComponentsInChildren<RectTransform>(true);
        for (int i = 0; i < rects.Length; i++)
            Undo.RecordObject(rects[i], "Update Key RectTransform");

        BoxCollider[] colliders = layout.GetComponentsInChildren<BoxCollider>(true);
        for (int i = 0; i < colliders.Length; i++)
            Undo.RecordObject(colliders[i], "Update Key BoxCollider");

        if (!layout.ApplyLayoutOnly(controller))
        {
            Debug.LogWarning("[KanaRingLayoutEditor] 反映対象の生成済みキーが見つかりませんでした。先に『キーボードUIを生成 / 再構築』を実行してください。", layout);
        }
        else
        {
            EditorUtility.SetDirty(layout);
            Debug.Log("[KanaRingLayoutEditor] 現在のInspector寸法を既存キー（RectTransform / Font / Collider）へ反映しました。", layout);
        }

        Undo.CollapseUndoOperations(undoGroup);
    }

    private static void RebuildWithUndo(KanaRingLayout layout, KanaRingController controller)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Rebuild Kana Ring Keyboard UI");

        KanaRowEntry[] rows = controller != null ? controller.GetRowEntries() : KanaTable.CreateDefaultRows();
        layout.Rebuild(
            controller,
            rows,
            created => Undo.RegisterCreatedObjectUndo(created, "Create Kana Key"),
            destroyed => Undo.DestroyObjectImmediate(destroyed));

        EditorUtility.SetDirty(layout);
        if (controller != null)
            EditorUtility.SetDirty(controller);

        Undo.CollapseUndoOperations(undoGroup);
    }

    private static void ClearWithUndo(KanaRingLayout layout)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Clear Generated Kana Keys");

        layout.ClearGeneratedKeys(destroyed => Undo.DestroyObjectImmediate(destroyed));
        EditorUtility.SetDirty(layout);

        Undo.CollapseUndoOperations(undoGroup);
    }
}
