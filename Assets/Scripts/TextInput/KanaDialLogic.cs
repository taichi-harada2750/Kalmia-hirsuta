using System;
using UnityEngine;

/// <summary>
/// ダイヤル回転更新の結果種別です（Phase 3.0）。
/// </summary>
public enum KanaDialUpdateStatus
{
    Inactive = 0,
    Dragging = 1,
    StopReached = 2,
    IgnoredNearCenter = 3,
    IgnoredAbnormalJump = 4,
    CancelledOutOfBounds = 5
}

/// <summary>
/// 黒電話型ダイヤル方式の純粋な角度計算・フレーム間積算・ストッパー到達判定（ヒステリシス付き）です。
/// Unity UIコンポーネントに依存せず、単体テスト可能です。
/// </summary>
public static class KanaDialRotationMath
{
    /// <summary>
    /// 角度を [0, 360) 度へ正規化します。
    /// </summary>
    public static float NormalizeAngle360(float angleDeg)
    {
        float a = angleDeg % 360f;
        if (a < 0f) a += 360f;
        if (a >= 360f) a -= 360f;
        return a;
    }

    /// <summary>
    /// 角度を (-180, 180] 度へ正規化します。
    /// </summary>
    public static float NormalizeAngleSigned(float angleDeg)
    {
        float a = NormalizeAngle360(angleDeg);
        if (a > 180f) a -= 360f;
        return a;
    }

    /// <summary>
    /// 2角度間の最短符号付き差分（[-180, 180]）を返します。0/360°跨ぎを正しく処理します。
    /// </summary>
    public static float DeltaAngleDeg(float fromDeg, float toDeg)
    {
        float diff = (toDeg - fromDeg) % 360f;
        if (diff > 180f) diff -= 360f;
        if (diff < -180f) diff += 360f;
        return diff;
    }

    /// <summary>
    /// 2Dベクトルから「上(0,+1)=0°・時計回り正」の角度 [0, 360) を算出します。
    /// </summary>
    public static float VectorToClockwiseTopAngleDeg(Vector2 v)
    {
        return NormalizeAngle360((float)(Math.Atan2(v.x, v.y) * (180.0 / Math.PI)));
    }

    /// <summary>
    /// 「上=0°・時計回り正」の角度から単位ベクトルを返します。
    /// </summary>
    public static Vector2 ClockwiseTopAngleToUnitVector(float cwAngleDeg)
    {
        double rad = cwAngleDeg * (Math.PI / 180.0);
        return new Vector2((float)Math.Sin(rad), (float)Math.Cos(rad));
    }

    /// <summary>
    /// 行キーの基準時中心角（上=0°・時計回り正）から固定ストッパー角までの正方向必要回転量（度）を算出します。
    /// ストッパー角と行中心角が一致して回転不要になるケースを防ぐため、極小値(<0.5°)は360°として扱います。
    /// </summary>
    public static float CalculateRequiredRotationDeg(
        float rowScreenCwDeg,
        float stopperCwDeg,
        KanaDialDirection direction)
    {
        float rowNorm = NormalizeAngle360(rowScreenCwDeg);
        float stopNorm = NormalizeAngle360(stopperCwDeg);

        float required = direction == KanaDialDirection.Clockwise
            ? NormalizeAngle360(stopNorm - rowNorm)
            : NormalizeAngle360(rowNorm - stopNorm);

        // いずれの行も回転なしで確定されないことを保証
        if (required < 0.5f)
            required = 360f;

        return required;
    }

    /// <summary>
    /// 進捗回転量（正方向への回転度）を Unity の Z軸ローカル回転角へ変換します。
    /// Unityの+Z回転は反時計回り正のため、時計回り回転はZ角を減算します。
    /// </summary>
    public static float ProgressToRingAngleZ(
        float baseRingAngleZ,
        float progressDeg,
        KanaDialDirection direction)
    {
        float z = direction == KanaDialDirection.Clockwise
            ? baseRingAngleZ - progressDeg
            : baseRingAngleZ + progressDeg;
        return NormalizeAngleSigned(z);
    }

    /// <summary>
    /// 行の基準角（リングローカル）と現在のリングZ回転角から、画面上の時計回り角 [0, 360) を算出します。
    /// </summary>
    public static float ComputeRowScreenCwAngleDeg(float rowLocalCwDeg, float currentRingAngleZ)
    {
        return NormalizeAngle360(rowLocalCwDeg - currentRingAngleZ);
    }
}

/// <summary>
/// 1回のダイヤルドラッグ操作（Grab〜Release/取消）の角度積算・制限・到達ヒステリシスを管理する純粋構造体です。
/// </summary>
public struct KanaDialDragSession
{
    private bool isActive;
    private KanaRow row;
    private float baseRingAngleZ;
    private float requiredRotationDeg;
    private float currentRotationDeg;
    private float peakRotationDeg;
    private float rotationGain;
    private float currentHandRotationDeg;
    private float peakHandRotationDeg;
    private float stopperCwDeg;
    private KanaDialDirection direction;
    private float arrivalToleranceDeg;
    private float arrivalHysteresisDeg;
    private float minValidRadius;
    private float maxValidRadius;
    private float maxStepDegPerFrame;
    private bool hasLastPointerAngle;
    private float lastPointerCwDeg;
    private bool isStopReached;
    private bool everReachedStop;

    public bool IsActive => isActive;
    public KanaRow Row => row;
    public float BaseRingAngleZ => baseRingAngleZ;
    public float RequiredRotationDeg => requiredRotationDeg;
    public float CurrentRotationDeg => currentRotationDeg;
    public float PeakRotationDeg => peakRotationDeg;
    public float RotationGain => rotationGain;
    public float CurrentHandRotationDeg => currentHandRotationDeg;
    public float PeakHandRotationDeg => peakHandRotationDeg;
    public float StopperCwDeg => stopperCwDeg;
    public KanaDialDirection Direction => direction;
    public bool IsStopReached => isStopReached;
    public bool EverReachedStop => everReachedStop;
    public float NormalizedProgress => requiredRotationDeg > 0.001f
        ? Math.Max(0f, Math.Min(1f, currentRotationDeg / requiredRotationDeg))
        : 0f;
    public float CurrentRingAngleZ => KanaDialRotationMath.ProgressToRingAngleZ(
        baseRingAngleZ, currentRotationDeg, direction);

    public void Reset()
    {
        isActive = false;
        currentRotationDeg = 0f;
        peakRotationDeg = 0f;
        currentHandRotationDeg = 0f;
        peakHandRotationDeg = 0f;
        requiredRotationDeg = 0f;
        rotationGain = 1.0f;
        hasLastPointerAngle = false;
        lastPointerCwDeg = 0f;
        isStopReached = false;
        everReachedStop = false;
    }

    public void Begin(
        KanaRow targetRow,
        float rowLocalCwDeg,
        float baseRingZ,
        Vector2 startLocalPos,
        Vector2 ringCenter,
        float stopperAngleCwDeg,
        KanaDialDirection dialDirection,
        float toleranceDeg = 3f,
        float hysteresisDeg = 5f,
        float minRadius = 24f,
        float maxRadius = 200f,
        float maxAngleJumpDeg = 90f,
        float dialRotationGain = 1.0f)
    {
        isActive = true;
        row = targetRow;
        baseRingAngleZ = KanaDialRotationMath.NormalizeAngleSigned(baseRingZ);
        stopperCwDeg = KanaDialRotationMath.NormalizeAngle360(stopperAngleCwDeg);
        direction = dialDirection;
        arrivalToleranceDeg = Math.Max(0f, toleranceDeg);
        arrivalHysteresisDeg = Math.Max(0f, hysteresisDeg);
        minValidRadius = Math.Max(1f, minRadius);
        maxValidRadius = Math.Max(minValidRadius + 10f, maxRadius);
        maxStepDegPerFrame = Math.Max(15f, maxAngleJumpDeg);
        rotationGain = Math.Max(1.0f, Math.Min(3.0f, dialRotationGain));

        float rowScreenCw = KanaDialRotationMath.ComputeRowScreenCwAngleDeg(rowLocalCwDeg, baseRingAngleZ);
        requiredRotationDeg = KanaDialRotationMath.CalculateRequiredRotationDeg(rowScreenCw, stopperCwDeg, direction);
        currentRotationDeg = 0f;
        peakRotationDeg = 0f;
        currentHandRotationDeg = 0f;
        peakHandRotationDeg = 0f;
        isStopReached = false;
        everReachedStop = false;

        Vector2 startVec = new Vector2(startLocalPos.x - ringCenter.x, startLocalPos.y - ringCenter.y);
        float startR = (float)Math.Sqrt(startVec.x * startVec.x + startVec.y * startVec.y);
        if (startR >= minValidRadius && startR <= maxValidRadius)
        {
            hasLastPointerAngle = true;
            lastPointerCwDeg = KanaDialRotationMath.VectorToClockwiseTopAngleDeg(startVec);
        }
        else
        {
            hasLastPointerAngle = false;
            lastPointerCwDeg = 0f;
        }
    }

    /// <summary>
    /// 連続フレーム間のポインタ角度差を積算し、クランプ・到達判定・外側離脱取消を更新します。
    /// </summary>
    public KanaDialUpdateStatus UpdatePointer(Vector2 localPos, Vector2 ringCenter, out bool reachedChanged)
    {
        reachedChanged = false;
        if (!isActive)
            return KanaDialUpdateStatus.Inactive;

        Vector2 vec = new Vector2(localPos.x - ringCenter.x, localPos.y - ringCenter.y);
        float r = (float)Math.Sqrt(vec.x * vec.x + vec.y * vec.y);

        // 明確な外側離脱は取消
        if (r > maxValidRadius)
        {
            return KanaDialUpdateStatus.CancelledOutOfBounds;
        }

        // 中心付近での角度飛びを無視
        if (r < minValidRadius)
        {
            return KanaDialUpdateStatus.IgnoredNearCenter;
        }

        float currentCwDeg = KanaDialRotationMath.VectorToClockwiseTopAngleDeg(vec);
        if (!hasLastPointerAngle)
        {
            hasLastPointerAngle = true;
            lastPointerCwDeg = currentCwDeg;
            return isStopReached ? KanaDialUpdateStatus.StopReached : KanaDialUpdateStatus.Dragging;
        }

        float rawCwDelta = KanaDialRotationMath.DeltaAngleDeg(lastPointerCwDeg, currentCwDeg);

        // 異常な座標ジャンプ判定は倍率適用前の「手の実角度差」に対して行う
        if (Math.Abs(rawCwDelta) > maxStepDegPerFrame)
        {
            return KanaDialUpdateStatus.IgnoredAbnormalJump;
        }

        lastPointerCwDeg = currentCwDeg;

        float signedHandDelta = direction == KanaDialDirection.Clockwise ? rawCwDelta : -rawCwDelta;
        currentHandRotationDeg += signedHandDelta;
        if (currentHandRotationDeg > peakHandRotationDeg)
            peakHandRotationDeg = currentHandRotationDeg;

        // 有効な手の角度差へ倍率を掛けてダイヤル回転量を積算（クランプ・到達・逆戻りはダイヤル角基準）
        float scaledDialDelta = signedHandDelta * rotationGain;
        float nextRotation = currentRotationDeg + scaledDialDelta;
        if (nextRotation < 0f) nextRotation = 0f;
        if (nextRotation > requiredRotationDeg) nextRotation = requiredRotationDeg;

        currentRotationDeg = nextRotation;
        if (currentRotationDeg > peakRotationDeg)
            peakRotationDeg = currentRotationDeg;

        bool prevReached = isStopReached;
        if (!isStopReached)
        {
            if (currentRotationDeg >= Math.Max(0f, requiredRotationDeg - arrivalToleranceDeg))
            {
                isStopReached = true;
                everReachedStop = true;
            }
        }
        else
        {
            float releaseThreshold = Math.Max(0f, requiredRotationDeg - (arrivalToleranceDeg + arrivalHysteresisDeg));
            if (currentRotationDeg < releaseThreshold)
            {
                isStopReached = false;
            }
        }

        reachedChanged = (prevReached != isStopReached);
        return isStopReached ? KanaDialUpdateStatus.StopReached : KanaDialUpdateStatus.Dragging;
    }
}
