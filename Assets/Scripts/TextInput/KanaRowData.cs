using System;
using UnityEngine;

/// <summary>
/// かな文字盤の10行を識別します。
/// 既存シーンのシリアライズ互換性を保つため、A = 0 を維持します。
/// </summary>
public enum KanaRow
{
    A = 0,
    Ka = 1,
    Sa = 2,
    Ta = 3,
    Na = 4,
    Ha = 5,
    Ma = 6,
    Ya = 7,
    Ra = 8,
    Wa = 9
}

/// <summary>
/// 操作手の選択モードです。
/// </summary>
public enum KanaHandSelectionMode
{
    /// <summary>右手・左手・マウスいずれでも召喚でき、召喚した手をそのセッションの操作手としてロックします。</summary>
    AnyHandSessionLock = 0,
    /// <summary>Inspectorで指定した片手（inputHand / summonHand）のみを受け付けます。</summary>
    FixedHand = 1
}

/// <summary>
/// 文字盤の召喚配置方式です。
/// </summary>
public enum KanaSummonPlacementMode
{
    /// <summary>入力欄の下（空きがない場合は上/右/左）に固定配置します（既定）。</summary>
    FixedBelowInputField = 0,
    /// <summary>召喚時の手位置を基準に配置します（画面内クランプ付き）。</summary>
    NearHandPosition = 1
}

/// <summary>
/// 補助・編集キー（削除・濁点・小文字・空白・句読点・改行・全消去）を担当する手の役割設定です（Phase 2.10）。
/// </summary>
public enum KanaEditHandRole
{
    /// <summary>回転担当手（通常左手）が補助・編集キーも担当します（既定）。</summary>
    RotationHand = 0,
    /// <summary>旧方式：文字入力担当手（通常右手）が補助・編集キーも担当します。</summary>
    InputHand = 1
}

/// <summary>
/// 補助・編集キー群をメインリングの左右どちら側に配置するかの設定です（Phase 2.10）。
/// </summary>
public enum KanaEditPanelSide
{
    /// <summary>メインリングの右側（現行既定）。</summary>
    Right = 0,
    /// <summary>メインリングの左側（外接範囲をリング中心に対して鏡像配置。キー順・文字は反転しません）。</summary>
    Left = 1
}

/// <summary>
/// かな文字盤のキー形状モードです（Phase 2.11）。
/// 既存シーン・Prefabの未設定値（0）が Circle になるよう Circle = 0 を維持します。
/// </summary>
public enum KanaKeyShape
{
    /// <summary>従来の円形キー方式（Phase 2.10.1 互換既定）。</summary>
    Circle = 0,
    /// <summary>環状セクター（扇形）キー方式（中央候補は独立円形キー）。</summary>
    Sector = 1
}

/// <summary>
/// かな文字盤の操作方式です（Phase 3.0）。
/// 既存シーンの未設定値（0）が Standard（Circle/Sector）になるよう Standard = 0 を維持します。
/// </summary>
public enum KanaInputMethodMode
{
    /// <summary>従来の直接Grab＋サブリング展開方式（KeyShapeによりCircle/Sectorを表示）。</summary>
    Standard = 0,
    /// <summary>黒電話型ダイヤル方式（行選択を回転操作で行い、段選択は円形サブリングを流用）。</summary>
    Dial = 1
}

/// <summary>
/// 黒電話型ダイヤルの正方向（回転方向）です（Phase 3.0）。
/// </summary>
public enum KanaDialDirection
{
    /// <summary>時計回り（既定）。</summary>
    Clockwise = 0,
    /// <summary>反時計回り。</summary>
    CounterClockwise = 1
}

/// <summary>
/// サブリングの5方向（中央＋斜め4方向）を表します。
/// 表示配置と角度判定で共通利用します。
/// </summary>
public enum KanaFlickDirection
{
    Center = 0,
    TopRight = 1,
    BottomRight = 2,
    BottomLeft = 3,
    TopLeft = 4
}

/// <summary>
/// 1行分の表示ラベルと5方向の候補文字を保持するデータ構造です。
/// 疎な行の未割当方向は空文字列として扱います。
/// </summary>
[Serializable]
public struct KanaRowEntry
{
    public KanaRow row;
    public string rowLabel;
    public string center;
    public string topRight;
    public string bottomRight;
    public string bottomLeft;
    public string topLeft;

    public KanaRowEntry(
        KanaRow row,
        string rowLabel,
        string center,
        string topRight,
        string bottomRight,
        string bottomLeft,
        string topLeft)
    {
        this.row = row;
        this.rowLabel = rowLabel;
        this.center = center ?? string.Empty;
        this.topRight = topRight ?? string.Empty;
        this.bottomRight = bottomRight ?? string.Empty;
        this.bottomLeft = bottomLeft ?? string.Empty;
        this.topLeft = topLeft ?? string.Empty;
    }

    public string GetCharacter(KanaFlickDirection direction)
    {
        switch (direction)
        {
            case KanaFlickDirection.Center:
                return center ?? string.Empty;
            case KanaFlickDirection.TopRight:
                return topRight ?? string.Empty;
            case KanaFlickDirection.BottomRight:
                return bottomRight ?? string.Empty;
            case KanaFlickDirection.BottomLeft:
                return bottomLeft ?? string.Empty;
            case KanaFlickDirection.TopLeft:
                return topLeft ?? string.Empty;
            default:
                return string.Empty;
        }
    }

    public bool TryGetCharacter(KanaFlickDirection direction, out string character)
    {
        character = GetCharacter(direction);
        return !string.IsNullOrEmpty(character);
    }
}

/// <summary>
/// 全10行のデフォルトかな配列と、表示・判定で共有する方向テーブルを提供します。
/// </summary>
public static class KanaTable
{
    public static readonly KanaFlickDirection[] AllDirections =
    {
        KanaFlickDirection.Center,
        KanaFlickDirection.TopRight,
        KanaFlickDirection.BottomRight,
        KanaFlickDirection.BottomLeft,
        KanaFlickDirection.TopLeft
    };

    public static KanaRowEntry[] CreateDefaultRows()
    {
        return new[]
        {
            new KanaRowEntry(KanaRow.A,  "あ", "あ", "い", "う", "え", "お"),
            new KanaRowEntry(KanaRow.Ka, "か", "か", "き", "く", "け", "こ"),
            new KanaRowEntry(KanaRow.Sa, "さ", "さ", "し", "す", "せ", "そ"),
            new KanaRowEntry(KanaRow.Ta, "た", "た", "ち", "つ", "て", "と"),
            new KanaRowEntry(KanaRow.Na, "な", "な", "に", "ぬ", "ね", "の"),
            new KanaRowEntry(KanaRow.Ha, "は", "は", "ひ", "ふ", "へ", "ほ"),
            new KanaRowEntry(KanaRow.Ma, "ま", "ま", "み", "む", "め", "も"),
            new KanaRowEntry(KanaRow.Ya, "や", "や", "",   "ゆ", "",   "よ"),
            new KanaRowEntry(KanaRow.Ra, "ら", "ら", "り", "る", "れ", "ろ"),
            new KanaRowEntry(KanaRow.Wa, "わ", "わ", "",   "を", "",   "ん"),
        };
    }

    public static bool TryFindRow(KanaRowEntry[] rows, KanaRow targetRow, out KanaRowEntry entry)
    {
        if (rows != null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].row == targetRow)
                {
                    entry = rows[i];
                    return true;
                }
            }
        }

        entry = default;
        return false;
    }

    /// <summary>
    /// サブリング上の各方向の単位ベクトルを返します。
    /// 配置とフリック角度判定で必ずこの定義を共有します。
    /// </summary>
    public static Vector2 GetDirectionUnitVector(KanaFlickDirection direction)
    {
        const float diag = 0.70710678f; // 1 / sqrt(2)
        switch (direction)
        {
            case KanaFlickDirection.TopRight:
                return new Vector2(diag, diag);
            case KanaFlickDirection.BottomRight:
                return new Vector2(diag, -diag);
            case KanaFlickDirection.BottomLeft:
                return new Vector2(-diag, -diag);
            case KanaFlickDirection.TopLeft:
                return new Vector2(-diag, diag);
            default:
                return Vector2.zero;
        }
    }

    public static Vector2 GetDirectionOffset(KanaFlickDirection direction, float radius)
    {
        return GetDirectionUnitVector(direction) * Mathf.Max(0f, radius);
    }
}

/// <summary>
/// 位置差に基づくフリック方向判定（デッドゾーン＋距離/角度ヒステリシス付き）。
/// 表示用方向ベクトル（KanaTable.GetDirectionUnitVector）と共通の方向規則を使用します。
/// </summary>
public static class KanaFlickDirectionResolver
{
    public static KanaFlickDirection Resolve(
        Vector2 localDelta,
        KanaFlickDirection currentDirection,
        float deadZone,
        float deadZoneHysteresis = 4f,
        float angleHysteresisDeg = 10f)
    {
        float safeDeadZone = Mathf.Max(0f, deadZone);
        float safeDeadZoneHysteresis = Mathf.Clamp(deadZoneHysteresis, 0f, safeDeadZone * 0.5f);
        float distance = localDelta.magnitude;

        if (currentDirection == KanaFlickDirection.Center)
        {
            if (distance < safeDeadZone)
                return KanaFlickDirection.Center;
        }
        else
        {
            float returnThreshold = Mathf.Max(0f, safeDeadZone - safeDeadZoneHysteresis);
            if (distance < returnThreshold)
                return KanaFlickDirection.Center;
        }

        float angleDeg = Mathf.Atan2(localDelta.y, localDelta.x) * Mathf.Rad2Deg;
        KanaFlickDirection rawDirection = ResolveQuadrant(angleDeg);

        if (currentDirection == KanaFlickDirection.Center || currentDirection == rawDirection)
            return rawDirection;

        float safeAngleHysteresis = Mathf.Clamp(angleHysteresisDeg, 0f, 35f);
        float currentCenterAngle = GetDirectionCenterAngleDeg(currentDirection);
        float diffFromCurrentCenter = Mathf.Abs(Mathf.DeltaAngle(currentCenterAngle, angleDeg));

        if (diffFromCurrentCenter <= 45f + safeAngleHysteresis)
            return currentDirection;

        return rawDirection;
    }

    public static KanaFlickDirection ResolveQuadrant(float angleDeg)
    {
        if (angleDeg >= 0f && angleDeg < 90f)
            return KanaFlickDirection.TopRight;
        if (angleDeg >= -90f && angleDeg < 0f)
            return KanaFlickDirection.BottomRight;
        if (angleDeg >= -180f && angleDeg < -90f)
            return KanaFlickDirection.BottomLeft;
        return KanaFlickDirection.TopLeft;
    }

    public static float GetDirectionCenterAngleDeg(KanaFlickDirection direction)
    {
        Vector2 unit = KanaTable.GetDirectionUnitVector(direction);
        if (unit.x == 0f && unit.y == 0f)
            return 0f;

        return Mathf.Atan2(unit.y, unit.x) * Mathf.Rad2Deg;
    }
}

/// <summary>
/// 召喚直後およびトラッキング復帰時の誤入力防止を管理する純粋ロジックです。
/// 「入力禁止時間の経過」AND「追跡された開いた手の確認」の両方を満たした後の
/// 新規Grabからのみ操作を解禁します。
/// </summary>
public struct KanaSummonGuard
{
    private float lockedUntilTime;
    private bool unlockedForNewGrab;
    private bool sawTrackedOpenHand;

    public bool IsUnlocked => unlockedForNewGrab;
    public bool SawTrackedOpenHand => sawTrackedOpenHand;

    public void Begin(float currentTime, float cooldownSeconds)
    {
        lockedUntilTime = currentTime + Mathf.Max(0f, cooldownSeconds);
        unlockedForNewGrab = false;
        sawTrackedOpenHand = false;
    }

    public void RequireOpenHandAfterTrackingLoss()
    {
        unlockedForNewGrab = false;
        sawTrackedOpenHand = false;
    }

    public void Reset()
    {
        lockedUntilTime = 0f;
        unlockedForNewGrab = false;
        sawTrackedOpenHand = false;
    }

    /// <summary>
    /// 操作手の最新状態を反映し、新規Grabを受け入れ可能かどうかを返します。
    /// </summary>
    public bool UpdateHandState(float currentTime, bool isTracked, bool isGrabbing)
    {
        if (!isTracked)
        {
            // 追跡消失の疑似Releaseでは絶対に解禁しない
            unlockedForNewGrab = false;
            sawTrackedOpenHand = false;
            return false;
        }

        if (isGrabbing)
        {
            // 解禁前（時間経過前または開いた手未確認）に握っている場合は解禁しない
            if (!unlockedForNewGrab)
                sawTrackedOpenHand = false;
            return unlockedForNewGrab;
        }

        // 追跡された状態で手が開いている
        sawTrackedOpenHand = true;
        if (currentTime >= lockedUntilTime)
            unlockedForNewGrab = true;

        return unlockedForNewGrab;
    }

    public bool CanAcceptNewGrab(float currentTime, bool isTracked)
    {
        return isTracked && unlockedForNewGrab && currentTime >= lockedUntilTime;
    }
}

/// <summary>
/// 1回のGrab→Release操作につき高々1回のみ確定を許可し、
/// 追跡された安定したOpenHand（短いデバウンス）を経て次回新規Grabを受け付ける純粋ロジックです。
/// </summary>
public struct KanaInputOperationGate
{
    private long nextOperationId;
    private long activeOperationId;
    private bool isActive;
    private bool isConsumed;
    private bool hasStableOpenHand;
    private float openHandStartTime;

    public long ActiveOperationId => activeOperationId;
    public bool IsActive => isActive;
    public bool IsConsumed => isConsumed;
    public bool HasStableOpenHand => hasStableOpenHand;

    public void Reset()
    {
        activeOperationId = 0;
        isActive = false;
        isConsumed = true;
        hasStableOpenHand = false;
        openHandStartTime = -1f;
    }

    /// <summary>
    /// 追跡状態とGrab状態から、安定したOpenHandの確認状態を更新します。
    /// 追跡消失による疑似Releaseでは絶対にOpenHand確認扱いにしません。
    /// </summary>
    public void UpdateHandState(float currentTime, bool isTracked, bool isGrabbing, float openHandDebounceSeconds)
    {
        if (!isTracked)
        {
            hasStableOpenHand = false;
            openHandStartTime = -1f;
            return;
        }

        if (isGrabbing)
        {
            openHandStartTime = -1f;
            return;
        }

        // 追跡された状態で手が開いている
        if (openHandStartTime < 0f)
            openHandStartTime = currentTime;

        float debounce = Mathf.Max(0f, openHandDebounceSeconds);
        if (currentTime - openHandStartTime >= debounce)
            hasStableOpenHand = true;
    }

    /// <summary>
    /// 安定したOpenHand確認済みの状態から新規操作を開始し、一回限りの操作IDを発行します。
    /// </summary>
    public bool TryBeginOperation(bool isTracked, out long operationId)
    {
        return TryBeginOperation(isTracked, ref nextOperationId, out operationId);
    }

    /// <summary>
    /// 共有の単調増加カウンタを用いて、複数手間で絶対に衝突しない一意の操作IDを発行します（Phase 2.10）。
    /// </summary>
    public bool TryBeginOperation(bool isTracked, ref long sharedNextOperationId, out long operationId)
    {
        if (!isTracked || isActive || !hasStableOpenHand)
        {
            operationId = 0;
            return false;
        }

        hasStableOpenHand = false;
        openHandStartTime = -1f;
        sharedNextOperationId++;
        nextOperationId = sharedNextOperationId;
        activeOperationId = sharedNextOperationId;
        isActive = true;
        isConsumed = false;
        operationId = activeOperationId;
        return true;
    }

    /// <summary>
    /// 指定した操作IDの確定権を一度だけ消費します。
    /// 重複通知・再入・未追跡Release・無効IDに対しては必ずfalseを返します。
    /// </summary>
    public bool TryConsumeForCommit(long operationId, bool isTracked)
    {
        if (!isTracked || !isActive || isConsumed || operationId <= 0 || operationId != activeOperationId)
            return false;

        // 再入や重複イベントを無害化するため、先に消費済みへ更新する
        isConsumed = true;
        isActive = false;
        return true;
    }

    /// <summary>
    /// 進行中の操作をキャンセルし、確定権を無効化します。
    /// </summary>
    public void CancelOperation()
    {
        isActive = false;
        isConsumed = true;
        hasStableOpenHand = false;
        openHandStartTime = -1f;
    }
}

/// <summary>
/// 既存 RingScrollController_Angular と同様の角度差分＋デッドゾーン＋慣性減衰で
/// メインリングの回転角を管理する純粋ロジックです。
/// </summary>
public struct KanaRingRotationLogic
{
    private float currentAngleDeg;
    private float angularVelocityDegPerSec;
    private Vector2 lastHandLocalPos;
    private bool isDragging;

    public float CurrentAngleDeg => currentAngleDeg;
    public float AngularVelocity => angularVelocityDegPerSec;
    public bool IsDragging => isDragging;
    public bool HasInertia => !isDragging && Mathf.Abs(angularVelocityDegPerSec) >= 1f;

    public void Reset(float initialAngleDeg = 0f)
    {
        currentAngleDeg = initialAngleDeg;
        angularVelocityDegPerSec = 0f;
        lastHandLocalPos = Vector2.zero;
        isDragging = false;
    }

    public void StopImmediately()
    {
        isDragging = false;
        angularVelocityDegPerSec = 0f;
    }

    public void BeginDrag(Vector2 handLocalPos)
    {
        isDragging = true;
        lastHandLocalPos = handLocalPos;
        angularVelocityDegPerSec = 0f;
    }

    public bool UpdateDrag(
        Vector2 handLocalPos,
        Vector2 ringCenterLocalPos,
        float deltaTime,
        float angleThresholdDeg,
        float rotationMultiplier,
        float minRadius = 10f)
    {
        if (!isDragging)
            return false;

        Vector2 from = lastHandLocalPos - ringCenterLocalPos;
        Vector2 to = handLocalPos - ringCenterLocalPos;
        lastHandLocalPos = handLocalPos;

        if (from.magnitude < minRadius || to.magnitude < minRadius)
            return false;

        float fromAngle = Mathf.Atan2(from.y, from.x) * Mathf.Rad2Deg;
        float toAngle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
        float angleDelta = Mathf.DeltaAngle(fromAngle, toAngle);

        if (Mathf.Abs(angleDelta) <= Mathf.Max(0f, angleThresholdDeg))
            return false;

        float applied = angleDelta * rotationMultiplier;
        currentAngleDeg = NormalizeAngle(currentAngleDeg + applied);
        if (deltaTime > 0.0001f)
            angularVelocityDegPerSec = Mathf.Clamp(applied / deltaTime, -720f, 720f);

        return true;
    }

    public void EndDrag()
    {
        isDragging = false;
    }

    public bool UpdateInertia(float deltaTime, float damping)
    {
        if (isDragging || Mathf.Abs(angularVelocityDegPerSec) < 1f)
            return false;

        currentAngleDeg = NormalizeAngle(currentAngleDeg + angularVelocityDegPerSec * deltaTime);
        float decay = Mathf.Clamp01(deltaTime * Mathf.Max(0.1f, damping));
        angularVelocityDegPerSec = angularVelocityDegPerSec * (1f - decay);

        if (Mathf.Abs(angularVelocityDegPerSec) < 1f)
            angularVelocityDegPerSec = 0f;

        return true;
    }

    private static float NormalizeAngle(float deg)
    {
        deg %= 360f;
        if (deg > 180f) deg -= 360f;
        if (deg < -180f) deg += 360f;
        return deg;
    }
}

/// <summary>
/// 現行レイアウトのサイズ・間隔・干渉を診断した結果を表します（Phase 2.9.3）。
/// </summary>
public struct KanaLayoutDiagnosticReport
{
    public float RowAdjacentCenterDistance;
    public float RowGap;
    public float SubCenterToOuterGap;
    public float SubOuterAdjacentGap;
    public float MainRingToEditPanelGap;
    public bool HasRowOverlap;
    public bool HasSubRingOverlap;
    public bool HasMainToEditOverlap;
}

/// <summary>
/// 円形レイアウトおよび画面内クランプ・入力欄回避配置の純粋な幾何計算を提供します。
/// </summary>
public static class KanaRingLayoutMath
{
    /// <summary>
    /// 補助・編集キー群の左右配置に応じた先頭キー中心（左上キー中心）とパネル外接矩形を算出します（Phase 2.10.4）。
    /// 左配置時はパネル全体の外接範囲をリング中心（x=0）に対して鏡像配置し、キーの並び順・文字・縦位置は維持します。
    /// </summary>
    public static void CalculateEditPanelPlacement(
        KanaEditPanelSide side,
        Vector2 baseRightOffset,
        Vector2 keySize,
        Vector2 keySpacing,
        int columns,
        int keyCount,
        out Vector2 topLeftKeyCenter,
        out Vector2 boundsMin,
        out Vector2 boundsMax)
    {
        int cols = columns > 0 ? columns : 1;
        int rows = keyCount > 0 ? (keyCount + cols - 1) / cols : 1;
        float spanX = (cols - 1) * (keySize.x + keySpacing.x);
        float spanY = (rows - 1) * (keySize.y + keySpacing.y);
        float halfW = keySize.x * 0.5f;
        float halfH = keySize.y * 0.5f;

        float firstCenterX = side == KanaEditPanelSide.Left
            ? -baseRightOffset.x - spanX
            : baseRightOffset.x;

        topLeftKeyCenter = new Vector2(firstCenterX, baseRightOffset.y);
        boundsMin = new Vector2(firstCenterX - halfW, baseRightOffset.y - spanY - halfH);
        boundsMax = new Vector2(firstCenterX + spanX + halfW, baseRightOffset.y + halfH);
    }

    public static KanaLayoutDiagnosticReport DiagnoseLayoutMetrics(
        int rowCount,
        float mainRingRadius,
        float rowKeyDiameter,
        float subRingRadius,
        float candidateKeyDiameter,
        float editPanelMinX,
        float hysteresisMargin = 4f)
    {
        return DiagnoseLayoutMetrics(
            rowCount,
            mainRingRadius,
            rowKeyDiameter,
            subRingRadius,
            candidateKeyDiameter,
            KanaEditPanelSide.Right,
            editPanelMinX,
            editPanelMinX,
            hysteresisMargin);
    }

    public static KanaLayoutDiagnosticReport DiagnoseLayoutMetrics(
        int rowCount,
        float mainRingRadius,
        float rowKeyDiameter,
        float subRingRadius,
        float candidateKeyDiameter,
        KanaEditPanelSide editPanelSide,
        float editPanelMinX,
        float editPanelMaxX,
        float hysteresisMargin = 4f)
    {
        float adjRow = CalculateAdjacentCenterDistance(rowCount, mainRingRadius);
        float rowGap = adjRow - rowKeyDiameter;

        float subCenterGap = subRingRadius - candidateKeyDiameter;
        float subOuterAdj = 1.41421356f * Mathf.Max(0f, subRingRadius);
        float subOuterGap = subOuterAdj - candidateKeyDiameter;

        float mainExtent = mainRingRadius + rowKeyDiameter * 0.5f;
        float mainToEditGap = editPanelSide == KanaEditPanelSide.Left
            ? (-mainExtent) - editPanelMaxX
            : editPanelMinX - mainExtent;

        float minSafeGap = Mathf.Max(0f, hysteresisMargin);
        return new KanaLayoutDiagnosticReport
        {
            RowAdjacentCenterDistance = adjRow,
            RowGap = rowGap,
            SubCenterToOuterGap = subCenterGap,
            SubOuterAdjacentGap = subOuterGap,
            MainRingToEditPanelGap = mainToEditGap,
            HasRowOverlap = rowGap < minSafeGap,
            HasSubRingOverlap = subCenterGap < minSafeGap || subOuterGap < minSafeGap,
            HasMainToEditOverlap = mainToEditGap < 2f
        };
    }
    public static Vector2 CalculateRingPosition(int index, int count, float radius, float startAngleDeg = 0f)
    {
        if (count <= 0)
            return Vector2.zero;

        float angleDeg = startAngleDeg + (360f * index / count);
        float angleRad = angleDeg * Mathf.Deg2Rad;
        return new Vector2(
            radius * Mathf.Sin(angleRad),
            radius * Mathf.Cos(angleRad));
    }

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
    /// 2Dベクトルから「上(0, +1)を0度・時計回り正」の角度 [0, 360) を算出します。
    /// CalculateRingPosition の角度規則と完全に一致します。
    /// </summary>
    public static float VectorToClockwiseTopAngleDeg(Vector2 v)
    {
        return NormalizeAngle360(Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg);
    }

    /// <summary>
    /// 「上を0度・時計回り正」の角度から単位ベクトルを算出します。
    /// </summary>
    public static Vector2 ClockwiseTopAngleToUnitVector(float cwAngleDeg)
    {
        float rad = cwAngleDeg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
    }

    /// <summary>
    /// 2つの時計回り角度の最短符号付き差（[-180, +180]）を返します。
    /// </summary>
    public static float ShortestAngleDiffDeg(float fromDeg, float toDeg)
    {
        return Mathf.DeltaAngle(fromDeg, toDeg);
    }

    /// <summary>
    /// サブリングの斜め4方向に対応する「上=0度・時計回り正」の中心角を返します。
    /// </summary>
    public static float GetSubRingDirectionClockwiseAngleDeg(KanaFlickDirection direction)
    {
        switch (direction)
        {
            case KanaFlickDirection.TopRight:
                return 45f;
            case KanaFlickDirection.BottomRight:
                return 135f;
            case KanaFlickDirection.BottomLeft:
                return 225f;
            case KanaFlickDirection.TopLeft:
                return 315f;
            default:
                return 0f;
        }
    }

    public static float CalculateAdjacentCenterDistance(int count, float radius)
    {
        if (count <= 1)
            return 0f;

        return 2f * Mathf.Max(0f, radius) * Mathf.Sin(Mathf.PI / count);
    }

    /// <summary>
    /// 2つの矩形の共通部分（Intersection）を返します。交差しない場合は fallback を返します。
    /// </summary>
    public static Rect IntersectRects(Rect a, Rect b, Rect fallback)
    {
        float xMin = Mathf.Max(a.xMin, b.xMin);
        float yMin = Mathf.Max(a.yMin, b.yMin);
        float xMax = Mathf.Min(a.xMax, b.xMax);
        float yMax = Mathf.Min(a.yMax, b.yMax);

        if (xMax <= xMin || yMax <= yMin)
            return fallback;

        return new Rect(xMin, yMin, xMax - xMin, yMax - yMin);
    }

    public static void FitBoundsInParent(
        Rect parentRect,
        Vector2 desiredCenter,
        Vector2 localBoundsMin,
        Vector2 localBoundsMax,
        float margin,
        float minScale,
        out Vector2 fittedCenter,
        out float fittedScale)
    {
        float safeMargin = Mathf.Max(0f, margin);
        float availWidth = Mathf.Max(1f, parentRect.width - safeMargin * 2f);
        float availHeight = Mathf.Max(1f, parentRect.height - safeMargin * 2f);

        float contentWidth = Mathf.Max(1f, localBoundsMax.x - localBoundsMin.x);
        float contentHeight = Mathf.Max(1f, localBoundsMax.y - localBoundsMin.y);

        float scaleX = availWidth / contentWidth;
        float scaleY = availHeight / contentHeight;
        fittedScale = Mathf.Clamp(Mathf.Min(1f, Mathf.Min(scaleX, scaleY)), Mathf.Clamp(minScale, 0.1f, 1f), 1f);

        float scaledMinX = localBoundsMin.x * fittedScale;
        float scaledMaxX = localBoundsMax.x * fittedScale;
        float scaledMinY = localBoundsMin.y * fittedScale;
        float scaledMaxY = localBoundsMax.y * fittedScale;

        float minCenterX = parentRect.xMin + safeMargin - scaledMinX;
        float maxCenterX = parentRect.xMax - safeMargin - scaledMaxX;
        float minCenterY = parentRect.yMin + safeMargin - scaledMinY;
        float maxCenterY = parentRect.yMax - safeMargin - scaledMaxY;

        float x = minCenterX <= maxCenterX
            ? Mathf.Clamp(desiredCenter.x, minCenterX, maxCenterX)
            : (minCenterX + maxCenterX) * 0.5f;

        float y = minCenterY <= maxCenterY
            ? Mathf.Clamp(desiredCenter.y, minCenterY, maxCenterY)
            : (minCenterY + maxCenterY) * 0.5f;

        fittedCenter = new Vector2(x, y);
    }

    /// <summary>
    /// 入力欄矩形を避けつつ、有効表示領域内に収まる最適な配置（下 → 上 → 右 → 左の優先順）を算出します。
    /// 縮小なしで収まる候補を優先し、いずれも縮小が必要な場合は最も大きく表示できる候補を選びます。
    /// </summary>
    public static void CalculatePlacementAroundInputField(
        Rect visibleBounds,
        Rect inputFieldRect,
        Vector2 localBoundsMin,
        Vector2 localBoundsMax,
        float margin,
        float inputFieldGap,
        float minScale,
        out Vector2 bestCenter,
        out float bestScale)
    {
        float safeMargin = Mathf.Max(0f, margin);
        float safeGap = Mathf.Max(0f, inputFieldGap);
        float contentWidth = Mathf.Max(1f, localBoundsMax.x - localBoundsMin.x);
        float contentHeight = Mathf.Max(1f, localBoundsMax.y - localBoundsMin.y);
        float localCenterOffsetX = (localBoundsMin.x + localBoundsMax.x) * 0.5f;
        float localCenterOffsetY = (localBoundsMin.y + localBoundsMax.y) * 0.5f;

        // 4つの候補領域：下（最優先）、上、右、左
        Rect[] candidateRegions =
        {
            // Below inputField
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                visibleBounds.yMin + safeMargin,
                visibleBounds.xMax - safeMargin,
                inputFieldRect.yMin - safeGap),
            // Above inputField
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                inputFieldRect.yMax + safeGap,
                visibleBounds.xMax - safeMargin,
                visibleBounds.yMax - safeMargin),
            // Right of inputField
            RectFromMinMax(
                inputFieldRect.xMax + safeGap,
                visibleBounds.yMin + safeMargin,
                visibleBounds.xMax - safeMargin,
                visibleBounds.yMax - safeMargin),
            // Left of inputField
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                visibleBounds.yMin + safeMargin,
                inputFieldRect.xMin - safeGap,
                visibleBounds.yMax - safeMargin)
        };

        float clampedMinScale = Mathf.Clamp(minScale, 0.1f, 1f);
        float inputCenterX = (inputFieldRect.xMin + inputFieldRect.xMax) * 0.5f;
        float inputCenterY = (inputFieldRect.yMin + inputFieldRect.yMax) * 0.5f;

        int chosenIndex = -1;
        float chosenScale = -1f;
        Vector2 chosenCenter = Vector2.zero;

        for (int i = 0; i < candidateRegions.Length; i++)
        {
            Rect region = candidateRegions[i];
            if (region.width <= 1f || region.height <= 1f)
                continue;

            float rawScale = Mathf.Min(1f, Mathf.Min(region.width / contentWidth, region.height / contentHeight));
            if (rawScale < clampedMinScale)
                continue;

            // 下/上は入力欄に寄せ、右/左は入力欄中央Yに合わせる
            Vector2 desiredCenter;
            if (i == 0) // Below: 上端を入力欄の下に揃える
            {
                float desiredX = inputCenterX - localCenterOffsetX * rawScale;
                float desiredY = region.yMax - localBoundsMax.y * rawScale;
                desiredCenter = new Vector2(desiredX, desiredY);
            }
            else if (i == 1) // Above: 下端を入力欄の上に揃える
            {
                float desiredX = inputCenterX - localCenterOffsetX * rawScale;
                float desiredY = region.yMin - localBoundsMin.y * rawScale;
                desiredCenter = new Vector2(desiredX, desiredY);
            }
            else if (i == 2) // Right
            {
                float desiredX = region.xMin - localBoundsMin.x * rawScale;
                float desiredY = inputCenterY - localCenterOffsetY * rawScale;
                desiredCenter = new Vector2(desiredX, desiredY);
            }
            else // Left
            {
                float desiredX = region.xMax - localBoundsMax.x * rawScale;
                float desiredY = inputCenterY - localCenterOffsetY * rawScale;
                desiredCenter = new Vector2(desiredX, desiredY);
            }

            FitBoundsInParent(
                region,
                desiredCenter,
                localBoundsMin,
                localBoundsMax,
                0f,
                clampedMinScale,
                out Vector2 candidateCenter,
                out float candidateScale);

            // 下側(i==0)で等倍(1.0)に収まるなら即確定。そうでなければ最も大きく表示できる候補を採用。
            if (i == 0 && candidateScale >= 0.999f)
            {
                bestCenter = candidateCenter;
                bestScale = candidateScale;
                return;
            }

            if (candidateScale > chosenScale + 0.01f)
            {
                chosenIndex = i;
                chosenScale = candidateScale;
                chosenCenter = candidateCenter;
            }
        }

        if (chosenIndex >= 0)
        {
            bestCenter = chosenCenter;
            bestScale = chosenScale;
            return;
        }

        // いずれの非重複領域もminScale未満なら、可視領域全体に対してフィットさせる
        Vector2 fallbackDesired = new Vector2(
            inputCenterX - localCenterOffsetX,
            inputFieldRect.yMin - safeGap - localBoundsMax.y);
        FitBoundsInParent(
            visibleBounds,
            fallbackDesired,
            localBoundsMin,
            localBoundsMax,
            safeMargin,
            clampedMinScale,
            out bestCenter,
            out bestScale);
    }

    /// <summary>
    /// 固定サイズ（scale = 1.0）のまま、入力欄を避けて有効表示領域内に収まる配置（下 → 上 → 右 → 左）を算出します。
    /// 収まらない場合は fitsInBounds = false と不足量（shortfallWidth / shortfallHeight）を返し、勝手に縮小しません。
    /// </summary>
    public static bool CalculateFixedSizePlacementAroundInputField(
        Rect visibleBounds,
        Rect inputFieldRect,
        Vector2 localBoundsMin,
        Vector2 localBoundsMax,
        float margin,
        float inputFieldGap,
        out Vector2 bestCenter,
        out float shortfallWidth,
        out float shortfallHeight)
    {
        float safeMargin = Mathf.Max(0f, margin);
        float safeGap = Mathf.Max(0f, inputFieldGap);
        float contentWidth = Mathf.Max(1f, localBoundsMax.x - localBoundsMin.x);
        float contentHeight = Mathf.Max(1f, localBoundsMax.y - localBoundsMin.y);
        float localCenterOffsetX = (localBoundsMin.x + localBoundsMax.x) * 0.5f;
        float localCenterOffsetY = (localBoundsMin.y + localBoundsMax.y) * 0.5f;

        Rect[] candidateRegions =
        {
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                visibleBounds.yMin + safeMargin,
                visibleBounds.xMax - safeMargin,
                inputFieldRect.yMin - safeGap),
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                inputFieldRect.yMax + safeGap,
                visibleBounds.xMax - safeMargin,
                visibleBounds.yMax - safeMargin),
            RectFromMinMax(
                inputFieldRect.xMax + safeGap,
                visibleBounds.yMin + safeMargin,
                visibleBounds.xMax - safeMargin,
                visibleBounds.yMax - safeMargin),
            RectFromMinMax(
                visibleBounds.xMin + safeMargin,
                visibleBounds.yMin + safeMargin,
                inputFieldRect.xMin - safeGap,
                visibleBounds.yMax - safeMargin)
        };

        float inputCenterX = (inputFieldRect.xMin + inputFieldRect.xMax) * 0.5f;
        float inputCenterY = (inputFieldRect.yMin + inputFieldRect.yMax) * 0.5f;

        int fallbackRegionIdx = 0;
        float minDeficitArea = float.MaxValue;
        float bestShortW = 0f;
        float bestShortH = 0f;

        for (int i = 0; i < candidateRegions.Length; i++)
        {
            Rect region = candidateRegions[i];
            float sw = Mathf.Max(0f, contentWidth - region.width);
            float sh = Mathf.Max(0f, contentHeight - region.height);

            if (sw <= 0.01f && sh <= 0.01f)
            {
                Vector2 desiredCenter = ComputeDesiredCenterForRegion(
                    i, region, inputCenterX, inputCenterY,
                    localBoundsMin, localBoundsMax, localCenterOffsetX, localCenterOffsetY);

                float minCenterX = region.xMin - localBoundsMin.x;
                float maxCenterX = region.xMax - localBoundsMax.x;
                float minCenterY = region.yMin - localBoundsMin.y;
                float maxCenterY = region.yMax - localBoundsMax.y;

                bestCenter = new Vector2(
                    Mathf.Clamp(desiredCenter.x, minCenterX, maxCenterX),
                    Mathf.Clamp(desiredCenter.y, minCenterY, maxCenterY));
                shortfallWidth = 0f;
                shortfallHeight = 0f;
                return true;
            }

            float deficit = sw + sh;
            if (deficit < minDeficitArea)
            {
                minDeficitArea = deficit;
                fallbackRegionIdx = i;
                bestShortW = sw;
                bestShortH = sh;
            }
        }

        // どの方向にも固定サイズでは収まらない場合：縮小せず、最も不足が少ない領域基準で可視領域内へクランプして警告情報を返す
        Rect bestRegion = candidateRegions[fallbackRegionIdx];
        Vector2 fallbackDesired = ComputeDesiredCenterForRegion(
            fallbackRegionIdx, bestRegion, inputCenterX, inputCenterY,
            localBoundsMin, localBoundsMax, localCenterOffsetX, localCenterOffsetY);

        FitBoundsInParent(
            visibleBounds,
            fallbackDesired,
            localBoundsMin,
            localBoundsMax,
            safeMargin,
            1f,
            out bestCenter,
            out _);

        shortfallWidth = bestShortW;
        shortfallHeight = bestShortH;
        return false;
    }

    private static Vector2 ComputeDesiredCenterForRegion(
        int regionIndex,
        Rect region,
        float inputCenterX,
        float inputCenterY,
        Vector2 localBoundsMin,
        Vector2 localBoundsMax,
        float localCenterOffsetX,
        float localCenterOffsetY)
    {
        if (regionIndex == 0) // Below
            return new Vector2(inputCenterX - localCenterOffsetX, region.yMax - localBoundsMax.y);
        if (regionIndex == 1) // Above
            return new Vector2(inputCenterX - localCenterOffsetX, region.yMin - localBoundsMin.y);
        if (regionIndex == 2) // Right
            return new Vector2(region.xMin - localBoundsMin.x, inputCenterY - localCenterOffsetY);
        return new Vector2(region.xMax - localBoundsMax.x, inputCenterY - localCenterOffsetY);
    }

    /// <summary>
    /// サブリング中心を可視領域内かつ入力欄と重ならない範囲へクランプします。
    /// 入力欄が上側にある場合のみ上端を制限し、入力欄より上にいる場合や不要な下押しを行いません。
    /// </summary>
    public static Vector2 ClampSubRingCenter(
        Vector2 desiredCenter,
        Rect visibleBounds,
        bool hasInputField,
        Rect inputFieldRect,
        float halfExtent,
        float inputFieldGap = 6f)
    {
        float safeExtent = Mathf.Max(0f, halfExtent);
        float minX = visibleBounds.xMin + safeExtent;
        float maxX = visibleBounds.xMax - safeExtent;
        float minY = visibleBounds.yMin + safeExtent;
        float maxY = visibleBounds.yMax - safeExtent;

        if (hasInputField)
        {
            // 入力欄がサブリング希望位置より上側にある場合のみ、上端が入力欄下端を超えないよう制限する
            float safeGap = Mathf.Max(0f, inputFieldGap);
            if (desiredCenter.y < inputFieldRect.yMin &&
                desiredCenter.y + safeExtent > inputFieldRect.yMin - safeGap)
            {
                float avoidInputMaxY = inputFieldRect.yMin - safeExtent - safeGap;
                if (avoidInputMaxY >= minY)
                    maxY = Mathf.Min(maxY, avoidInputMaxY);
            }
        }

        float x = minX <= maxX ? Mathf.Clamp(desiredCenter.x, minX, maxX) : (minX + maxX) * 0.5f;
        float y = minY <= maxY ? Mathf.Clamp(desiredCenter.y, minY, maxY) : (minY + maxY) * 0.5f;
        return new Vector2(x, y);
    }

    private static Rect RectFromMinMax(float xMin, float yMin, float xMax, float yMax)
    {
        return new Rect(xMin, yMin, Mathf.Max(0f, xMax - xMin), Mathf.Max(0f, yMax - yMin));
    }
}
