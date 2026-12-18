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

        float adjacentDist = layout.GetAdjacentRowCenterDistance(10);
        float gap = adjacentDist - layout.RowKeyDiameter;
        MessageType msgType = gap >= 4f ? MessageType.Info : MessageType.Warning;
        EditorGUILayout.HelpBox(
            $"10行配置時の隣接中心間距離: {adjacentDist:F1} / キー直径: {layout.RowKeyDiameter:F1} / 余白: {gap:F1}",
            msgType);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("キーボードUIを生成 / 再構築"))
        {
            RebuildWithUndo(layout);
        }

        if (GUILayout.Button("生成物をクリア"))
        {
            ClearWithUndo(layout);
        }
        EditorGUILayout.EndHorizontal();
    }

    private static void RebuildWithUndo(KanaRingLayout layout)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Rebuild Kana Ring Keyboard UI");

        KanaRingController controller = layout.GetComponentInChildren<KanaRingController>(true);
        if (controller == null)
            controller = layout.GetComponentInParent<KanaRingController>();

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
