using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 文字盤の座標ベースHitTestで解決されるターゲット種別です。
/// </summary>
public enum KanaHitTargetKind
{
    None = 0,
    Row = 1,
    Action = 2
}

/// <summary>
/// 座標ベースHitTestの決定的な結果を表します。
/// </summary>
public struct KanaHitTarget : IEquatable<KanaHitTarget>
{
    public KanaHitTargetKind Kind;
    public KanaRow Row;
    public KanaEditAction Action;
    public float DistanceToCenter;

    public bool IsValid => Kind != KanaHitTargetKind.None;

    public static KanaHitTarget None => new KanaHitTarget
    {
        Kind = KanaHitTargetKind.None,
        DistanceToCenter = float.PositiveInfinity
    };

    public static KanaHitTarget ForRow(KanaRow row, float distance = 0f)
    {
        return new KanaHitTarget
        {
            Kind = KanaHitTargetKind.Row,
            Row = row,
            DistanceToCenter = distance
        };
    }

    public static KanaHitTarget ForAction(KanaEditAction action, float distance = 0f)
    {
        return new KanaHitTarget
        {
            Kind = KanaHitTargetKind.Action,
            Action = action,
            DistanceToCenter = distance
        };
    }

    public bool SameTarget(KanaHitTarget other)
    {
        if (Kind != other.Kind)
            return false;

        switch (Kind)
        {
            case KanaHitTargetKind.Row:
                return Row == other.Row;
            case KanaHitTargetKind.Action:
                return Action == other.Action;
            default:
                return true;
        }
    }

    public bool Equals(KanaHitTarget other) => SameTarget(other);

    public override bool Equals(object obj) => obj is KanaHitTarget other && SameTarget(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = (int)Kind * 397;
            if (Kind == KanaHitTargetKind.Row) hash ^= (int)Row;
            else if (Kind == KanaHitTargetKind.Action) hash ^= (int)Action;
            return hash;
        }
    }

    public override string ToString()
    {
        switch (Kind)
        {
            case KanaHitTargetKind.Row:
                return $"Row({Row})";
            case KanaHitTargetKind.Action:
                return $"Action({Action})";
            default:
                return "None";
        }
    }
}

/// <summary>
/// 円形キー（行キー）の共通座標系における判定領域定義です。
/// </summary>
public struct KanaCircleHitArea
{
    public KanaHitTarget Target;
    public Vector2 Center;
    public float Radius;

    public KanaCircleHitArea(KanaHitTarget target, Vector2 center, float radius)
    {
        Target = target;
        Center = center;
        Radius = Mathf.Max(0f, radius);
    }
}

/// <summary>
/// 矩形キー（編集キー・閉じるキー）の共通座標系における判定領域定義です。
/// </summary>
public struct KanaRectHitArea
{
    public KanaHitTarget Target;
    public Vector2 Center;
    public Vector2 HalfSize;

    public KanaRectHitArea(KanaHitTarget target, Vector2 center, Vector2 halfSize)
    {
        Target = target;
        Center = center;
        HalfSize = new Vector2(Mathf.Max(0f, halfSize.x), Mathf.Max(0f, halfSize.y));
    }
}

/// <summary>
/// サブリング展開中の座標HitTest結果種別です（Phase 2.9）。
/// </summary>
public enum KanaSubRingHitKind
{
    /// <summary>候補間の狭い隙間、または疎な行の未割当候補位置。確定も取消も行いません。</summary>
    None = 0,
    /// <summary>表示中の有効な候補キー（中央あ段を含む）の範囲内。</summary>
    Candidate = 1,
    /// <summary>候補外接範囲＋取消余白の外側にある明確な取消領域。</summary>
    CancelOutside = 2
}

/// <summary>
/// サブリングの1候補キーの共通座標系における円形判定領域定義です。
/// </summary>
public struct KanaCandidateHitArea
{
    public KanaFlickDirection Direction;
    public string Character;
    public Vector2 Center;
    public float Radius;

    public bool IsValidCandidate => !string.IsNullOrEmpty(Character) && Radius > 0f;

    public KanaCandidateHitArea(KanaFlickDirection direction, string character, Vector2 center, float radius)
    {
        Direction = direction;
        Character = character ?? string.Empty;
        Center = center;
        Radius = Mathf.Max(0f, radius);
    }
}

/// <summary>
/// サブリング座標HitTestの決定的な結果を表します。
/// </summary>
public struct KanaSubRingHitResult
{
    public KanaSubRingHitKind Kind;
    public KanaFlickDirection Direction;
    public string Character;
    public float DistanceToCenter;

    public bool IsCandidate => Kind == KanaSubRingHitKind.Candidate && !string.IsNullOrEmpty(Character);
    public bool IsCancelOutside => Kind == KanaSubRingHitKind.CancelOutside;

    public static KanaSubRingHitResult None => new KanaSubRingHitResult
    {
        Kind = KanaSubRingHitKind.None,
        Direction = KanaFlickDirection.Center,
        Character = string.Empty,
        DistanceToCenter = float.PositiveInfinity
    };

    public static KanaSubRingHitResult ForCandidate(KanaFlickDirection direction, string character, float distance)
    {
        return new KanaSubRingHitResult
        {
            Kind = KanaSubRingHitKind.Candidate,
            Direction = direction,
            Character = character ?? string.Empty,
            DistanceToCenter = distance
        };
    }

    public static KanaSubRingHitResult CancelOutside(float distanceFromSubRingCenter)
    {
        return new KanaSubRingHitResult
        {
            Kind = KanaSubRingHitKind.CancelOutside,
            Direction = KanaFlickDirection.Center,
            Character = string.Empty,
            DistanceToCenter = distanceFromSubRingCenter
        };
    }
}

/// <summary>
/// 環状セクター（扇形）キーの共通幾何定義です（Phase 2.11）。
/// 角度は「上(0, +1)を0度・時計回り正」のリングローカル角度で指定します。
/// </summary>
public struct KanaSectorHitArea
{
    public KanaHitTarget Target;
    public float InnerRadius;
    public float OuterRadius;
    public float CenterAngleCwDeg;
    public float HalfSpanDeg;

    public KanaSectorHitArea(
        KanaHitTarget target,
        float innerRadius,
        float outerRadius,
        float centerAngleCwDeg,
        float halfSpanDeg)
    {
        Target = target;
        InnerRadius = Mathf.Max(0f, innerRadius);
        OuterRadius = Mathf.Max(InnerRadius, outerRadius);
        CenterAngleCwDeg = KanaRingLayoutMath.NormalizeAngle360(centerAngleCwDeg);
        HalfSpanDeg = Mathf.Clamp(halfSpanDeg, 0f, 180f);
    }
}

/// <summary>
/// サブリング外周の扇形候補キーの幾何定義です（Phase 2.11）。
/// </summary>
public struct KanaSubRingSectorCandidate
{
    public KanaFlickDirection Direction;
    public string Character;
    public float CenterAngleCwDeg;
    public float HalfSpanDeg;

    public bool IsValidCandidate => !string.IsNullOrEmpty(Character) && HalfSpanDeg > 0f;

    public KanaSubRingSectorCandidate(
        KanaFlickDirection direction,
        string character,
        float centerAngleCwDeg,
        float halfSpanDeg)
    {
        Direction = direction;
        Character = character ?? string.Empty;
        CenterAngleCwDeg = KanaRingLayoutMath.NormalizeAngle360(centerAngleCwDeg);
        HalfSpanDeg = Mathf.Clamp(halfSpanDeg, 0f, 180f);
    }
}

/// <summary>
/// 物理Colliderに依存せず、カーソル中心座標と各キーのRectTransform領域から
/// 常に最大1つの操作対象を決定的に算出する座標ベースHitTesterです。
/// </summary>
public static class KanaKeyboardHitTester
{
    /// <summary>
    /// 共通座標系（keyboardRectローカル座標）上のカーソル中心位置に対し、
    /// 円形キーおよび矩形キーの領域判定と中心間距離比較を行い、対象を1つだけ返します。
    /// 範囲外なら None、完全同距離なら前候補維持（前候補が同距離でなければ None）とします。
    /// </summary>
    public static KanaHitTarget ResolveTarget(
        Vector2 pointerLocal,
        IReadOnlyList<KanaCircleHitArea> circleAreas,
        IReadOnlyList<KanaRectHitArea> rectAreas,
        KanaHitTarget previousTarget,
        float hysteresisMargin = 3f,
        float tieEpsilon = 0.01f)
    {
        float safeHysteresis = Mathf.Max(0f, hysteresisMargin);
        float safeTieEps = Mathf.Max(0.0001f, tieEpsilon);

        KanaHitTarget bestStrict = KanaHitTarget.None;
        float bestStrictDist = float.PositiveInfinity;
        bool strictTied = false;
        bool previousInStrictTie = false;

        bool previousWithinHysteresis = false;
        float previousHysteresisDist = float.PositiveInfinity;

        if (circleAreas != null)
        {
            for (int i = 0; i < circleAreas.Count; i++)
            {
                KanaCircleHitArea area = circleAreas[i];
                if (!area.Target.IsValid || area.Radius <= 0f)
                    continue;

                float dist = (pointerLocal - area.Center).magnitude;
                bool isPrev = previousTarget.IsValid && area.Target.SameTarget(previousTarget);

                if (dist <= area.Radius)
                {
                    EvaluateStrictCandidate(
                        area.Target, dist, isPrev, safeTieEps,
                        ref bestStrict, ref bestStrictDist, ref strictTied, ref previousInStrictTie);
                }
                else if (isPrev && safeHysteresis > 0f && dist <= area.Radius + safeHysteresis)
                {
                    previousWithinHysteresis = true;
                    previousHysteresisDist = dist;
                }
            }
        }

        if (rectAreas != null)
        {
            for (int i = 0; i < rectAreas.Count; i++)
            {
                KanaRectHitArea area = rectAreas[i];
                if (!area.Target.IsValid || area.HalfSize.x <= 0f || area.HalfSize.y <= 0f)
                    continue;

                Vector2 d = pointerLocal - area.Center;
                float absX = Mathf.Abs(d.x);
                float absY = Mathf.Abs(d.y);
                float dist = d.magnitude;
                bool isPrev = previousTarget.IsValid && area.Target.SameTarget(previousTarget);

                if (absX <= area.HalfSize.x && absY <= area.HalfSize.y)
                {
                    EvaluateStrictCandidate(
                        area.Target, dist, isPrev, safeTieEps,
                        ref bestStrict, ref bestStrictDist, ref strictTied, ref previousInStrictTie);
                }
                else if (isPrev && safeHysteresis > 0f &&
                         absX <= area.HalfSize.x + safeHysteresis &&
                         absY <= area.HalfSize.y + safeHysteresis)
                {
                    previousWithinHysteresis = true;
                    previousHysteresisDist = dist;
                }
            }
        }

        if (bestStrict.IsValid)
        {
            if (strictTied)
            {
                if (previousInStrictTie)
                {
                    KanaHitTarget kept = previousTarget;
                    kept.DistanceToCenter = bestStrictDist;
                    return kept;
                }
                return KanaHitTarget.None;
            }

            bestStrict.DistanceToCenter = bestStrictDist;
            return bestStrict;
        }

        if (previousWithinHysteresis && previousTarget.IsValid)
        {
            KanaHitTarget kept = previousTarget;
            kept.DistanceToCenter = previousHysteresisDist;
            return kept;
        }

        return KanaHitTarget.None;
    }

    /// <summary>
    /// サブリング展開中の表示候補（中央あ段を含む）と外側取消領域を、
    /// 実際の表示中心・表示半径に基づく円形座標HitTestで決定的に判定します（Phase 2.9）。
    /// 候補間の狭い隙間や未割当候補の位置では None を返し、誤確定も誤取消も行いません。
    /// </summary>
    public static KanaSubRingHitResult ResolveSubRingTarget(
        Vector2 pointerLocal,
        Vector2 subRingCenterLocal,
        IReadOnlyList<KanaCandidateHitArea> candidates,
        float candidateOuterRadius,
        float cancelOuterMargin,
        bool hasPreviousCandidate,
        KanaFlickDirection previousDirection,
        float hysteresisMargin = 4f,
        float tieEpsilon = 0.01f)
    {
        float safeHysteresis = Mathf.Max(0f, hysteresisMargin);
        float safeTieEps = Mathf.Max(0.0001f, tieEpsilon);

        bool foundStrict = false;
        KanaFlickDirection bestDir = KanaFlickDirection.Center;
        string bestChar = string.Empty;
        float bestDist = float.PositiveInfinity;
        bool strictTied = false;
        bool prevInTie = false;
        string prevCharInTie = string.Empty;

        bool prevWithinHysteresis = false;
        string prevHysteresisChar = string.Empty;
        float prevHysteresisDist = float.PositiveInfinity;

        if (candidates != null)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                KanaCandidateHitArea area = candidates[i];
                if (!area.IsValidCandidate)
                    continue;

                float dist = (pointerLocal - area.Center).magnitude;
                bool isPrev = hasPreviousCandidate && area.Direction == previousDirection;

                if (dist <= area.Radius)
                {
                    if (!foundStrict || dist < bestDist - safeTieEps)
                    {
                        foundStrict = true;
                        bestDir = area.Direction;
                        bestChar = area.Character;
                        bestDist = dist;
                        strictTied = false;
                        prevInTie = isPrev;
                        prevCharInTie = isPrev ? area.Character : string.Empty;
                    }
                    else if (Mathf.Abs(dist - bestDist) <= safeTieEps)
                    {
                        strictTied = true;
                        if (isPrev)
                        {
                            prevInTie = true;
                            prevCharInTie = area.Character;
                        }
                    }
                }
                else if (isPrev && safeHysteresis > 0f && dist <= area.Radius + safeHysteresis)
                {
                    prevWithinHysteresis = true;
                    prevHysteresisChar = area.Character;
                    prevHysteresisDist = dist;
                }
            }
        }

        if (foundStrict)
        {
            if (strictTied)
            {
                if (prevInTie)
                    return KanaSubRingHitResult.ForCandidate(previousDirection, prevCharInTie, bestDist);
                return KanaSubRingHitResult.None;
            }

            return KanaSubRingHitResult.ForCandidate(bestDir, bestChar, bestDist);
        }

        if (prevWithinHysteresis)
            return KanaSubRingHitResult.ForCandidate(previousDirection, prevHysteresisChar, prevHysteresisDist);

        // どの候補円にも入っていない場合、外接半径＋取消余白の外側のみ取消領域とする
        float distFromSubCenter = (pointerLocal - subRingCenterLocal).magnitude;
        float cancelThreshold = Mathf.Max(0f, candidateOuterRadius) + Mathf.Max(0f, cancelOuterMargin);
        if (distFromSubCenter > cancelThreshold)
            return KanaSubRingHitResult.CancelOutside(distFromSubCenter);

        return KanaSubRingHitResult.None;
    }

    /// <summary>
    /// Sectorモード用：メインリングの環状セクター群と矩形キー群（中央閉じる・編集キー等）を
    /// 同一の共通座標系で判定し、対象を1つだけ返します（Phase 2.11）。
    /// 視覚的な境界余白は論理判定の隙間にせず、0/360度跨ぎ・リング回転角を含めて一意に決定します。
    /// </summary>
    public static KanaHitTarget ResolveSectorAndRectTarget(
        Vector2 pointerLocal,
        Vector2 ringCenterLocal,
        float ringRotationZDeg,
        IReadOnlyList<KanaSectorHitArea> sectorAreas,
        IReadOnlyList<KanaRectHitArea> rectAreas,
        KanaHitTarget previousTarget,
        float radialHysteresis = 3f,
        float angleHysteresisDeg = 3f,
        float rectHysteresisMargin = 3f,
        float tieEpsilon = 0.01f)
    {
        // 1. まず矩形キー（中央閉じる・編集キー等）を既存と同じ基準で評価
        KanaHitTarget rectHit = ResolveTarget(
            pointerLocal, null, rectAreas, previousTarget, rectHysteresisMargin, tieEpsilon);
        if (rectHit.IsValid)
            return rectHit;

        if (sectorAreas == null || sectorAreas.Count == 0)
            return KanaHitTarget.None;

        Vector2 rel = pointerLocal - ringCenterLocal;
        float dist = rel.magnitude;
        if (dist <= 0.0001f)
            return KanaHitTarget.None;

        // UnityのZ軸正回転は反時計回り(CCW)。上=0度・時計回り正のローカル角へ戻すには +ringRotationZDeg を加算する。
        float pointerCwDeg = KanaRingLayoutMath.VectorToClockwiseTopAngleDeg(rel);
        float ringLocalCwDeg = KanaRingLayoutMath.NormalizeAngle360(pointerCwDeg + ringRotationZDeg);

        float safeRadialHyst = Mathf.Max(0f, radialHysteresis);
        float safeAngleHyst = Mathf.Clamp(angleHysteresisDeg, 0f, 15f);

        // 2. 前候補がセクター内かつ角度・半径ヒステリシス範囲に留まっているか先に確認
        if (previousTarget.IsValid && previousTarget.Kind == KanaHitTargetKind.Row)
        {
            for (int i = 0; i < sectorAreas.Count; i++)
            {
                KanaSectorHitArea area = sectorAreas[i];
                if (!area.Target.SameTarget(previousTarget))
                    continue;

                bool inRadialHyst = dist >= Mathf.Max(0f, area.InnerRadius - safeRadialHyst) &&
                                    dist <= area.OuterRadius + safeRadialHyst;
                float angleDiff = Mathf.Abs(KanaRingLayoutMath.ShortestAngleDiffDeg(area.CenterAngleCwDeg, ringLocalCwDeg));
                if (inRadialHyst && angleDiff <= area.HalfSpanDeg + safeAngleHyst)
                {
                    KanaHitTarget kept = area.Target;
                    float midR = (area.InnerRadius + area.OuterRadius) * 0.5f;
                    Vector2 sectorCenterLocal = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(
                        KanaRingLayoutMath.NormalizeAngle360(area.CenterAngleCwDeg - ringRotationZDeg)) * midR;
                    kept.DistanceToCenter = (rel - sectorCenterLocal).magnitude;
                    return kept;
                }
                break;
            }
        }

        // 3. 厳密な環状セクター判定（論理境界に隙間なし・最短角度差で一意決定）
        KanaHitTarget bestTarget = KanaHitTarget.None;
        float bestAngleDiff = float.PositiveInfinity;
        bool tied = false;

        for (int i = 0; i < sectorAreas.Count; i++)
        {
            KanaSectorHitArea area = sectorAreas[i];
            if (!area.Target.IsValid || area.OuterRadius <= area.InnerRadius)
                continue;

            if (dist < area.InnerRadius || dist > area.OuterRadius)
                continue;

            float angleDiff = Mathf.Abs(KanaRingLayoutMath.ShortestAngleDiffDeg(area.CenterAngleCwDeg, ringLocalCwDeg));
            if (angleDiff > area.HalfSpanDeg + 0.001f)
                continue;

            if (!bestTarget.IsValid || angleDiff < bestAngleDiff - 0.001f)
            {
                bestTarget = area.Target;
                bestAngleDiff = angleDiff;
                tied = false;
            }
            else if (Mathf.Abs(angleDiff - bestAngleDiff) <= 0.001f)
            {
                tied = true;
            }
        }

        if (!bestTarget.IsValid)
            return KanaHitTarget.None;

        // 境界完全一致時は、前候補がなければ決定的に先に見つかった候補またはNone（論理境界は半開区間 [center-half, center+half) で一意化）
        if (tied)
        {
            // 半開区間ルール：時計回り方向で次のセクターへ進む側（delta >= 0）を優先して穴を作らない
            for (int i = 0; i < sectorAreas.Count; i++)
            {
                KanaSectorHitArea area = sectorAreas[i];
                if (dist < area.InnerRadius || dist > area.OuterRadius)
                    continue;

                float signed = KanaRingLayoutMath.ShortestAngleDiffDeg(area.CenterAngleCwDeg, ringLocalCwDeg);
                if (signed >= -area.HalfSpanDeg && signed < area.HalfSpanDeg)
                {
                    bestTarget = area.Target;
                    break;
                }
            }
        }

        // 選択セクターの代表中心までの距離を格納
        for (int i = 0; i < sectorAreas.Count; i++)
        {
            if (sectorAreas[i].Target.SameTarget(bestTarget))
            {
                float midR = (sectorAreas[i].InnerRadius + sectorAreas[i].OuterRadius) * 0.5f;
                Vector2 sectorCenterLocal = KanaRingLayoutMath.ClockwiseTopAngleToUnitVector(
                    KanaRingLayoutMath.NormalizeAngle360(sectorAreas[i].CenterAngleCwDeg - ringRotationZDeg)) * midR;
                bestTarget.DistanceToCenter = (rel - sectorCenterLocal).magnitude;
                break;
            }
        }

        return bestTarget;
    }

    /// <summary>
    /// Sectorモード用：サブリングの中央円形候補＋外周4扇形候補＋外側取消領域を判定します（Phase 2.11）。
    /// 内側の空白帯や疎な行の未割当スロットでは None を返し、誤確定も誤取消も行いません。
    /// </summary>
    public static KanaSubRingHitResult ResolveSubRingSectorTarget(
        Vector2 pointerLocal,
        Vector2 subRingCenterLocal,
        string centerCharacter,
        float centerRadius,
        float sectorInnerRadius,
        float sectorOuterRadius,
        IReadOnlyList<KanaSubRingSectorCandidate> outerSectors,
        float cancelOuterMargin,
        bool hasPreviousCandidate,
        KanaFlickDirection previousDirection,
        float radialHysteresis = 4f,
        float angleHysteresisDeg = 5f)
    {
        Vector2 rel = pointerLocal - subRingCenterLocal;
        float dist = rel.magnitude;
        float safeCenterR = Mathf.Max(0f, centerRadius);
        float safeInnerR = Mathf.Max(safeCenterR, sectorInnerRadius);
        float safeOuterR = Mathf.Max(safeInnerR, sectorOuterRadius);
        float safeRadialHyst = Mathf.Max(0f, radialHysteresis);
        float safeAngleHyst = Mathf.Clamp(angleHysteresisDeg, 0f, 20f);

        // 1. 中央候補（独立円形キー）を最優先で判定（他候補からの復帰も妨げない）
        bool hasCenter = !string.IsNullOrEmpty(centerCharacter) && safeCenterR > 0f;
        if (hasCenter)
        {
            float effectiveCenterR = (hasPreviousCandidate && previousDirection == KanaFlickDirection.Center)
                ? safeCenterR + safeRadialHyst
                : safeCenterR;
            if (dist <= effectiveCenterR)
                return KanaSubRingHitResult.ForCandidate(KanaFlickDirection.Center, centerCharacter, dist);
        }

        // 2. 外周扇形帯の判定（角度ヒステリシス付き）
        bool prevIsOuter = hasPreviousCandidate && previousDirection != KanaFlickDirection.Center;
        float effectiveMinR = prevIsOuter ? Mathf.Max(safeCenterR, safeInnerR - safeRadialHyst) : safeInnerR;
        float effectiveMaxR = prevIsOuter ? safeOuterR + safeRadialHyst : safeOuterR;

        if (dist >= effectiveMinR && dist <= effectiveMaxR && outerSectors != null && dist > 0.0001f)
        {
            float pointerCwDeg = KanaRingLayoutMath.VectorToClockwiseTopAngleDeg(rel);

            // 前候補が外周扇形でヒステリシス内に留まっていれば維持
            if (prevIsOuter)
            {
                for (int i = 0; i < outerSectors.Count; i++)
                {
                    KanaSubRingSectorCandidate cand = outerSectors[i];
                    if (cand.Direction == previousDirection && cand.IsValidCandidate)
                    {
                        float diff = Mathf.Abs(KanaRingLayoutMath.ShortestAngleDiffDeg(cand.CenterAngleCwDeg, pointerCwDeg));
                        if (diff <= cand.HalfSpanDeg + safeAngleHyst)
                            return KanaSubRingHitResult.ForCandidate(cand.Direction, cand.Character, dist);
                        break;
                    }
                }
            }

            // 厳密な象限セクター判定（半開区間 [center-half, center+half) で境界を一意化）
            if (dist >= safeInnerR && dist <= safeOuterR)
            {
                KanaSubRingSectorCandidate matched = default;
                bool found = false;
                float bestDiff = float.PositiveInfinity;

                for (int i = 0; i < outerSectors.Count; i++)
                {
                    KanaSubRingSectorCandidate cand = outerSectors[i];
                    float signed = KanaRingLayoutMath.ShortestAngleDiffDeg(cand.CenterAngleCwDeg, pointerCwDeg);
                    float absDiff = Mathf.Abs(signed);
                    if (absDiff <= cand.HalfSpanDeg + 0.001f)
                    {
                        if (!found || absDiff < bestDiff - 0.001f ||
                            (Mathf.Abs(absDiff - bestDiff) <= 0.001f && signed >= -cand.HalfSpanDeg && signed < cand.HalfSpanDeg))
                        {
                            matched = cand;
                            bestDiff = absDiff;
                            found = true;
                        }
                    }
                }

                if (found && matched.IsValidCandidate)
                    return KanaSubRingHitResult.ForCandidate(matched.Direction, matched.Character, dist);
            }
        }

        // 3. 最外周＋取消余白の外側のみ取消領域（内側の空白帯や未割当スロットでは取消しない）
        float cancelThreshold = safeOuterR + Mathf.Max(0f, cancelOuterMargin);
        if (dist > cancelThreshold)
            return KanaSubRingHitResult.CancelOutside(dist);

        return KanaSubRingHitResult.None;
    }

    private static void EvaluateStrictCandidate(
        KanaHitTarget candidate,
        float dist,
        bool isPrev,
        float tieEpsilon,
        ref KanaHitTarget bestTarget,
        ref float bestDist,
        ref bool tied,
        ref bool prevInTie)
    {
        if (!bestTarget.IsValid || dist < bestDist - tieEpsilon)
        {
            bestTarget = candidate;
            bestDist = dist;
            tied = false;
            prevInTie = isPrev;
        }
        else if (Mathf.Abs(dist - bestDist) <= tieEpsilon)
        {
            tied = true;
            if (isPrev)
                prevInTie = true;
        }
    }
}
