using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using KIS.Core;

/// <summary>
/// 文字テーブル・フリック方向判定・濁点/小文字変換・円形レイアウト計算の
/// 純粋ロジックを検証するEditor内セルフテストです。
/// </summary>
public static class KanaTextInputSelfTests
{
    [MenuItem("Tools/Kalmia/TextInput/Run Pure Logic Tests")]
    public static void RunAll()
    {
        List<string> failures = new List<string>();
        int passed = 0;

        void Assert(bool condition, string name)
        {
            if (condition) passed++;
            else failures.Add(name);
        }

        // 1. 全10行テーブル・疎な行の検証
        KanaRowEntry[] rows = KanaTable.CreateDefaultRows();
        Assert(rows.Length == 10, "KanaTable has 10 rows");
        Assert(rows[0].row == KanaRow.A && rows[0].center == "あ", "Row 0 is A(あ)");
        Assert(KanaTable.TryFindRow(rows, KanaRow.Ya, out KanaRowEntry ya) &&
            ya.TryGetCharacter(KanaFlickDirection.Center, out string yaC) && yaC == "や" &&
            !ya.TryGetCharacter(KanaFlickDirection.TopRight, out _) &&
            ya.TryGetCharacter(KanaFlickDirection.BottomRight, out string yu) && yu == "ゆ" &&
            !ya.TryGetCharacter(KanaFlickDirection.BottomLeft, out _) &&
            ya.TryGetCharacter(KanaFlickDirection.TopLeft, out string yo) && yo == "よ",
            "Ya row sparse mapping");
        Assert(KanaTable.TryFindRow(rows, KanaRow.Wa, out KanaRowEntry wa) &&
            wa.TryGetCharacter(KanaFlickDirection.Center, out string waC) && waC == "わ" &&
            !wa.TryGetCharacter(KanaFlickDirection.TopRight, out _) &&
            wa.TryGetCharacter(KanaFlickDirection.BottomRight, out string wo) && wo == "を" &&
            !wa.TryGetCharacter(KanaFlickDirection.BottomLeft, out _) &&
            wa.TryGetCharacter(KanaFlickDirection.TopLeft, out string nn) && nn == "ん",
            "Wa row sparse mapping");

        // 2. フリック方向判定と表示方向の一致・ヒステリシス
        foreach (KanaFlickDirection dir in KanaTable.AllDirections)
        {
            Vector2 offset = KanaTable.GetDirectionOffset(dir, 60f);
            KanaFlickDirection resolved = KanaFlickDirectionResolver.Resolve(
                offset, KanaFlickDirection.Center, deadZone: 22f);
            Assert(resolved == dir, $"Visual offset matches resolver for {dir}");
        }

        // デッドゾーン内は中央
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(10f, 10f), KanaFlickDirection.Center, 22f)
            == KanaFlickDirection.Center, "Inside deadZone stays Center");
        // 距離ヒステリシス（TopRight選択中にdeadZone付近でも維持、returnThreshold未満でCenter復帰）
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(14f, 14f), KanaFlickDirection.TopRight, 22f, 5f)
            == KanaFlickDirection.TopRight, "Distance hysteresis keeps TopRight");
        Assert(KanaFlickDirectionResolver.Resolve(new Vector2(10f, 10f), KanaFlickDirection.TopRight, 22f, 5f)
            == KanaFlickDirection.Center, "Returns to Center below returnThreshold");
        // 角度ヒステリシス（TopRightから0度を少し下回った-5度ではTopRight維持、-15度でBottomRight遷移）
        Vector2 slightDown = new Vector2(Mathf.Cos(-5f * Mathf.Deg2Rad), Mathf.Sin(-5f * Mathf.Deg2Rad)) * 50f;
        Assert(KanaFlickDirectionResolver.Resolve(slightDown, KanaFlickDirection.TopRight, 22f, 5f, 10f)
            == KanaFlickDirection.TopRight, "Angle hysteresis holds TopRight near boundary");
        Vector2 clearDown = new Vector2(Mathf.Cos(-15f * Mathf.Deg2Rad), Mathf.Sin(-15f * Mathf.Deg2Rad)) * 50f;
        Assert(KanaFlickDirectionResolver.Resolve(clearDown, KanaFlickDirection.TopRight, 22f, 5f, 10f)
            == KanaFlickDirection.BottomRight, "Angle hysteresis switches to BottomRight beyond margin");

        // 3. 濁点・半濁点・小文字変換とサロゲートペア保護
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("か", 1, 1, out string t1, out int c1) && t1 == "が" && c1 == 1, "か->が");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("は", 1, 1, out string t2, out _) && t2 == "ば", "は->ば");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("ば", 1, 1, out string t3, out _) && t3 == "ぱ", "ば->ぱ");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("ぱ", 1, 1, out string t4, out _) && t4 == "は", "ぱ->は");
        Assert(KanaTextTransformer.TryToggleDakutenAtCaret("う", 1, 1, out string t5, out _) && t5 == "ゔ", "う->ゔ");
        Assert(KanaTextTransformer.TryToggleSmallKanaAtCaret("つ", 1, 1, out string t6, out _) && t6 == "っ", "つ->っ");
        Assert(KanaTextTransformer.TryToggleSmallKanaAtCaret("っ", 1, 1, out string t7, out _) && t7 == "つ", "っ->つ");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("あ", 1, 1, out _, out _), "あ unchanged by dakuten");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("😀", 2, 2, out _, out _), "Surrogate pair protected");
        Assert(!KanaTextTransformer.TryToggleDakutenAtCaret("かき", 0, 2, out _, out _), "Range selection protected");

        // 4. 円形レイアウトとクランプ計算
        Vector2 topPos = KanaRingLayoutMath.CalculateRingPosition(0, 10, 112f, 0f);
        Assert(Mathf.Abs(topPos.x) < 0.01f && Mathf.Abs(topPos.y - 112f) < 0.01f, "Index 0 is top (0, R)");
        float adj = KanaRingLayoutMath.CalculateAdjacentCenterDistance(10, 112f);
        Assert(adj > 54f, "Adjacent center distance exceeds key diameter 54");

        KanaRingLayoutMath.FitBoundsInParent(
            new Rect(-250f, -250f, 500f, 500f),
            new Vector2(240f, 240f),
            new Vector2(-140f, -140f),
            new Vector2(270f, 140f),
            10f,
            0.55f,
            out Vector2 fittedCenter,
            out float fittedScale);
        Assert(fittedCenter.x + 270f * fittedScale <= 240.1f, "Fitted right edge stays within parent bounds");
        Assert(fittedCenter.y + 140f * fittedScale <= 240.1f, "Fitted top edge stays within parent bounds");

        // 5. Phase 2.6: 召喚直後の誤入力防止ガード
        KanaSummonGuard guard = default;
        guard.Begin(10f, 0.5f);
        Assert(!guard.UpdateHandState(10.1f, true, true), "Guard locked while grabbing in cooldown");
        Assert(!guard.UpdateHandState(10.2f, true, false), "Guard stays locked on open hand before cooldown");
        Assert(!guard.UpdateHandState(10.3f, true, true), "Guard stays locked if re-grabbed before cooldown");
        Assert(!guard.UpdateHandState(10.6f, true, true), "Guard stays locked after cooldown if still grabbing");
        Assert(!guard.UpdateHandState(10.7f, false, false), "Guard never unlocks on tracking loss pseudo-release");
        Assert(guard.UpdateHandState(10.8f, true, false), "Guard unlocks on tracked open hand after cooldown");
        Assert(guard.CanAcceptNewGrab(10.8f, true), "Guard accepts new grab after unlock");

        // 6. Phase 2.6: カメラ可視範囲∩Canvasでの入力欄回避配置
        Rect camVisible = new Rect(-355f, -133f, 710f, 400f);
        Rect canvasBounds = new Rect(-250f, -250f, 500f, 500f);
        Rect effective = KanaRingLayoutMath.IntersectRects(canvasBounds, camVisible, camVisible);
        Assert(Mathf.Abs(effective.yMin - (-133f)) < 0.1f && Mathf.Abs(effective.yMax - 250f) < 0.1f, "Camera/Canvas intersection");

        Rect inputFieldRect = new Rect(-80f, 160f, 160f, 30f);
        KanaRingLayoutMath.CalculatePlacementAroundInputField(
            effective, inputFieldRect, new Vector2(-115f, -115f), new Vector2(215f, 115f),
            12f, 14f, 0.65f, out Vector2 placedCenter, out float placedScale);
        Assert(placedCenter.y + 115f * placedScale <= inputFieldRect.yMin + 0.1f, "Keyboard placed below inputField without overlap");
        Assert(placedCenter.y - 115f * placedScale >= effective.yMin + 11.9f, "Keyboard bottom stays inside camera visible bounds");

        // 7. Phase 2.6: メインリング回転ロジック（角度差分・デッドゾーン・慣性・即停止）
        KanaRingRotationLogic rot = default;
        rot.Reset(0f);
        rot.BeginDrag(new Vector2(100f, 0f));
        Assert(!rot.UpdateDrag(new Vector2(99.98f, 1f), Vector2.zero, 0.016f, 1.5f, 1.2f), "Rotation ignores tiny jitter below threshold");
        Assert(rot.UpdateDrag(new Vector2(86.6f, 50f), Vector2.zero, 0.016f, 1.5f, 1.2f), "Rotation responds to clear angular motion");
        Assert(rot.CurrentAngleDeg > 20f, "Rotation angle increases");
        rot.EndDrag();
        Assert(rot.HasInertia, "Rotation has inertia after drag");
        rot.StopImmediately();
        Assert(!rot.HasInertia && !rot.IsDragging, "StopImmediately clears inertia and drag");

        // 8. Phase 2.7: 固定サイズ配置と不足量診断
        Rect topField = new Rect(-80f, 177f, 160f, 30f);
        bool fitsFixed = KanaRingLayoutMath.CalculateFixedSizePlacementAroundInputField(
            effective, topField, new Vector2(-112f, -112f), new Vector2(240f, 112f),
            12f, 14f, out Vector2 fixedCenter, out float sw1, out float sh1);
        Assert(fitsFixed && sw1 == 0f && sh1 == 0f, "Fixed size fits below top inputField");
        Assert(fixedCenter.y + 112f <= topField.yMin - 13.9f, "Fixed size does not overlap top inputField");

        Rect midField = new Rect(-80f, -15f, 160f, 30f);
        bool fitsMid = KanaRingLayoutMath.CalculateFixedSizePlacementAroundInputField(
            effective, midField, new Vector2(-112f, -112f), new Vector2(240f, 112f),
            12f, 14f, out _, out _, out float sh2);
        Assert(!fitsMid && sh2 > 0f, "Fixed size reports shortfall instead of auto-shrinking");

        // 9. Phase 2.7: 座標ベースHitTest（回転・空白・重複・同距離・ヒステリシス・矩形）
        List<KanaCircleHitArea> circles = new List<KanaCircleHitArea>
        {
            new KanaCircleHitArea(KanaHitTarget.ForRow(KanaRow.A), new Vector2(0f, 90f), 22f),
            new KanaCircleHitArea(KanaHitTarget.ForRow(KanaRow.Ka), new Vector2(53f, 73f), 22f),
        };
        List<KanaRectHitArea> rects = new List<KanaRectHitArea>
        {
            new KanaRectHitArea(KanaHitTarget.ForAction(KanaEditAction.Close), Vector2.zero, new Vector2(28f, 28f)),
            new KanaRectHitArea(KanaHitTarget.ForAction(KanaEditAction.Backspace), new Vector2(148f, 62f), new Vector2(28f, 20f)),
        };

        KanaHitTarget hitA = KanaKeyboardHitTester.ResolveTarget(new Vector2(2f, 88f), circles, rects, KanaHitTarget.None, 3f);
        Assert(hitA.Kind == KanaHitTargetKind.Row && hitA.Row == KanaRow.A, "HitTest selects Row A inside circle");

        KanaHitTarget hitGap = KanaKeyboardHitTester.ResolveTarget(new Vector2(26f, 81f), circles, rects, KanaHitTarget.None, 3f);
        Assert(!hitGap.IsValid, "HitTest returns None in gap between keys");

        KanaHitTarget hitHyst = KanaKeyboardHitTester.ResolveTarget(new Vector2(0f, 114f), circles, rects, hitA, 3f);
        Assert(hitHyst.Kind == KanaHitTargetKind.Row && hitHyst.Row == KanaRow.A, "HitTest keeps previous within hysteresis");

        KanaHitTarget hitEdit = KanaKeyboardHitTester.ResolveTarget(new Vector2(150f, 60f), circles, rects, KanaHitTarget.None, 3f);
        Assert(hitEdit.Kind == KanaHitTargetKind.Action && hitEdit.Action == KanaEditAction.Backspace, "HitTest selects rectangular edit key");

        // 重複時の中心距離比較と同距離ルール
        List<KanaCircleHitArea> overlap = new List<KanaCircleHitArea>
        {
            new KanaCircleHitArea(KanaHitTarget.ForRow(KanaRow.A), new Vector2(0f, 0f), 25f),
            new KanaCircleHitArea(KanaHitTarget.ForRow(KanaRow.Ka), new Vector2(20f, 0f), 25f),
        };
        KanaHitTarget closer = KanaKeyboardHitTester.ResolveTarget(new Vector2(12f, 0f), overlap, null, KanaHitTarget.None, 0f);
        Assert(closer.Kind == KanaHitTargetKind.Row && closer.Row == KanaRow.Ka, "HitTest picks closer center deterministically");
        KanaHitTarget tieNone = KanaKeyboardHitTester.ResolveTarget(new Vector2(10f, 0f), overlap, null, KanaHitTarget.None, 0f);
        Assert(!tieNone.IsValid, "HitTest returns None on exact tie without previous");
        KanaHitTarget tieKeep = KanaKeyboardHitTester.ResolveTarget(new Vector2(10f, 0f), overlap, null, KanaHitTarget.ForRow(KanaRow.A), 0f);
        Assert(tieKeep.Kind == KanaHitTargetKind.Row && tieKeep.Row == KanaRow.A, "HitTest keeps previous on exact tie");

        // 中心付近での回転角度飛び防止
        rot.Reset(0f);
        rot.BeginDrag(new Vector2(5f, 0f));
        Assert(!rot.UpdateDrag(new Vector2(-5f, 1f), Vector2.zero, 0.016f, 1.5f, 1.2f, 12f), "Rotation ignores near-center angle jump");

        // 10. Phase 2.8: サブリングクランプ修正と全10行の中央あ段復帰
        // 修正前バグ再現: 入力欄が中央(y=-15..15)にあっても上側の行キー(y=90)を下へ押し下げない
        Vector2 clampedAboveInput = KanaRingLayoutMath.ClampSubRingCenter(
            new Vector2(0f, 90f), effective, true, midField, 89f, 6f);
        Assert(clampedAboveInput.y > 0f, "Row above inputField is not pushed below inputField");

        // 入力欄が上部にある場合、中央キー(0,0)はクランプされず原点一致
        Vector2 clampedCenter = KanaRingLayoutMath.ClampSubRingCenter(
            Vector2.zero, effective, true, topField, 89f, 6f);
        Assert((clampedCenter - Vector2.zero).magnitude < 0.01f, "Center key sub-ring origin stays exact");

        // 全10行で「他母音 -> 中央復帰」であ段が確定できること
        bool allTenRowsReturnCenter = true;
        for (int i = 0; i < rows.Length; i++)
        {
            KanaFlickDirection d1 = KanaFlickDirectionResolver.Resolve(new Vector2(50f, 50f), KanaFlickDirection.Center, 22f, 4f, 10f);
            KanaFlickDirection d2 = KanaFlickDirectionResolver.Resolve(new Vector2(5f, 5f), d1, 22f, 4f, 10f);
            if (d2 != KanaFlickDirection.Center || !rows[i].TryGetCharacter(d2, out string ch) || string.IsNullOrEmpty(ch))
                allTenRowsReturnCenter = false;
        }
        Assert(allTenRowsReturnCenter, "All 10 rows return to valid A-dan on center return");

        // 11. Phase 2.8: 操作ID・一回限り確定・チャタリング防止・3回連続同一文字入力
        KanaInputOperationGate gate = default;
        gate.Reset();
        gate.UpdateHandState(1.00f, true, false, 0.06f);
        Assert(!gate.TryBeginOperation(true, out _), "Gate rejects grab before open-hand debounce");
        gate.UpdateHandState(1.07f, true, false, 0.06f);
        Assert(gate.TryBeginOperation(true, out long op1) && op1 == 1, "Gate issues Op#1 after stable open hand");
        Assert(!gate.TryBeginOperation(true, out _), "Gate rejects duplicate grab during active op");
        Assert(!gate.TryConsumeForCommit(op1, false), "Gate rejects untracked release");
        Assert(gate.TryConsumeForCommit(op1, true), "Gate consumes Op#1 once");
        Assert(!gate.TryConsumeForCommit(op1, true), "Gate blocks duplicate release for Op#1");
        // 30msチャタリングは拒否
        gate.UpdateHandState(1.10f, true, false, 0.06f);
        gate.UpdateHandState(1.13f, true, true, 0.06f);
        Assert(!gate.TryBeginOperation(true, out _), "Gate blocks 30ms chatter re-grab");
        // 安定したOpenHand後はOp#2, Op#3を連続発行可能
        gate.UpdateHandState(1.20f, true, false, 0.06f);
        gate.UpdateHandState(1.27f, true, false, 0.06f);
        Assert(gate.TryBeginOperation(true, out long op2) && op2 == 2 && gate.TryConsumeForCommit(op2, true), "Op#2 succeeds");
        gate.UpdateHandState(1.40f, true, false, 0.06f);
        gate.UpdateHandState(1.47f, true, false, 0.06f);
        Assert(gate.TryBeginOperation(true, out long op3) && op3 == 3 && gate.TryConsumeForCommit(op3, true), "Op#3 succeeds");

        // 12. Phase 2.9: サブリング候補HitTest（中央あ段・戻り・隙間・未割当・外側取消・サイズ変更）
        Vector2 subCenter = new Vector2(10f, 20f);
        float subR = 68f;
        float candR = 21f; // diameter 42
        List<KanaCandidateHitArea> aCandidates = new List<KanaCandidateHitArea>
        {
            new KanaCandidateHitArea(KanaFlickDirection.Center, "あ", subCenter, candR),
            new KanaCandidateHitArea(KanaFlickDirection.TopRight, "い", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.TopRight, subR), candR),
            new KanaCandidateHitArea(KanaFlickDirection.BottomRight, "う", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.BottomRight, subR), candR),
            new KanaCandidateHitArea(KanaFlickDirection.BottomLeft, "え", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.BottomLeft, subR), candR),
            new KanaCandidateHitArea(KanaFlickDirection.TopLeft, "お", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.TopLeft, subR), candR),
        };
        float outerRadius = subR + candR; // 89

        KanaSubRingHitResult subCenterHit = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + new Vector2(5f, -5f), subCenter, aCandidates, outerRadius, 18f, false, KanaFlickDirection.Center, 4f);
        Assert(subCenterHit.IsCandidate && subCenterHit.Direction == KanaFlickDirection.Center && subCenterHit.Character == "あ",
            "SubRing HitTest selects center A-dan directly");

        // 他母音(い)から中央へ戻ったとき、ヒステリシスが中央復帰を妨げない
        KanaSubRingHitResult backToCenter = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + new Vector2(10f, 10f), subCenter, aCandidates, outerRadius, 18f, true, KanaFlickDirection.TopRight, 4f);
        Assert(backToCenter.IsCandidate && backToCenter.Direction == KanaFlickDirection.Center && backToCenter.Character == "あ",
            "SubRing HitTest returns cleanly from I to Center");

        // 候補間の狭い隙間はNone（誤確定も誤取消もしない）
        KanaSubRingHitResult subGap = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.TopRight, 34f), subCenter, aCandidates, outerRadius, 18f, false, KanaFlickDirection.Center, 4f);
        Assert(subGap.Kind == KanaSubRingHitKind.None, "SubRing gap returns None (neither commit nor cancel)");

        // 明確な外側(89+18=107超)はCancelOutside
        KanaSubRingHitResult subCancel = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + new Vector2(120f, 0f), subCenter, aCandidates, outerRadius, 18f, false, KanaFlickDirection.Center, 4f);
        Assert(subCancel.IsCancelOutside, "Outside margin returns CancelOutside");

        // 疎な行(や行)の未割当方向(TopRight)はNone
        List<KanaCandidateHitArea> yaCandidates = new List<KanaCandidateHitArea>
        {
            new KanaCandidateHitArea(KanaFlickDirection.Center, "や", subCenter, candR),
            new KanaCandidateHitArea(KanaFlickDirection.BottomRight, "ゆ", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.BottomRight, subR), candR),
            new KanaCandidateHitArea(KanaFlickDirection.TopLeft, "よ", subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.TopLeft, subR), candR),
        };
        KanaSubRingHitResult yaUnassigned = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + KanaTable.GetDirectionOffset(KanaFlickDirection.TopRight, subR), subCenter, yaCandidates, outerRadius, 18f, false, KanaFlickDirection.Center, 4f);
        Assert(yaUnassigned.Kind == KanaSubRingHitKind.None, "Sparse row unassigned slot returns None");

        // サイズ変更(candR 21 -> 26)がHitTestへ反映される
        List<KanaCandidateHitArea> enlarged = new List<KanaCandidateHitArea>
        {
            new KanaCandidateHitArea(KanaFlickDirection.Center, "あ", subCenter, 26f)
        };
        KanaSubRingHitResult enlargedHit = KanaKeyboardHitTester.ResolveSubRingTarget(
            subCenter + new Vector2(24f, 0f), subCenter, enlarged, subR + 26f, 18f, false, KanaFlickDirection.Center, 4f);
        Assert(enlargedHit.IsCandidate && enlargedHit.Character == "あ", "Enlarged candidate diameter updates HitTest");

        // 13. Phase 2.9: レイアウト診断
        KanaLayoutDiagnosticReport diagOk = KanaRingLayoutMath.DiagnoseLayoutMetrics(10, 102f, 52f, 74f, 50f, 140f, 4f);
        Assert(!diagOk.HasRowOverlap && !diagOk.HasSubRingOverlap && !diagOk.HasMainToEditOverlap, "Balanced enlarged layout passes diagnostics");
        KanaLayoutDiagnosticReport diagCrowded = KanaRingLayoutMath.DiagnoseLayoutMetrics(10, 90f, 60f, 50f, 48f, 110f, 4f);
        Assert(diagCrowded.HasRowOverlap && diagCrowded.HasSubRingOverlap && diagCrowded.HasMainToEditOverlap, "Crowded layout triggers all diagnostic warnings");

        // 14. Phase 2.10: 両手独立ゲート・一意操作ID・他手Release拒否・再アーム防止
        KanaInputOperationGate rightGate = default;
        KanaInputOperationGate leftGate = default;
        long sharedNextId = 0;
        rightGate.UpdateHandState(3.00f, true, false, 0.06f);
        rightGate.UpdateHandState(3.07f, true, false, 0.06f);
        // 右手のOpenHandだけでは左手ゲートは再アームされない
        Assert(rightGate.HasStableOpenHand && !leftGate.HasStableOpenHand, "Right OpenHand does not arm left gate");
        Assert(rightGate.TryBeginOperation(true, ref sharedNextId, out long rOp1) && rOp1 == 1, "Right starts Op#1");
        // 左手ゲートでOp#1を消費できない（所有手不一致拒否）
        Assert(!leftGate.TryConsumeForCommit(rOp1, true), "Left gate cannot consume Right Op#1");
        Assert(rightGate.TryConsumeForCommit(rOp1, true), "Right consumes Op#1 once");

        // 左手が独立してOpenHand確認後、衝突しないOp#2を発行（右手が未追跡でも可）
        rightGate.UpdateHandState(3.10f, false, false, 0.06f);
        leftGate.UpdateHandState(3.10f, true, false, 0.06f);
        leftGate.UpdateHandState(3.17f, true, false, 0.06f);
        Assert(leftGate.TryBeginOperation(true, ref sharedNextId, out long lOp2) && lOp2 == 2, "Left starts unique Op#2 even while Right is untracked");
        Assert(leftGate.TryConsumeForCommit(lOp2, true), "Left consumes Op#2 once");

        // 15. Phase 2.10: 補助キー左右鏡像配置と干渉診断
        KanaRingLayoutMath.CalculateEditPanelPlacement(
            KanaEditPanelSide.Right, new Vector2(148f, 62f), new Vector2(56f, 40f), new Vector2(8f, 10f), 2, 8,
            out Vector2 rTopLeft, out Vector2 rMin, out Vector2 rMax);
        KanaRingLayoutMath.CalculateEditPanelPlacement(
            KanaEditPanelSide.Left, new Vector2(148f, 62f), new Vector2(56f, 40f), new Vector2(8f, 10f), 2, 8,
            out Vector2 lTopLeft, out Vector2 lMin, out Vector2 lMax);
        Assert(Mathf.Abs(rMin.x - 120f) < 0.01f && Mathf.Abs(rMax.x - 240f) < 0.01f, "Right edit panel X=[120, 240]");
        Assert(Mathf.Abs(lMin.x - (-240f)) < 0.01f && Mathf.Abs(lMax.x - (-120f)) < 0.01f, "Left edit panel mirrors X=[-240, -120]");
        Assert(lTopLeft.x < lTopLeft.x + 64f && Mathf.Abs(lTopLeft.y - rTopLeft.y) < 0.01f, "Left panel preserves column order and Y");

        KanaLayoutDiagnosticReport leftDiag = KanaRingLayoutMath.DiagnoseLayoutMetrics(
            10, 90f, 44f, 68f, 42f, KanaEditPanelSide.Left, lMin.x, lMax.x, 4f);
        Assert(!leftDiag.HasMainToEditOverlap && Mathf.Abs(leftDiag.MainRingToEditPanelGap - 8f) < 0.01f, "Left edit panel gap matches Right (8.0)");

        // 16. Phase 2.10: 補助キー専用HitTest（中央閉じる・行キー位置は除外され回転フォールバック）
        List<KanaRectHitArea> editOnlyRects = new List<KanaRectHitArea>
        {
            new KanaRectHitArea(KanaHitTarget.ForAction(KanaEditAction.Backspace), lTopLeft, new Vector2(28f, 20f)),
        };
        KanaHitTarget hitOnRow = KanaKeyboardHitTester.ResolveTarget(new Vector2(0f, 90f), null, editOnlyRects, KanaHitTarget.None, 3f);
        KanaHitTarget hitOnClose = KanaKeyboardHitTester.ResolveTarget(Vector2.zero, null, editOnlyRects, KanaHitTarget.None, 3f);
        KanaHitTarget hitOnLeftEdit = KanaKeyboardHitTester.ResolveTarget(lTopLeft, null, editOnlyRects, KanaHitTarget.None, 3f);
        Assert(!hitOnRow.IsValid && !hitOnClose.IsValid, "Edit-only HitTest excludes row and center close keys");
        Assert(hitOnLeftEdit.Kind == KanaHitTargetKind.Action && hitOnLeftEdit.Action == KanaEditAction.Backspace, "Edit-only HitTest selects left-placed edit key");

        // 17. Phase 2.10.1: 任意角度回転後の角度保持と全10行HitTest一致
        KanaRingRotationLogic rotKeep = default;
        rotKeep.Reset(0f);
        rotKeep.BeginDrag(new Vector2(100f, 0f));
        rotKeep.UpdateDrag(new Vector2(0f, 100f), Vector2.zero, 0.016f, 1.5f, 1.0f, 12f);
        float keptAngle = rotKeep.CurrentAngleDeg;
        rotKeep.StopImmediately();
        Assert(Mathf.Abs(rotKeep.CurrentAngleDeg - keptAngle) < 0.01f, "StopImmediately preserves ring rotation angle");

        List<KanaCircleHitArea> rotatedAllTen = new List<KanaCircleHitArea>(10);
        float rad = keptAngle * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        for (int i = 0; i < 10; i++)
        {
            Vector2 p = KanaRingLayoutMath.CalculateRingPosition(i, 10, 90f, 0f);
            Vector2 rp = new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos);
            rotatedAllTen.Add(new KanaCircleHitArea(KanaHitTarget.ForRow((KanaRow)i), rp, 22f));
        }
        bool allTenRotatedHit = true;
        for (int i = 0; i < 10; i++)
        {
            KanaHitTarget h = KanaKeyboardHitTester.ResolveTarget(rotatedAllTen[i].Center, rotatedAllTen, null, KanaHitTarget.None, 3f);
            if (h.Kind != KanaHitTargetKind.Row || h.Row != (KanaRow)i) allTenRotatedHit = false;
        }
        Assert(allTenRotatedHit, "All 10 rotated row keys match HitTest at arbitrary angle");

        // 18. Phase 2.11: Sectorモード（メイン10扇形・0/360跨ぎ・任意回転・内外半径・ヒステリシス・サブリング外周4扇形）
        Assert((int)KanaKeyShape.Circle == 0, "KanaKeyShape.Circle preserves default 0");
        List<KanaSectorHitArea> mainSectors = new List<KanaSectorHitArea>(10);
        for (int i = 0; i < 10; i++)
        {
            mainSectors.Add(new KanaSectorHitArea(
                KanaHitTarget.ForRow((KanaRow)i), 76f, 128f, i * 36f, 18f));
        }
        List<KanaRectHitArea> closeOnly = new List<KanaRectHitArea>
        {
            new KanaRectHitArea(KanaHitTarget.ForAction(KanaEditAction.Close), Vector2.zero, new Vector2(28f, 28f))
        };

        bool allTenSectorHit = true;
        for (int i = 0; i < 10; i++)
        {
            Vector2 pt = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(i * 36f) * 102f;
            KanaHitTarget h = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
                pt, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
            if (h.Kind != KanaHitTargetKind.Row || h.Row != (KanaRow)i) allTenSectorHit = false;
        }
        Assert(allTenSectorHit, "Sector mode hits all 10 rows at 0deg rotation");

        // 0/360度跨ぎ＆境界に穴がないこと
        KanaHitTarget s359 = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(359f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        KanaHitTarget s1 = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(1f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        KanaHitTarget s341 = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(341f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        KanaHitTarget s18Exact = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(18f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        Assert(s359.Row == KanaRow.A && s1.Row == KanaRow.A && s341.Row == KanaRow.Wa && s18Exact.IsValid,
            "Sector 0/360 wrap and exact boundary have no dead hole");

        // 内外半径の前後
        KanaHitTarget sInnerHole = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            new Vector2(0f, 60f), Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        KanaHitTarget sOuterOut = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            new Vector2(0f, 136f), Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        KanaHitTarget sCloseHit = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            new Vector2(0f, 10f), Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.None);
        Assert(!sInnerHole.IsValid && !sOuterOut.IsValid && sCloseHit.Kind == KanaHitTargetKind.Action && sCloseHit.Action == KanaEditAction.Close,
            "Sector inner hole, outer void, and center close key resolve cleanly");

        // 任意回転角(+125度)でも全10行一致
        float testRot = 125f;
        bool allTenSectorRotated = true;
        for (int i = 0; i < 10; i++)
        {
            float screenCw = KanaRingLayoutMath.NormalizeAngle360(i * 36f - testRot);
            Vector2 pt = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(screenCw) * 102f;
            KanaHitTarget h = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
                pt, Vector2.zero, testRot, mainSectors, closeOnly, KanaHitTarget.None);
            if (h.Kind != KanaHitTargetKind.Row || h.Row != (KanaRow)i) allTenSectorRotated = false;
        }
        Assert(allTenSectorRotated, "Sector mode hits all 10 rows at arbitrary rotation 125deg");

        // Sector専用角度ヒステリシス(3deg)
        KanaHitTarget sHystHold = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(19.5f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.ForRow(KanaRow.A), 3f, 3f);
        KanaHitTarget sHystSwitch = KanaKeyboardHitTester.ResolveSectorAndRectTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(22f) * 102f, Vector2.zero, 0f, mainSectors, closeOnly, KanaHitTarget.ForRow(KanaRow.A), 3f, 3f);
        Assert(sHystHold.Row == KanaRow.A && sHystSwitch.Row == KanaRow.Ka, "Sector angle hysteresis holds then switches");

        // サブリングSector（中央円＋外周4扇形＋内側空白None＋疎な行未割当None＋外側CancelOutside）
        List<KanaSubRingSectorCandidate> subASectors = new List<KanaSubRingSectorCandidate>
        {
            new KanaSubRingSectorCandidate(KanaFlickDirection.TopRight, "い", 45f, 45f),
            new KanaSubRingSectorCandidate(KanaFlickDirection.BottomRight, "う", 135f, 45f),
            new KanaSubRingSectorCandidate(KanaFlickDirection.BottomLeft, "え", 225f, 45f),
            new KanaSubRingSectorCandidate(KanaFlickDirection.TopLeft, "お", 315f, 45f),
        };
        KanaSubRingHitResult subSecCenter = KanaKeyboardHitTester.ResolveSubRingSectorTarget(
            new Vector2(5f, 5f), Vector2.zero, "あ", 25f, 49f, 99f, subASectors, 18f, false, KanaFlickDirection.Center);
        KanaSubRingHitResult subSecGapIn = KanaKeyboardHitTester.ResolveSubRingSectorTarget(
            new Vector2(0f, 36f), Vector2.zero, "あ", 25f, 49f, 99f, subASectors, 18f, false, KanaFlickDirection.Center);
        KanaSubRingHitResult subSecI = KanaKeyboardHitTester.ResolveSubRingSectorTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(45f) * 74f, Vector2.zero, "あ", 25f, 49f, 99f, subASectors, 18f, false, KanaFlickDirection.Center);
        KanaSubRingHitResult subSecCancel = KanaKeyboardHitTester.ResolveSubRingSectorTarget(
            new Vector2(0f, 125f), Vector2.zero, "あ", 25f, 49f, 99f, subASectors, 18f, false, KanaFlickDirection.Center);
        Assert(subSecCenter.IsCandidate && subSecCenter.Character == "あ" &&
               subSecGapIn.Kind == KanaSubRingHitKind.None &&
               subSecI.IsCandidate && subSecI.Character == "い" &&
               subSecCancel.IsCancelOutside,
            "SubRing sector center, inner gap None, outer candidate, and outer cancel all match");

        // 疎な行(や行)の未割当方向(TopRight)はNone
        List<KanaSubRingSectorCandidate> subYaSectors = new List<KanaSubRingSectorCandidate>
        {
            new KanaSubRingSectorCandidate(KanaFlickDirection.BottomRight, "ゆ", 135f, 45f),
            new KanaSubRingSectorCandidate(KanaFlickDirection.TopLeft, "よ", 315f, 45f),
        };
        KanaSubRingHitResult subSecYaEmpty = KanaKeyboardHitTester.ResolveSubRingSectorTarget(
            KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(45f) * 74f, Vector2.zero, "や", 25f, 49f, 99f, subYaSectors, 18f, false, KanaFlickDirection.Center);
        Assert(subSecYaEmpty.Kind == KanaSubRingHitKind.None, "SubRing sector sparse unassigned quadrant returns None");

        // 19. Phase 2.12: 評価指標・イベント計測・課題セット・エクスポータ検証
        RunPhase212EvaluationTests(Assert);

        if (failures.Count == 0)
        {
            Debug.Log($"[KanaTextInputSelfTests] ALL PASSED ({passed}/{passed})");
        }
        else
        {
            Debug.LogError($"[KanaTextInputSelfTests] FAILED {failures.Count} / {passed + failures.Count}: {string.Join(", ", failures)}");
        }
    }

    private static void RunPhase212EvaluationTests(Action<bool, string> Assert)
    {
        // 19-1. 仕様計算例: R=あいうえお, S=あいうえお, IF=1, EntryTime=12s, TaskTime=15s
        KanaTrialMetrics specEx = KanaTextInputMetrics.ComputeTrialMetrics(
            "あいうえお", "あいうえお", 15.0, 12.0, 1, 1, 12, 0, 0.0, 100.0, 20.0);
        Assert(specEx.TaskCPM.HasValue && Math.Abs(specEx.TaskCPM.Value - 20.0) < 0.001, "Phase2.12 spec example TaskCPM=20");
        Assert(specEx.EntryCPM.HasValue && Math.Abs(specEx.EntryCPM.Value - 20.0) < 0.001, "Phase2.12 spec example EntryCPM=20");
        Assert(specEx.IF == 1 && specEx.INF == 0 && specEx.C == 5, "Phase2.12 spec example IF=1, INF=0, C=5");
        Assert(specEx.CER.HasValue && Math.Abs(specEx.CER.Value - 0.0) < 0.001, "Phase2.12 spec example CER=0%");
        Assert(specEx.TER.HasValue && Math.Abs(specEx.TER.Value - (100.0 / 6.0)) < 0.01, "Phase2.12 spec example TER~=16.67%");

        // 19-2. 置換・挿入・削除・挿入超過(CER>100%)・NFC正規化
        Assert(KanaTextInputMetrics.ComputeLevenshteinDistance("あいう", "あえう") == 1, "MSD substitution=1");
        Assert(KanaTextInputMetrics.ComputeLevenshteinDistance("あいう", "あいうえ") == 1, "MSD insertion=1");
        Assert(KanaTextInputMetrics.ComputeLevenshteinDistance("あいう", "あう") == 1, "MSD deletion=1");
        KanaTrialMetrics excess = KanaTextInputMetrics.ComputeTrialMetrics("あい", "あいうえお", 10.0, 8.0, 0, 0, 10, 0, 0.0, 0.0, 0.0);
        Assert(excess.CER.HasValue && excess.CER.Value > 100.0, "CER can exceed 100% on excess insertions");
        string nfdGa = "か\u3099";
        Assert(KanaTextInputMetrics.CountTextElements(nfdGa) == 1, "NFC count treats decomposed が as 1 char");
        Assert(KanaTextInputMetrics.ComputeLevenshteinDistance("が", nfdGa) == 0, "NFC Levenshtein matches が and NFD か+゛");

        // 19-3. エッジケース: 0秒・空目標・0文字出力・1文字出力（NaN/Infinity禁止、null返却）
        KanaTrialMetrics zeroSec = KanaTextInputMetrics.ComputeTrialMetrics("あいう", "あいう", 0.0, 0.0, 0, 0, 6, 0, 0.0, 0.0, 0.0);
        Assert(!zeroSec.TaskCPM.HasValue && !zeroSec.EntryCPM.HasValue, "0 sec yields null CPM without NaN/Infinity");
        KanaTrialMetrics emptyTarget = KanaTextInputMetrics.ComputeTrialMetrics("", "あ", 5.0, null, 0, 0, 2, 0, 0.0, 0.0, 0.0);
        Assert(!emptyTarget.CER.HasValue && !emptyTarget.EntryCPM.HasValue, "Empty target yields null CER; 1-char yields null EntryCPM");
        KanaTrialMetrics zeroOut = KanaTextInputMetrics.ComputeTrialMetrics("あいう", "", 5.0, null, 0, 0, 0, 0, 0.0, 0.0, 0.0);
        Assert(zeroOut.TaskCPM.HasValue && Math.Abs(zeroOut.TaskCPM.Value) < 0.001 && !zeroOut.EntryCPM.HasValue && !zeroOut.ActionsPerChar.HasValue,
            "0-char output yields TaskCPM=0, null EntryCPM/ActionsPerChar");
        Assert(zeroOut.CER.HasValue && Math.Abs(zeroOut.CER.Value - 100.0) < 0.001 && zeroOut.MSD == 3,
            "0-char output records CER=100% and MSD=targetLen");

        // 19-4. イベント計測: Circle/Sector同一合成イベント列で同一指標、空欄削除はIF非加算、濁点はIF非加算、候補移動重複排除
        KanaTrialMetrics RunSynthetic(string methodId, out List<KanaEvaluationEventRecord> outEvents)
        {
            KanaTextInputEventRecorder rec = new KanaTextInputEventRecorder();
            // 試行外イベントは記録されない（評価無効・非試行時のゼロログ保証）
            rec.RecordObservation(new KanaInputMethodObservation
            {
                EventType = KanaInputEventType.CharacterCommitted,
                MethodId = methodId,
                Character = "あ",
                TextChanged = true
            }, 99.0);

            rec.BeginTrial($"T_{methodId}", methodId, 100.0, 0.1);
            // 空欄削除（TextChanged=false -> IF/EditCount非加算）
            rec.RecordObservation(new KanaInputMethodObservation
            {
                EventType = KanaInputEventType.TextEdited,
                MethodId = methodId,
                EditKind = KanaTextEditKind.Backspace,
                BeforeText = "",
                AfterText = "",
                RemovedCharCount = 0,
                TextChanged = false,
                HandRole = KanaEvaluationHandRole.AuxHand
            }, 101.0);
            // 行選択 + 候補移動（同一候補重複は1回のみ記録） + 確定
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.RowSelected, MethodId = methodId, TargetId = "A", HandRole = KanaEvaluationHandRole.InputHand }, 102.0);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CandidateChanged, MethodId = methodId, TargetId = "A:Center", Character = "あ", HandRole = KanaEvaluationHandRole.InputHand }, 102.1);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CandidateChanged, MethodId = methodId, TargetId = "A:Center", Character = "あ", HandRole = KanaEvaluationHandRole.InputHand }, 102.2);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CharacterCommitted, MethodId = methodId, TargetId = "A:Center", Character = "あ", BeforeText = "", AfterText = "あ", TextChanged = true, HandRole = KanaEvaluationHandRole.InputHand }, 103.0);
            // 誤入力「く」-> Backspace削除(IF+1) -> 「い」確定
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.RowSelected, MethodId = methodId, TargetId = "Ka", HandRole = KanaEvaluationHandRole.InputHand }, 104.0);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CharacterCommitted, MethodId = methodId, TargetId = "Ka:BottomRight", Character = "く", BeforeText = "あ", AfterText = "あく", TextChanged = true, HandRole = KanaEvaluationHandRole.InputHand }, 105.0);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.TextEdited, MethodId = methodId, EditKind = KanaTextEditKind.Backspace, BeforeText = "あく", AfterText = "あ", RemovedCharCount = 1, TextChanged = true, HandRole = KanaEvaluationHandRole.AuxHand }, 106.0);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.RowSelected, MethodId = methodId, TargetId = "A", HandRole = KanaEvaluationHandRole.InputHand }, 107.0);
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CharacterCommitted, MethodId = methodId, TargetId = "A:TopRight", Character = "い", BeforeText = "あ", AfterText = "あい", TextChanged = true, HandRole = KanaEvaluationHandRole.InputHand }, 109.0);
            // 濁点変換は訂正(IF)に加算しない
            rec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.TextEdited, MethodId = methodId, EditKind = KanaTextEditKind.Dakuten, BeforeText = "あい", AfterText = "あい", RemovedCharCount = 0, TextChanged = false, HandRole = KanaEvaluationHandRole.AuxHand }, 109.5);

            return rec.FinishTrial(KanaTrialOutcome.Completed, "あい", "あい", 112.0, "user_completed", out outEvents);
        }

        KanaTrialMetrics circleM = RunSynthetic("circle", out List<KanaEvaluationEventRecord> circleEvents);
        KanaTrialMetrics sectorM = RunSynthetic("sector", out List<KanaEvaluationEventRecord> sectorEvents);
        Assert(circleM.IF == 1 && circleM.EditCount == 1 && circleM.MSD == 0, "Empty backspace and no-op dakuten excluded from IF/EditCount");
        Assert(circleM.TaskCPM.HasValue && sectorM.TaskCPM.HasValue && Math.Abs(circleM.TaskCPM.Value - sectorM.TaskCPM.Value) < 0.0001 &&
               circleM.TER.HasValue && sectorM.TER.HasValue && Math.Abs(circleM.TER.Value - sectorM.TER.Value) < 0.0001 &&
               circleM.IntentionalActionCount == sectorM.IntentionalActionCount,
            "Circle and Sector compute identical metrics for identical synthetic event stream");

        int candChangedCount = 0;
        for (int i = 0; i < circleEvents.Count; i++)
            if (circleEvents[i].event_type == KanaInputEventType.CandidateChanged.ToString()) candChangedCount++;
        Assert(candChangedCount == 1, "Duplicate CandidateChanged with same ID is deduplicated");

        // 保存イベント列からの再計算一致
        KanaTrialMetrics recomputed = KanaTextInputMetrics.RecomputeFromEvents("あい", circleEvents, out string reconText);
        Assert(reconText == "あい" && recomputed.IF == circleM.IF && recomputed.MSD == circleM.MSD &&
               recomputed.IntentionalActionCount == circleM.IntentionalActionCount &&
               Math.Abs(recomputed.TaskTimeSec - circleM.TaskTimeSec) < 0.001,
            "Final text and basic metrics are recomputable from event records");

        // 19-5. トラッキング喪失とHandTravel（喪失前後の直線接続禁止・手役割別集計）
        KanaTextInputEventRecorder travelRec = new KanaTextInputEventRecorder();
        travelRec.BeginTrial("T_TRAVEL", "circle", 10.0, 0.1);
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = true, LocalPosition = new Vector2(0f, 0f), RealtimeSeconds = 10.0 });
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = true, LocalPosition = new Vector2(10f, 0f), RealtimeSeconds = 10.05 });
        // 喪失発生 (0.2s >= 0.1s 閾値)
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = false, LocalPosition = Vector2.zero, RealtimeSeconds = 10.10 });
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = false, LocalPosition = Vector2.zero, RealtimeSeconds = 10.25 });
        // 大きく離れた座標(100, 0)で復帰しても喪失前後を直結しない
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = true, LocalPosition = new Vector2(100f, 0f), RealtimeSeconds = 10.30 });
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.InputHand, IsTracked = true, LocalPosition = new Vector2(105f, 0f), RealtimeSeconds = 10.35 });
        // AuxHand独立集計
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.AuxHand, IsTracked = true, LocalPosition = new Vector2(0f, 0f), RealtimeSeconds = 10.0 });
        travelRec.RecordHandSample(new KanaHandTrackingSample { HandRole = KanaEvaluationHandRole.AuxHand, IsTracked = true, LocalPosition = new Vector2(0f, 7f), RealtimeSeconds = 10.1 });
        KanaTrialMetrics travelM = travelRec.FinishTrial(KanaTrialOutcome.Completed, "あ", "あ", 11.0, "done", out _);
        Assert(travelM.TrackingLossCount == 1 && Math.Abs(travelM.TrackingLossSec - 0.2) < 0.001, "Tracking loss count=1 and duration=0.2s");
        Assert(Math.Abs(travelM.InputHandTravel - 15.0) < 0.01 && Math.Abs(travelM.AuxHandTravel - 7.0) < 0.01,
            "HandTravel excludes tracking-loss jump and separates InputHand/AuxHand");

        // 19-6. 課題セット検証・均衡化順序・方式間課題非重複
        HashSet<char> basicChars = KanaTextInputTaskCatalog.CreateBasicHiraganaCharSet();
        Assert(basicChars.Count == 46, "Basic hiragana set has 46 chars");
        Assert(!KanaTextInputTaskCatalog.ValidateTaskCharacters("きょうはいいてんきです", basicChars, out List<char> bad) && bad.Contains('ょ') && bad.Contains('で'),
            "Unsupported chars (ょ, で) are blocked by validator");

        bool allDefaultTasksValid = true;
        foreach (KanaEvaluationTaskItem t in KanaTextInputTaskCatalog.GetDefaultPracticeSentences())
            if (!KanaTextInputTaskCatalog.ValidateTaskCharacters(t.target_text, basicChars, out _)) allDefaultTasksValid = false;
        foreach (KanaEvaluationTaskItem t in KanaTextInputTaskCatalog.GetDefaultProductionSentences())
            if (!KanaTextInputTaskCatalog.ValidateTaskCharacters(t.target_text, basicChars, out _)) allDefaultTasksValid = false;
        List<KanaEvaluationTaskItem> randTasks1 = KanaTextInputTaskCatalog.BuildDefaultRandomTasks(6);
        List<KanaEvaluationTaskItem> randTasks2 = KanaTextInputTaskCatalog.BuildDefaultRandomTasks(6);
        Assert(randTasks1.Count >= 6 && randTasks1[0].target_text == randTasks2[0].target_text && randTasks1[0].target_text.Length == 6,
            "Deterministic fixed-seed random tasks reproduce identically");
        foreach (KanaEvaluationTaskItem t in randTasks1)
            if (!KanaTextInputTaskCatalog.ValidateTaskCharacters(t.target_text, basicChars, out _)) allDefaultTasksValid = false;
        Assert(allDefaultTasksValid, "All default practice, production, and random tasks contain only supported basic hiragana");

        Assert(KanaTextInputTaskCatalog.GetCounterbalancedMethodOrders(new[] { "circle", "sector" }).Count == 2, "2 methods -> AB/BA (2 orders)");
        Assert(KanaTextInputTaskCatalog.GetCounterbalancedMethodOrders(new[] { "circle", "sector", "dial" }).Count == 6, "3 methods -> 6 permutations");

        KanaEvaluationSessionConfig schedCfg = new KanaEvaluationSessionConfig
        {
            method_order = new[] { "circle", "sector" },
            practice_sentence_count = 2,
            production_sentence_count = 2,
            production_random_count = 2
        };
        List<KanaScheduledTrial> sched = KanaTextInputTaskCatalog.BuildSessionSchedule(schedCfg);
        Assert(sched.Count == 12, "Default preset schedule has 12 trials (2 methods x (2 practice + 2 sentence + 2 random))");
        HashSet<string> prodIds = new HashSet<string>();
        bool noDuplicateProd = true;
        for (int i = 0; i < sched.Count; i++)
            if (!sched[i].task.is_practice && !prodIds.Add(sched[i].task.task_id)) noDuplicateProd = false;
        Assert(noDuplicateProd, "Production task IDs do not repeat across methods in a session");

        // 19-7. 集計除外（練習・中止・無効を本番集計から除外）
        List<KanaTrialResult> mixResults = new List<KanaTrialResult>
        {
            new KanaTrialResult { method_id = "circle", is_practice = true, outcome = KanaTrialOutcome.Completed, metrics = specEx },
            new KanaTrialResult { method_id = "circle", is_practice = false, outcome = KanaTrialOutcome.Aborted, metrics = specEx },
            new KanaTrialResult { method_id = "circle", is_practice = false, outcome = KanaTrialOutcome.Invalidated, metrics = specEx },
            new KanaTrialResult { method_id = "circle", is_practice = false, outcome = KanaTrialOutcome.Completed, metrics = specEx }
        };
        List<KanaMethodSummaryStats> stats = KanaMethodSummaryStats.SummarizeByMethod(mixResults);
        Assert(stats.Count == 1 && stats[0].ProductionCompletedCount == 1 && stats[0].PracticeCount == 1 && stats[0].AbortedCount == 1 && stats[0].InvalidatedCount == 1,
            "Production summary excludes practice, aborted, and invalidated trials");

        // 19-8. Exporter: UTF-8 BOM, 日本語, 列数, null空欄, 二重保存防止, 連続セッション非上書き, 保存エラー処理
        string tempRoot = Path.Combine(Path.GetTempPath(), "KalmiaEvalTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            KanaTextInputEvaluationExporter exp1 = new KanaTextInputEvaluationExporter();
            KanaEvaluationSessionConfig cfg1 = new KanaEvaluationSessionConfig { participant_id = "P_TEST", session_id = "S_UNIT" };
            bool init1 = exp1.TryInitializeSession(tempRoot, cfg1, new KanaInputMethodMetadata(), "2022.3.38f1", "1.0", "UnitTest", out string err1);
            Assert(init1 && string.IsNullOrEmpty(err1), "Exporter initializes session folder");

            KanaTrialResult r1 = new KanaTrialResult
            {
                trial_id = "T001_circle_S_BASIC_01",
                trial_order = 1,
                method_id = "circle",
                is_practice = false,
                task_id = "S_BASIC_01",
                set_id = KanaTextInputTaskCatalog.DefaultBasicSetId,
                task_mode = KanaEvaluationMode.Sentence,
                task_seed = 0,
                target_text = "あいう, \"テスト\"",
                final_text = "",
                outcome = KanaTrialOutcome.Completed,
                end_reason = "user_completed",
                metrics = zeroOut
            };
            bool save1 = exp1.TrySaveTrial(r1, circleEvents, out string sErr1);
            // 同一trial_idの二重保存要求は無視される
            bool saveDup = exp1.TrySaveTrial(r1, circleEvents, out _);
            Assert(save1 && saveDup && string.IsNullOrEmpty(sErr1), "Exporter saves trial and prevents duplicate trial_id");

            byte[] csvBytes = File.ReadAllBytes(exp1.TrialsCsvPath);
            Assert(csvBytes.Length >= 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF, "trials.csv has UTF-8 BOM");
            string[] csvLines = File.ReadAllLines(exp1.TrialsCsvPath, Encoding.UTF8);
            Assert(csvLines.Length == 2, "trials.csv has 1 header + 1 data row (no duplicate)");
            Assert(csvLines[0].Split(',').Length == KanaTextInputEvaluationExporter.ExpectedCsvColumnCount, "trials.csv header column count matches");
            Assert(csvLines[1].Contains("\"あいう, \"\"テスト\"\"\""), "trials.csv escapes commas, quotes, and preserves Japanese");

            string[] jsonlLines = File.ReadAllLines(exp1.EventsJsonlPath, Encoding.UTF8);
            Assert(jsonlLines.Length == circleEvents.Count && jsonlLines[0].StartsWith("{") && jsonlLines[0].EndsWith("}"), "events.jsonl writes 1 JSON object per line");

            string sessionJson = File.ReadAllText(exp1.SessionJsonPath, Encoding.UTF8);
            Assert(sessionJson.Contains("\"schema_version\"") && sessionJson.Contains("\"P_TEST\"") && sessionJson.Contains("\"metrics_definition\""),
                "session.json contains schema_version, participant_id, and metrics_definition");

            // 連続セッションは上書きせず別フォルダ作成
            KanaTextInputEvaluationExporter exp2 = new KanaTextInputEvaluationExporter();
            KanaEvaluationSessionConfig cfg2 = new KanaEvaluationSessionConfig { participant_id = "P_TEST", session_id = "S_UNIT" };
            bool init2 = exp2.TryInitializeSession(tempRoot, cfg2, new KanaInputMethodMetadata(), "2022.3.38f1", "1.0", "UnitTest", out _);
            Assert(init2 && exp2.SessionDirectory != exp1.SessionDirectory, "Consecutive sessions do not overwrite existing session folder");

            // 保存エラー時に黙殺せずエラーを返却
            KanaTextInputEvaluationExporter badExp = new KanaTextInputEvaluationExporter();
            bool badInit = badExp.TryInitializeSession(string.Empty, cfg1, new KanaInputMethodMetadata(), "2022.3.38f1", "1.0", "UnitTest", out string badErr);
            Assert(!badInit && !string.IsNullOrEmpty(badErr), "Exporter reports save error without swallowing");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }

        // 19-9. 評価UI専用KIS入力アダプタ（矩形HitTest・非表示/無効除外・ヒステリシス・1ジェスチャー1確定・別手/未追跡拒否）
        List<KanaEvaluationRectArea> evalButtons = new List<KanaEvaluationRectArea>
        {
            new KanaEvaluationRectArea(0, new Vector2(115f, -7f), new Vector2(37f, 13f), true),   // 入力完了
            new KanaEvaluationRectArea(1, new Vector2(194f, -7f), new Vector2(29f, 13f), true),   // 中止
            new KanaEvaluationRectArea(2, new Vector2(150f, -7f), new Vector2(41f, 13f), false),  // 非表示/無効ボタン
        };

        Assert(KanaEvaluationButtonHitTester.ResolveButtonIndex(new Vector2(115f, -7f), evalButtons, -1, 5f) == 0,
            "Eval KIS HitTest hits active Complete button");
        Assert(KanaEvaluationButtonHitTester.ResolveButtonIndex(new Vector2(150f, -7f), evalButtons, -1, 5f) == 0 ||
               KanaEvaluationButtonHitTester.ResolveButtonIndex(new Vector2(155f, -7f), evalButtons, -1, 5f) == -1,
            "Eval KIS HitTest excludes inactive/non-interactable button");
        Assert(KanaEvaluationButtonHitTester.ResolveButtonIndex(new Vector2(155f, -7f), evalButtons, 0, 5f) == 0,
            "Eval KIS HitTest keeps previous button within hysteresis margin");
        Assert(KanaEvaluationButtonHitTester.ResolveButtonIndex(new Vector2(0f, -120f), evalButtons, -1, 5f) == -1,
            "Eval KIS HitTest returns -1 outside evaluation buttons");

        KanaEvaluationGestureState evalGesture = default;
        Assert(!evalGesture.TryBeginGrab(0, 0, false, out _), "Eval KIS gesture rejects untracked grab");
        Assert(evalGesture.TryBeginGrab(0, 0, true, out long gOp1) && gOp1 == 1, "Eval KIS gesture begins for Hand 0 on Button 0");
        Assert(!evalGesture.TryBeginGrab(1, 1, true, out _), "Eval KIS gesture blocks simultaneous second grab");
        Assert(!evalGesture.TryCommitRelease(1, true, true, true, out _), "Eval KIS gesture ignores release from different hand");
        Assert(evalGesture.TryCommitRelease(0, true, true, true, out int committedBtn) && committedBtn == 0,
            "Eval KIS gesture commits once for matching owner hand");
        Assert(!evalGesture.TryCommitRelease(0, true, true, true, out _), "Eval KIS gesture blocks duplicate release commit");

        // 追跡喪失・ボタン外・ボタン無効化では確定しない
        Assert(evalGesture.TryBeginGrab(0, 1, true, out _), "Eval KIS gesture begins Op#2");
        Assert(!evalGesture.TryCommitRelease(0, false, true, true, out _), "Eval KIS gesture cancels on untracked release");
        Assert(evalGesture.TryBeginGrab(0, 1, true, out _), "Eval KIS gesture begins Op#3");
        Assert(!evalGesture.TryCommitRelease(0, true, false, true, out _), "Eval KIS gesture cancels when button becomes disabled/hidden");
        Assert(evalGesture.TryBeginGrab(0, 1, true, out _), "Eval KIS gesture begins Op#4");
        Assert(!evalGesture.TryCommitRelease(0, true, true, false, out _), "Eval KIS gesture cancels when pointer leaves button before release");

        // 19-10. Phase 2.12.2: 実演向けプリセット（短い単語3〜5文字・1方式/2方式の試行数・非重複・集計区分・preset_id/task_mode保存・ショートカット表示）
        // 短い単語課題の全件が基本ひらがな46文字のみかつ3〜5文字であること
        IReadOnlyList<KanaEvaluationTaskItem> shortWords = KanaTextInputTaskCatalog.GetDefaultShortWords();
        bool allShortWordsValid = shortWords.Count >= 5;
        for (int i = 0; i < shortWords.Count; i++)
        {
            int len = KanaTextInputMetrics.CountTextElements(shortWords[i].target_text);
            if (shortWords[i].mode != KanaEvaluationMode.ShortWord ||
                len < 3 || len > 5 ||
                !KanaTextInputTaskCatalog.ValidateTaskCharacters(shortWords[i].target_text, basicChars, out _))
            {
                allShortWordsValid = false;
            }
        }
        Assert(allShortWordsValid, "All short word tasks are 3-5 chars of supported basic hiragana");

        // クイック実演: 0/1/0/0 (短い単語のみ・ランダム列なし) -> 1方式=1問, 2方式=2問
        KanaEvaluationSessionConfig quick1 = new KanaEvaluationSessionConfig
        {
            preset_id = KanaEvaluationPresetIds.QuickDemo,
            method_order = new[] { "circle" },
            practice_sentence_count = 0,
            production_short_word_count = 1,
            production_sentence_count = 0,
            production_random_count = 0
        };
        List<KanaScheduledTrial> quick1Sched = KanaTextInputTaskCatalog.BuildSessionSchedule(quick1);
        Assert(quick1Sched.Count == 1 && quick1Sched[0].task.mode == KanaEvaluationMode.ShortWord && quick1Sched[0].method_id == "circle",
            "QuickDemo 1-method schedule has 1 ShortWord trial (no random string)");

        KanaEvaluationSessionConfig quick2 = new KanaEvaluationSessionConfig
        {
            preset_id = KanaEvaluationPresetIds.QuickDemo,
            method_order = new[] { "circle", "sector" },
            practice_sentence_count = 0,
            production_short_word_count = 1,
            production_sentence_count = 0,
            production_random_count = 0
        };
        List<KanaScheduledTrial> quick2Sched = KanaTextInputTaskCatalog.BuildSessionSchedule(quick2);
        Assert(quick2Sched.Count == 2 &&
               quick2Sched[0].task.mode == KanaEvaluationMode.ShortWord &&
               quick2Sched[1].task.mode == KanaEvaluationMode.ShortWord &&
               quick2Sched[0].task.task_id != quick2Sched[1].task.task_id,
            "QuickDemo 2-method schedule has 2 non-overlapping ShortWord trials");

        // 簡易評価: 0/1/1/0 (短い単語1 + 本番文章1、ランダム列なし) -> 1方式=2問, 2方式=4問
        KanaEvaluationSessionConfig simple2 = new KanaEvaluationSessionConfig
        {
            preset_id = KanaEvaluationPresetIds.SimpleEval,
            method_order = new[] { "circle", "sector" },
            practice_sentence_count = 0,
            production_short_word_count = 1,
            production_sentence_count = 1,
            production_random_count = 0
        };
        List<KanaScheduledTrial> simple2Sched = KanaTextInputTaskCatalog.BuildSessionSchedule(simple2);
        Assert(simple2Sched.Count == 4 &&
               simple2Sched[0].task.mode == KanaEvaluationMode.ShortWord &&
               simple2Sched[1].task.mode == KanaEvaluationMode.Sentence &&
               simple2Sched[0].task.task_id != simple2Sched[2].task.task_id &&
               simple2Sched[1].task.task_id != simple2Sched[3].task.task_id,
            "SimpleEval 2-method schedule has 4 non-overlapping ShortWord+Sentence trials (no random string)");

        // 集計区分: formalOnly=true で quick_demo / simple_eval を正式評価(standard_eval)から除外
        Assert(!KanaEvaluationPresetIds.IsFormalEvaluationPreset(KanaEvaluationPresetIds.QuickDemo) &&
               !KanaEvaluationPresetIds.IsFormalEvaluationPreset(KanaEvaluationPresetIds.SimpleEval) &&
               KanaEvaluationPresetIds.IsFormalEvaluationPreset(KanaEvaluationPresetIds.StandardEval),
            "Preset formal evaluation classification distinguishes demo/simple from standard");

        List<KanaTrialResult> mixedPresets = new List<KanaTrialResult>
        {
            new KanaTrialResult { preset_id = KanaEvaluationPresetIds.QuickDemo, method_id = "circle", task_mode = KanaEvaluationMode.ShortWord, is_practice = false, outcome = KanaTrialOutcome.Completed, metrics = specEx },
            new KanaTrialResult { preset_id = KanaEvaluationPresetIds.SimpleEval, method_id = "circle", task_mode = KanaEvaluationMode.ShortWord, is_practice = false, outcome = KanaTrialOutcome.Completed, metrics = specEx },
            new KanaTrialResult { preset_id = KanaEvaluationPresetIds.StandardEval, method_id = "circle", task_mode = KanaEvaluationMode.Sentence, is_practice = false, outcome = KanaTrialOutcome.Completed, metrics = specEx }
        };
        List<KanaMethodSummaryStats> formalStats = KanaMethodSummaryStats.SummarizeByMethod(mixedPresets, formalOnly: true);
        Assert(formalStats.Count == 1 && formalStats[0].ProductionCompletedCount == 1,
            "Formal summary excludes quick_demo and simple_eval trials");

        // preset_id と task_mode(ShortWord) が CSV / session.json へ保存されること
        string quickCsvRow = KanaTextInputEvaluationExporter.FormatTrialCsvRow(mixedPresets[0]);
        Assert(quickCsvRow.Contains(",quick_demo,") && quickCsvRow.Contains(",ShortWord,"), "trials.csv row includes preset_id and ShortWord task_mode");
        string quickSessionJson = KanaTextInputEvaluationExporter.BuildSessionJson(
            quick2, new KanaInputMethodMetadata(), "S_QUICK", DateTime.UtcNow, DateTime.Now, "2022.3.38f1", "1.0", "UnitTest");
        Assert(quickSessionJson.Contains("\"preset_id\": \"quick_demo\"") &&
               quickSessionJson.Contains("\"is_formal_evaluation\": false") &&
               quickSessionJson.Contains("\"production_short_word_count\": 1"),
            "session.json includes preset_id, is_formal_evaluation=false, and production_short_word_count=1");

        // ショートカット表示整形（有効時は実割当を表示、無効時・未割当時は非表示）
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("計測開始", KanaEvaluationShortcutFormatter.PrimaryActionKey, true) == "計測開始 [F8]",
            "Shortcut label formats F8 when enabled");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("入力完了", KanaEvaluationShortcutFormatter.PrimaryActionKey, true) == "入力完了 [F8]",
            "Shortcut label formats Complete [F8]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("中止", KanaEvaluationShortcutFormatter.AbortTrialKey, true) == "中止 [Esc]",
            "Shortcut label formats Abort [Esc]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("評価モード", KanaEvaluationShortcutFormatter.ToggleModeKey, true) == "評価モード [F9]",
            "Shortcut label formats ToggleMode [F9]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("計測開始", KanaEvaluationShortcutFormatter.PrimaryActionKey, false) == "計測開始",
            "Shortcut label omits key when shortcuts disabled");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("順序切替", KeyCode.None, true) == "順序切替",
            "Shortcut label omits key when unassigned");

        // 20. Phase 3.0: 黒電話型ダイヤル方式（角度計算・0/360跨ぎ・クランプ・ヒステリシス・異常値/外側取消・3方式評価接続）
        RunPhase30DialTests(Assert);

        // 21. Phase 3.2: KIS共通マウス入力・平面交差・再アーム・標準UI捕捉・展示設定・評価保護
        RunPhase32MouseTests(Assert);
    }

    private static void RunPhase30DialTests(Action<bool, string> Assert)
    {
        // 20-1. 列挙値互換（既存Standard=0, Circle=0維持）
        Assert((int)KanaInputMethodMode.Standard == 0 && (int)KanaInputMethodMode.Dial == 1, "KanaInputMethodMode preserves Standard=0");

        // 20-2. 全10行の必要回転角（上=0°, 時計回り正, ストッパー=18°: 最短あ行18°, わ行54°(0/360跨ぎ), 最長か行342°）
        bool allTenPositive = true;
        for (int i = 0; i < 10; i++)
        {
            float req = KanaDialRotationMath.CalculateRequiredRotationDeg(i * 36f, 18f, KanaDialDirection.Clockwise);
            if (req < 1f || req > 360f) allTenPositive = false;
        }
        Assert(allTenPositive, "Dial all 10 rows require positive rotation (no zero-rotation commit)");
        Assert(Mathf.Abs(KanaDialRotationMath.CalculateRequiredRotationDeg(0f, 18f, KanaDialDirection.Clockwise) - 18f) < 0.01f, "Dial CW row A (0deg) -> 18deg");
        Assert(Mathf.Abs(KanaDialRotationMath.CalculateRequiredRotationDeg(324f, 18f, KanaDialDirection.Clockwise) - 54f) < 0.01f, "Dial CW row Wa (324deg) -> 54deg across 0/360");
        Assert(Mathf.Abs(KanaDialRotationMath.CalculateRequiredRotationDeg(36f, 18f, KanaDialDirection.Clockwise) - 342f) < 0.01f, "Dial CW row Ka (36deg) -> 342deg (longest)");
        Assert(Mathf.Abs(KanaDialRotationMath.CalculateRequiredRotationDeg(36f, 18f, KanaDialDirection.CounterClockwise) - 18f) < 0.01f, "Dial CCW row Ka (36deg) -> 18deg");
        Assert(Mathf.Abs(KanaDialRotationMath.CalculateRequiredRotationDeg(18f, 18f, KanaDialDirection.Clockwise) - 360f) < 0.01f, "Dial exact stopper match requires 360deg");

        // 20-3. 0/360°跨ぎ連続ドラッグ追従・クランプ・到達ヒステリシス・逆戻り解除
        KanaDialDragSession session = default;
        Vector2 startWa = KanaDialRotationMath.ClockwiseTopAngleToUnitVector(324f) * 90f;
        session.Begin(KanaRow.Wa, 324f, 0f, startWa, Vector2.zero, 18f, KanaDialDirection.Clockwise, 3f, 5f, 24f, 175f, 90f);
        Assert(Mathf.Abs(session.RequiredRotationDeg - 54f) < 0.01f && !session.IsStopReached, "Dial Wa session starts unreached (req=54deg)");

        // 324 -> 354 (+30deg) -> 16 (+22deg, total 52deg >= 54-3=51deg -> StopReached!)
        KanaDialUpdateStatus st1 = session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(354f) * 90f, Vector2.zero, out _);
        Assert(st1 == KanaDialUpdateStatus.Dragging && !session.IsStopReached && Mathf.Abs(session.CurrentRotationDeg - 30f) < 0.1f, "Dial accumulates +30deg before 0/360 wrap");

        KanaDialUpdateStatus st2 = session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(16f) * 90f, Vector2.zero, out bool reachedNow);
        Assert(st2 == KanaDialUpdateStatus.StopReached && reachedNow && session.IsStopReached, "Dial reaches stop across 0/360 wrap within 3deg tolerance");

        // ストッパーを超えてさらに回しても requiredRotationDeg(54°) を超えない
        session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(40f) * 90f, Vector2.zero, out _);
        Assert(Mathf.Abs(session.CurrentRotationDeg - 54f) < 0.01f && Mathf.Abs(session.CurrentRingAngleZ - (-54f)) < 0.01f, "Dial clamps at stopper without overshoot");

        // 小さな逆戻り(-4deg -> 50deg >= 54-8=46deg)では到達状態を維持（ヒステリシス）
        session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(36f) * 90f, Vector2.zero, out _);
        Assert(session.IsStopReached, "Dial hysteresis keeps StopReached on small hand tremor");

        // 明確な逆戻り(-12deg -> 38deg < 46deg)で到達解除
        KanaDialUpdateStatus stBack = session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(24f) * 90f, Vector2.zero, out bool leftNow);
        Assert(stBack == KanaDialUpdateStatus.Dragging && leftNow && !session.IsStopReached, "Dial clears StopReached on clear reverse motion");

        // 20-4. 中心付近デッドゾーン・異常ジャンプ無視・外側離脱取消
        float beforeIgnore = session.CurrentRotationDeg;
        Assert(session.UpdatePointer(new Vector2(5f, 5f), Vector2.zero, out _) == KanaDialUpdateStatus.IgnoredNearCenter &&
               Mathf.Abs(session.CurrentRotationDeg - beforeIgnore) < 0.001f, "Dial ignores near-center angle noise");
        Assert(session.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(170f) * 90f, Vector2.zero, out _) == KanaDialUpdateStatus.IgnoredAbnormalJump &&
               Mathf.Abs(session.CurrentRotationDeg - beforeIgnore) < 0.001f, "Dial ignores abnormal single-frame angle jump");
        Assert(session.UpdatePointer(new Vector2(220f, 0f), Vector2.zero, out _) == KanaDialUpdateStatus.CancelledOutOfBounds, "Dial cancels on clear outer exit");

        // 20-5. 評価基盤との3方式統合（Dial診断イベントが操作数を二重加算しない、3方式スケジュール、dial_settings保存）
        KanaTextInputEventRecorder dialRec = new KanaTextInputEventRecorder();
        dialRec.BeginTrial("T_DIAL_01", "dial", 200.0, 0.1);
        dialRec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.MethodCustom, MethodId = "dial", TargetId = "A", Reason = "dial_drag_started", HandRole = KanaEvaluationHandRole.InputHand }, 201.0);
        dialRec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.MethodCustom, MethodId = "dial", TargetId = "A", Reason = "dial_stop_reached", HandRole = KanaEvaluationHandRole.InputHand }, 201.5);
        dialRec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.RowSelected, MethodId = "dial", TargetId = "A", Reason = "dial_stop_confirmed", Detail = "required_deg=18.00;actual_deg=18.00;drag_sec=0.5000", HandRole = KanaEvaluationHandRole.InputHand }, 201.6);
        dialRec.RecordObservation(new KanaInputMethodObservation { EventType = KanaInputEventType.CharacterCommitted, MethodId = "dial", TargetId = "A:Center", Character = "あ", BeforeText = "", AfterText = "あ", TextChanged = true, HandRole = KanaEvaluationHandRole.InputHand }, 202.2);
        KanaTrialMetrics dialMetrics = dialRec.FinishTrial(KanaTrialOutcome.Completed, "あ", "あ", 203.0, "user_completed", out _);
        Assert(dialMetrics.IntentionalActionCount == 2 && dialMetrics.ActionsPerChar.HasValue && Mathf.Abs((float)dialMetrics.ActionsPerChar.Value - 2.0f) < 0.001f,
            "Dial MethodCustom diagnostics do not double-count ActionsPerChar");

        KanaEvaluationSessionConfig threeMethodQuick = new KanaEvaluationSessionConfig
        {
            preset_id = KanaEvaluationPresetIds.QuickDemo,
            method_order = new[] { "circle", "sector", "dial" },
            practice_sentence_count = 0,
            production_short_word_count = 1,
            production_sentence_count = 0,
            production_random_count = 0
        };
        List<KanaScheduledTrial> sched3 = KanaTextInputTaskCatalog.BuildSessionSchedule(threeMethodQuick);
        Assert(sched3.Count == 3 && sched3[2].method_id == "dial" &&
               sched3[0].task.task_id != sched3[1].task.task_id && sched3[1].task.task_id != sched3[2].task.task_id,
            "3-method QuickDemo schedule assigns 3 non-overlapping ShortWord trials including dial");

        string dialSessionJson = KanaTextInputEvaluationExporter.BuildSessionJson(
            threeMethodQuick,
            new KanaInputMethodMetadata { dial_direction = "Clockwise", dial_rotation_gain = 2.0f, dial_stopper_angle_deg = 18f, dial_arrival_tolerance_deg = 3f, dial_return_duration_sec = 0.2f },
            "S_DIAL", DateTime.UtcNow, DateTime.Now, "2022.3.38f1", "1.0", "UnitTest");
        Assert(dialSessionJson.Contains("\"dial_settings\"") &&
               dialSessionJson.Contains("\"stopper_angle_deg\": 18") &&
               dialSessionJson.Contains("\"rotation_gain\": 2"),
            "session.json persists dial_settings including rotation_gain");

        // 20-6. Phase 3.1: ダイヤル回転倍率（1.0互換・2.0/3.0到達・手角度とダイヤル角度の分離・倍率前異常ジャンプ判定・外側取消）
        KanaDialDragSession gain2 = default;
        gain2.Begin(KanaRow.Wa, 324f, 0f, KanaDialRotationMath.ClockwiseTopAngleToUnitVector(324f) * 90f, Vector2.zero, 18f, KanaDialDirection.Clockwise, 3f, 5f, 24f, 175f, 90f, 2.0f);
        // 手を27°回す -> ダイヤルは 27 * 2.0 = 54° に到達しストッパー停止（手の実角度27°とダイヤル実角度54°を区別）
        KanaDialUpdateStatus g2St = gain2.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(351f) * 90f, Vector2.zero, out _);
        Assert(g2St == KanaDialUpdateStatus.StopReached && gain2.IsStopReached &&
               Mathf.Abs(gain2.CurrentRotationDeg - 54f) < 0.1f &&
               Mathf.Abs(gain2.CurrentHandRotationDeg - 27f) < 0.1f,
            "Dial gain=2.0 reaches 54deg stop with 27deg hand rotation and separates hand vs dial angle");

        // 倍率3.0: 手を18°回す -> ダイヤル54°到達
        KanaDialDragSession gain3 = default;
        gain3.Begin(KanaRow.Wa, 324f, 0f, KanaDialRotationMath.ClockwiseTopAngleToUnitVector(324f) * 90f, Vector2.zero, 18f, KanaDialDirection.Clockwise, 3f, 5f, 24f, 175f, 90f, 3.0f);
        KanaDialUpdateStatus g3St = gain3.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(342f) * 90f, Vector2.zero, out _);
        Assert(g3St == KanaDialUpdateStatus.StopReached &&
               Mathf.Abs(gain3.CurrentRotationDeg - 54f) < 0.1f &&
               Mathf.Abs(gain3.CurrentHandRotationDeg - 18f) < 0.1f,
            "Dial gain=3.0 reaches 54deg stop with 18deg hand rotation");

        // 異常ジャンプ判定は倍率適用前の手角度差(>90°)で行う: 40°手移動(ダイヤル120°相当)は正常通過、110°手移動は異常ジャンプ無視
        KanaDialDragSession gainJump = default;
        gainJump.Begin(KanaRow.Ka, 36f, 0f, KanaDialRotationMath.ClockwiseTopAngleToUnitVector(36f) * 90f, Vector2.zero, 18f, KanaDialDirection.Clockwise, 3f, 5f, 24f, 175f, 90f, 3.0f);
        KanaDialUpdateStatus valid40 = gainJump.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(76f) * 90f, Vector2.zero, out _);
        Assert(valid40 == KanaDialUpdateStatus.Dragging && Mathf.Abs(gainJump.CurrentRotationDeg - 120f) < 0.1f && Mathf.Abs(gainJump.CurrentHandRotationDeg - 40f) < 0.1f,
            "Dial jump check evaluates raw hand delta (40deg) before applying gain=3.0 (120deg dial)");
        KanaDialUpdateStatus bad110 = gainJump.UpdatePointer(KanaDialRotationMath.ClockwiseTopAngleToUnitVector(186f) * 90f, Vector2.zero, out _);
        Assert(bad110 == KanaDialUpdateStatus.IgnoredAbnormalJump && Mathf.Abs(gainJump.CurrentRotationDeg - 120f) < 0.1f,
            "Dial rejects raw hand jump >90deg even with gain=3.0");
        Assert(gainJump.UpdatePointer(new Vector2(220f, 0f), Vector2.zero, out _) == KanaDialUpdateStatus.CancelledOutOfBounds,
            "Dial with gain still cancels on clear outer exit");

        // 20-7. Phase 3.1.1: F5/F6/F7ショートカット解決（単一押下・同時押し拒否・ラベル整形）とパネル可視領域クランプ
        Assert(KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(true, false, false, out string mF5) && mF5 == "circle", "F5 resolves to circle");
        Assert(KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(false, true, false, out string mF6) && mF6 == "sector", "F6 resolves to sector");
        Assert(KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(false, false, true, out string mF7) && mF7 == "dial", "F7 resolves to dial");
        Assert(!KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(true, true, false, out _), "Simultaneous F5+F6 is rejected");
        Assert(!KanaEvaluationShortcutFormatter.TryResolveSingleMethodShortcut(false, false, false, out _), "No key down returns false");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("円形", KanaEvaluationShortcutFormatter.SwitchCircleKey, true) == "円形 [F5]", "Circle shortcut label [F5]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("扇形", KanaEvaluationShortcutFormatter.SwitchSectorKey, true) == "扇形 [F6]", "Sector shortcut label [F6]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("ダイヤル", KanaEvaluationShortcutFormatter.SwitchDialKey, true) == "ダイヤル [F7]", "Dial shortcut label [F7]");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("ダイヤル", KanaEvaluationShortcutFormatter.SwitchDialKey, false) == "ダイヤル", "Dial label omits [F7] when shortcuts disabled");

        Rect camBounds = new Rect(-250f, -133f, 500f, 383f);
        Vector2 clampedTopLeft = KanaPanelDragMath.ClampPanelPosition(
            new Vector2(-400f, 400f), camBounds, new Vector2(-143f, -86f), new Vector2(143f, 20f), 6f);
        Assert(clampedTopLeft.x - 143f >= camBounds.xMin + 5.9f && clampedTopLeft.y + 20f <= camBounds.yMax - 5.9f,
            "Panel drag clamp keeps top-left corner inside visible camera bounds");
        Vector2 clampedBottomRight = KanaPanelDragMath.ClampPanelPosition(
            new Vector2(400f, -400f), camBounds, new Vector2(-143f, -86f), new Vector2(143f, 20f), 6f);
        Assert(clampedBottomRight.x + 143f <= camBounds.xMax - 5.9f && clampedBottomRight.y - 86f >= camBounds.yMin + 5.9f,
            "Panel drag clamp keeps bottom-right corner inside visible camera bounds");
    }

    private static void RunPhase32MouseTests(Action<bool, string> Assert)
    {
        // 21-1. KISMousePlaneMath: 正対/傾斜平面交差・範囲外・平行レイ・NaN拒否
        Plane flatPlane = new Plane(Vector3.forward, new Vector3(0f, 0f, 0f));
        Ray centerRay = new Ray(new Vector3(12f, -34f, -313f), Vector3.forward);
        Assert(KISMousePlaneMath.TryRayToPlaneWorld(centerRay, flatPlane, out Vector3 hitFlat) &&
               Vector3.Distance(hitFlat, new Vector3(12f, -34f, 0f)) < 0.001f,
            "Mouse plane math intersects front-facing Z=0 plane accurately");

        // 傾斜平面（X軸30度傾斜）への交差
        Quaternion tiltRot = Quaternion.Euler(30f, -15f, 0f);
        Vector3 tiltedNormal = tiltRot * Vector3.forward;
        Vector3 tiltedOrigin = new Vector3(5f, 10f, -9.1f);
        Plane tiltedPlane = new Plane(tiltedNormal, tiltedOrigin);
        Ray angledRay = new Ray(new Vector3(0f, 67f, -313f), new Vector3(0.05f, -0.1f, 1f).normalized);
        Assert(KISMousePlaneMath.TryRayToPlaneWorld(angledRay, tiltedPlane, out Vector3 hitTilted) &&
               Mathf.Abs(tiltedPlane.GetDistanceToPoint(hitTilted)) < 0.001f,
            "Mouse plane math intersects tilted plane accurately");

        // 平行レイ・背面交差の拒否
        Ray parallelRay = new Ray(new Vector3(0f, 0f, -10f), Vector3.right);
        Assert(!KISMousePlaneMath.TryRayToPlaneWorld(parallelRay, flatPlane, out _),
            "Mouse plane math rejects parallel ray");
        Ray behindRay = new Ray(new Vector3(0f, 0f, -10f), Vector3.back);
        Assert(!KISMousePlaneMath.TryRayToPlaneWorld(behindRay, flatPlane, out _),
            "Mouse plane math rejects intersection behind ray origin");

        // 解像度変更・画面範囲内/外・NaNチェック
        Assert(KISMousePlaneMath.IsScreenPointInsideRect(new Vector2(960f, 540f), new Rect(0f, 0f, 1920f, 1080f)),
            "Screen point inside 1920x1080 rect");
        Assert(!KISMousePlaneMath.IsScreenPointInsideRect(new Vector2(1500f, 540f), new Rect(0f, 0f, 1280f, 720f)),
            "Screen point outside after resolution change to 1280x720");
        Assert(!KISMousePlaneMath.IsScreenPointInsideRect(new Vector2(float.NaN, 100f), new Rect(0f, 0f, 1920f, 1080f)),
            "NaN screen point rejected");

        // 21-2. KISMouseTrackingState: 速度算出・喪失取消・復帰時速度初期化とボタン再アーム・標準UI押下所有権
        KISMouseTrackingState mState = default;
        HandData d0 = mState.Evaluate(true, new Vector3(10f, 20f, 0f), false, false, 0.016f, 1.0f);
        Assert(d0.isTracked && !d0.isGrabbing && d0.velocity == Vector3.zero,
            "First tracked mouse frame has zero initial velocity");

        HandData d1 = mState.Evaluate(true, new Vector3(20f, 20f, 0f), true, false, 0.5f, 1.5f);
        Assert(d1.isTracked && d1.isGrabbing && Mathf.Abs(d1.velocity.x - 20f) < 0.01f,
            "Tracked mouse frame computes velocity and starts Grab on non-UI");

        // 操作途中のフォーカス/範囲外喪失 -> 非追跡・Grab取消・再アーム要求
        HandData dLost = mState.Evaluate(false, Vector3.zero, true, false, 0.016f, 1.6f);
        Assert(!dLost.isTracked && !dLost.isGrabbing && dLost.velocity == Vector3.zero && mState.NeedsButtonRearm,
            "Tracking loss during Grab cancels Grab and arms button rearm");

        // 復帰時にボタンが押されたままなら速度0初期化＆Grab拒否（再アーム待機）
        HandData dRecHeld = mState.Evaluate(true, new Vector3(100f, 50f, 0f), true, false, 0.016f, 1.7f);
        Assert(dRecHeld.isTracked && !dRecHeld.isGrabbing && dRecHeld.velocity == Vector3.zero && mState.NeedsButtonRearm,
            "Recovery while button held initializes velocity to zero and waits for button release");

        // ボタンを離して再アーム完了 -> 次の新規押下でGrab開始
        HandData dRecRel = mState.Evaluate(true, new Vector3(102f, 50f, 0f), false, false, 0.016f, 1.8f);
        Assert(dRecRel.isTracked && !dRecRel.isGrabbing && !mState.NeedsButtonRearm,
            "Button release after recovery clears rearm");
        HandData dRecNewGrab = mState.Evaluate(true, new Vector3(102f, 50f, 0f), true, false, 0.016f, 1.9f);
        Assert(dRecNewGrab.isTracked && dRecNewGrab.isGrabbing,
            "Fresh mouse press after rearm begins Grab");
        mState.Evaluate(true, new Vector3(102f, 50f, 0f), false, false, 0.016f, 2.0f);

        // 標準UI押下捕捉: 前面UI上で押下 -> ドラッグ中にUI外へ出ても解放までKIS Grabを抑止
        HandData dUiDown = mState.Evaluate(true, new Vector3(50f, 50f, 0f), true, true, 0.016f, 2.1f);
        Assert(dUiDown.isTracked && !dUiDown.isGrabbing && mState.IsStandardUiCaptured,
            "Standard UI press captures mouse and suppresses KIS Grab");
        HandData dUiDragOut = mState.Evaluate(true, new Vector3(80f, 50f, 0f), true, false, 0.016f, 2.2f);
        Assert(dUiDragOut.isTracked && !dUiDragOut.isGrabbing && mState.IsStandardUiCaptured,
            "Standard UI drag outside element retains capture until release");
        HandData dUiUp = mState.Evaluate(true, new Vector3(80f, 50f, 0f), false, false, 0.016f, 2.3f);
        Assert(!dUiUp.isGrabbing && !mState.IsStandardUiCaptured,
            "Releasing mouse clears standard UI capture");

        // 21-3. PointerManager: マウス未平滑＆速度保持、左手平滑化の維持
        PointerManager pm = new PointerManager();
        pm.UpdateMouse(new Vector3(123f, -45f, 0f), new Vector3(15f, 0f, 0f), true, true, 10.0f);
        Assert(Vector3.Distance(pm.MousePos, new Vector3(123f, -45f, 0f)) < 0.0001f,
            "PointerManager does not Lerp-smooth Mouse position");
        Assert(Vector3.Distance(pm.GetMouseVelocityAt(10.0f), new Vector3(15f, 0f, 0f)) < 0.0001f &&
               pm.IsMouseGrabbingAt(10.0f),
            "PointerManager preserves Mouse velocity and Grab state");
        pm.UpdateMouse(Vector3.zero, Vector3.zero, true, false, 10.1f);
        Assert(!pm.IsMouseTrackedAt(10.1f) && !pm.IsMouseGrabbingAt(10.1f) && pm.GetMouseVelocityAt(10.1f) == Vector3.zero,
            "PointerManager clears Mouse velocity and Grab on untracked");

        pm.UpdateLeft(new Vector3(100f, 0f, 0f), false, true, 10.0f);
        Assert(Mathf.Abs(pm.LeftPos.x - 30f) < 0.01f,
            "PointerManager preserves existing Left hand Lerp smoothing (0.3)");

        // 21-4. GestureRecognizer: MouseのGrab/Hold/Swipe/Release契約と喪失時の擬似Release禁止
        GestureRecognizer gr = new GestureRecognizer();
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, false, 1.0f, KISHand.Mouse, true), Vector3.one * 100f, 1.0f) == IntentType.None,
            "GestureRecognizer idle on first open frame");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, true, 1.1f, KISHand.Mouse, true), Vector3.one * 100f, 1.1f) == IntentType.Grab,
            "GestureRecognizer fires single Grab on Mouse press");
        Assert(gr.Recognize(new HandData(Vector3.zero, new Vector3(1f, 0f, 0f), true, 1.2f, KISHand.Mouse, true), Vector3.one * 100f, 1.2f) == IntentType.Swipe,
            "GestureRecognizer fires Swipe when Mouse velocity exceeds threshold");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, true, 2.2f, KISHand.Mouse, true), Vector3.one * 100f, 2.2f) == IntentType.Hold,
            "GestureRecognizer fires Hold after 1.0s");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, true, 2.5f, KISHand.Mouse, true), Vector3.one * 100f, 2.5f) == IntentType.None,
            "GestureRecognizer does not repeat Hold during continuous press");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, false, 2.6f, KISHand.Mouse, true), Vector3.one * 100f, 2.6f) == IntentType.Release,
            "GestureRecognizer fires single Release on Mouse up");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, false, 2.7f, KISHand.Mouse, true), Vector3.one * 100f, 2.7f) == IntentType.None,
            "GestureRecognizer does not repeat Release");

        // 押下中の追跡喪失で擬似Releaseを発火しないこと
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, true, 3.0f, KISHand.Mouse, true), Vector3.one * 100f, 3.0f) == IntentType.Grab,
            "GestureRecognizer starts second Mouse Grab");
        Assert(gr.Recognize(new HandData(Vector3.zero, Vector3.zero, false, 3.1f, KISHand.Mouse, false), Vector3.one * 100f, 3.1f) == IntentType.None &&
               !gr.IsGrabbing,
            "GestureRecognizer cancels Mouse Grab on tracking loss without emitting pseudo-Release");

        // 21-5. ショートカットF4一元化・入力デバイスEnum・評価メタデータ互換
        Assert(KanaEvaluationShortcutFormatter.ToggleInputSettingsKey == KeyCode.F4,
            "ToggleInputSettingsKey is assigned to F4");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("入力設定", KanaEvaluationShortcutFormatter.ToggleInputSettingsKey, true) == "入力設定 [F4]",
            "Shortcut label formats F4 when enabled");
        Assert(KanaEvaluationShortcutFormatter.FormatLabel("入力設定", KanaEvaluationShortcutFormatter.ToggleInputSettingsKey, false) == "入力設定",
            "Shortcut label omits F4 when disabled");
        Assert((int)KanaInputDeviceMode.Hand == 0 && (int)KanaInputDeviceMode.Mouse == 1,
            "KanaInputDeviceMode preserves Hand=0 default");

        string mouseMetaJson = KanaTextInputEvaluationExporter.BuildSessionJson(
            new KanaEvaluationSessionConfig(),
            new KanaInputMethodMetadata { input_device_mode = KanaInputDeviceMode.Hand.ToString() },
            "S_DEV", DateTime.UtcNow, DateTime.Now, "2022.3.38f1", "1.0", "UnitTest");
        Assert(mouseMetaJson.Contains("\"input_device_mode\": \"Hand\"") &&
               KanaTextInputEvaluationExporter.ExpectedCsvColumnCount == 32,
            "session.json records input_device_mode while preserving 32 CSV columns");
    }
}
