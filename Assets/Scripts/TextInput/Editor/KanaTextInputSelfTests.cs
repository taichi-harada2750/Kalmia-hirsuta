using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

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

        if (failures.Count == 0)
        {
            Debug.Log($"[KanaTextInputSelfTests] ALL PASSED ({passed}/{passed})");
        }
        else
        {
            Debug.LogError($"[KanaTextInputSelfTests] FAILED {failures.Count} / {passed + failures.Count}: {string.Join(", ", failures)}");
        }
    }
}
