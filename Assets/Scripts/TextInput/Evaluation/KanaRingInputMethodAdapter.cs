using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 現行の KanaRingController / KanaRingLayout（Circle / Sector 方式）を
/// 方式非依存の IKanaInputMethodAdapter へ接続するアダプタです。
/// Phase 3 のダイヤル式では別アダプタを実装するだけで同一の評価基盤へ接続できます。
/// </summary>
public class KanaRingInputMethodAdapter : MonoBehaviour, IKanaInputMethodAdapter
{
    public const string MethodCircle = "circle";
    public const string MethodSector = "sector";
    public const string MethodDial = "dial";

    private static readonly string[] SupportedMethods = { MethodCircle, MethodSector, MethodDial };

    [SerializeField] private KanaRingController ringController;
    [SerializeField] private KanaRingLayout ringLayout;
    [SerializeField] private KanaKeyboardPresenter keyboardPresenter;
    [SerializeField] private TextInputController textInputController;

    private bool isSubscribed;
    private string lastObservedMethodId;

    public string MethodId => ResolveMethodId();
    public string DisplayName
    {
        get
        {
            string id = MethodId;
            if (id == MethodDial) return "Dial (黒電話ダイヤル)";
            if (id == MethodSector) return "Sector (扇形)";
            return "Circle (円形)";
        }
    }
    public IReadOnlyList<string> AvailableMethodIds => SupportedMethods;
    public bool CanSwitchMethodNow => ringController == null || ringController.IsIdleForModeSwitch();
    public KanaInputDeviceMode InputDeviceMode =>
        ringController != null ? ringController.InputDeviceMode : KanaInputDeviceMode.Hand;

    public bool TrySetInputDeviceMode(KanaInputDeviceMode mode, out string failureReason)
    {
        ResolveReferences();
        if (ringController == null)
        {
            failureReason = "KanaRingController が見つかりません。";
            return false;
        }

        return ringController.TrySetInputDeviceMode(mode, out failureReason);
    }

    public event Action<KanaInputMethodObservation> OnObservationEvent;
    public event Action<KanaHandTrackingSample> OnHandSampleObserved;
    public event Action<string, string> OnExternalMethodChanged;

    private void Awake()
    {
        ResolveReferences();
        lastObservedMethodId = ResolveMethodId();
    }

    private void OnEnable()
    {
        ResolveReferences();
        lastObservedMethodId = ResolveMethodId();
        SubscribeControllerEvents();
    }

    private void OnDisable()
    {
        UnsubscribeControllerEvents();
    }

    private void Update()
    {
        string current = ResolveMethodId();
        if (!string.IsNullOrEmpty(lastObservedMethodId) &&
            !string.Equals(lastObservedMethodId, current, StringComparison.Ordinal))
        {
            string prev = lastObservedMethodId;
            lastObservedMethodId = current;
            OnExternalMethodChanged?.Invoke(prev, current);
        }
    }

    public bool TrySwitchMethod(string methodId)
    {
        ResolveReferences();
        if (ringLayout == null || string.IsNullOrWhiteSpace(methodId))
            return false;

        if (!CanSwitchMethodNow)
            return false;

        if (string.Equals(methodId, MethodDial, StringComparison.OrdinalIgnoreCase))
        {
            ringLayout.SetInputMethodMode(KanaInputMethodMode.Dial, ringController);
            ringController?.ResetTransientStateForEvaluation();
            lastObservedMethodId = ResolveMethodId();
            return true;
        }

        KanaKeyShape targetShape;
        if (string.Equals(methodId, MethodCircle, StringComparison.OrdinalIgnoreCase))
            targetShape = KanaKeyShape.Circle;
        else if (string.Equals(methodId, MethodSector, StringComparison.OrdinalIgnoreCase))
            targetShape = KanaKeyShape.Sector;
        else
            return false;

        ringLayout.SetInputMethodMode(KanaInputMethodMode.Standard, ringController);
        ringLayout.SetKeyShape(targetShape, ringController);
        ringController?.ResetTransientStateForEvaluation();
        lastObservedMethodId = ResolveMethodId();
        return true;
    }

    public HashSet<char> GetSupportedCharacters()
    {
        ResolveReferences();
        HashSet<char> set = new HashSet<char>();

        KanaRowEntry[] rows = ringController != null
            ? ringController.GetRowEntries()
            : KanaTable.CreateDefaultRows();

        if (rows != null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                for (int d = 0; d < KanaTable.AllDirections.Length; d++)
                {
                    if (rows[i].TryGetCharacter(KanaTable.AllDirections[d], out string ch) && !string.IsNullOrEmpty(ch))
                    {
                        string norm = KanaTextInputMetrics.NormalizeNfc(ch);
                        for (int k = 0; k < norm.Length; k++)
                            set.Add(norm[k]);
                    }
                }
            }
        }

        return set;
    }

    public string GetCurrentText()
    {
        ResolveReferences();
        if (textInputController != null && textInputController.InputField != null)
            return textInputController.InputField.text ?? string.Empty;
        return string.Empty;
    }

    public void SetText(string text)
    {
        ResolveReferences();
        if (textInputController == null)
            return;

        if (string.IsNullOrEmpty(text))
        {
            textInputController.ClearText();
        }
        else if (textInputController.InputField != null)
        {
            textInputController.InputField.text = text;
            int len = text.Length;
            textInputController.InputField.selectionStringAnchorPosition = len;
            textInputController.InputField.selectionStringFocusPosition = len;
        }
    }

    public void EnsureKeyboardReadyForTrial()
    {
        ResolveReferences();
        if (keyboardPresenter == null)
            return;

        if (!keyboardPresenter.IsShown)
        {
            Vector3 anchorPos = textInputController != null && textInputController.InputField != null
                ? textInputController.InputField.transform.position
                : transform.position;
            keyboardPresenter.Show(anchorPos, textInputController, null, textInputController != null ? textInputController.InputField : null);
        }
    }

    public void ResetTransientStateForTrial()
    {
        ResolveReferences();
        ringController?.ResetTransientStateForEvaluation();
    }

    public string GetConfigFingerprint()
    {
        ResolveReferences();
        string shape = ResolveMethodId();
        string deviceMode = ringController != null ? ringController.InputDeviceMode.ToString() : KanaInputDeviceMode.Hand.ToString();
        string inHand = ringController != null ? ringController.EffectiveInputHand.ToString() : "Unknown";
        string rotHand = ringController != null ? ringController.EffectiveRotationHand.ToString() : "Unknown";
        string editRole = ringController != null ? ringController.EditHandRole.ToString() : "Unknown";
        string editSide = ringLayout != null ? ringLayout.EditPanelSide.ToString() : "Unknown";
        string dialDir = ringLayout != null ? ringLayout.DialDirection.ToString() : "Clockwise";
        float dialGain = ringController != null ? ringController.DialRotationGain : 1.0f;
        float stopperDeg = ringLayout != null ? ringLayout.DialStopperAngleDeg : 18f;
        float dialTol = ringController != null ? ringController.DialArrivalToleranceDeg : 3f;
        return $"{shape}|{deviceMode}|{inHand}|{rotHand}|{editRole}|{editSide}|{dialDir}|{dialGain:F2}|{stopperDeg:F1}|{dialTol:F1}";
    }

    public KanaInputMethodMetadata CaptureMetadata()
    {
        ResolveReferences();
        float mainIn = 0f, mainOut = 0f, subIn = 0f, subOut = 0f;
        if (ringLayout != null)
        {
            ringLayout.GetMainSectorRadii(out mainIn, out mainOut);
            ringLayout.GetSubSectorRadii(out _, out subIn, out subOut);
        }

        return new KanaInputMethodMetadata
        {
            active_method_id = ResolveMethodId(),
            active_method_display_name = DisplayName,
            available_methods = SupportedMethods,
            input_device_mode = InputDeviceMode.ToString(),
            input_hand = ringController != null ? ringController.EffectiveInputHand.ToString() : string.Empty,
            aux_hand = ringController != null ? ringController.EffectiveRotationHand.ToString() : string.Empty,
            edit_hand_role = ringController != null ? ringController.EditHandRole.ToString() : string.Empty,
            swap_hand_roles = ringController != null && ringController.SwapHandRoles,
            edit_panel_side = ringLayout != null ? ringLayout.EditPanelSide.ToString() : string.Empty,
            main_ring_radius = ringLayout != null ? ringLayout.MainRingRadius : 0f,
            row_key_diameter = ringLayout != null ? ringLayout.RowKeyDiameter : 0f,
            sub_ring_radius = ringLayout != null ? ringLayout.SubRingRadius : 0f,
            candidate_key_diameter = ringLayout != null ? ringLayout.CandidateKeyDiameter : 0f,
            close_key_diameter = ringLayout != null ? ringLayout.CloseKeyDiameter : 0f,
            main_sector_inner_radius = mainIn,
            main_sector_outer_radius = mainOut,
            sub_sector_inner_radius = subIn,
            sub_sector_outer_radius = subOut,
            hit_test_hysteresis_margin = ringController != null ? ringController.HitTestHysteresisMargin : 0f,
            sub_ring_expand_delay = ringController != null ? ringController.SubRingExpandDelay : 0f,
            sub_ring_continuous_move_threshold = ringController != null ? ringController.SubRingContinuousMoveThreshold : 0f,
            open_hand_debounce_seconds = ringController != null ? ringController.OpenHandDebounceSeconds : 0f,
            summon_input_cooldown = ringController != null ? ringController.SummonInputCooldown : 0f,
            enable_ring_rotation = ringController != null && ringController.EnableRingRotation,
            use_live_cursor_transform = ringController != null && ringController.UseLiveCursorTransform,
            coordinate_system = "KeyboardRect Local (World Space Canvas local units, non-metric)",
            sampling_method = "Per-frame KISManager.OnHandStateUpdated smoothed cursor position",
            dial_direction = ringLayout != null ? ringLayout.DialDirection.ToString() : KanaDialDirection.Clockwise.ToString(),
            dial_rotation_gain = ringController != null ? ringController.DialRotationGain : 1.0f,
            dial_stopper_angle_deg = ringLayout != null ? ringLayout.DialStopperAngleDeg : 18f,
            dial_arrival_tolerance_deg = ringController != null ? ringController.DialArrivalToleranceDeg : 3f,
            dial_arrival_hysteresis_deg = ringController != null ? ringController.DialArrivalHysteresisDeg : 5f,
            dial_return_duration_sec = ringController != null ? ringController.DialReturnDuration : 0.2f,
            dial_center_dead_radius = ringController != null ? ringController.DialCenterDeadRadius : 24f,
            dial_outer_cancel_margin = ringController != null ? ringController.DialOuterCancelMargin : 65f,
            dial_max_angle_jump_deg = ringController != null ? ringController.DialMaxAngleJumpPerFrameDeg : 90f,
            dial_subring_anchor_policy = "FixedStopperRingAnchor (clamped to visible bounds)"
        };
    }

    private string ResolveMethodId()
    {
        if (ringLayout != null)
        {
            if (ringLayout.IsDialMode)
                return MethodDial;
            if (ringLayout.UsesSectorShape)
                return MethodSector;
        }
        return MethodCircle;
    }

    private void ResolveReferences()
    {
        if (ringController == null)
            ringController = FindObjectOfType<KanaRingController>(true);
        if (ringLayout == null && ringController != null)
            ringLayout = ringController.RingLayout;
        if (ringLayout == null)
            ringLayout = FindObjectOfType<KanaRingLayout>(true);
        if (keyboardPresenter == null && ringController != null)
            keyboardPresenter = ringController.KeyboardPresenter;
        if (keyboardPresenter == null)
            keyboardPresenter = FindObjectOfType<KanaKeyboardPresenter>(true);
        if (textInputController == null && ringController != null)
            textInputController = ringController.TextInput;
        if (textInputController == null)
            textInputController = FindObjectOfType<TextInputController>(true);
    }

    private void SubscribeControllerEvents()
    {
        if (isSubscribed || ringController == null)
            return;

        ringController.OnObservationEvent += HandleObservation;
        ringController.OnHandSampleObserved += HandleHandSample;
        isSubscribed = true;
    }

    private void UnsubscribeControllerEvents()
    {
        if (!isSubscribed || ringController == null)
            return;

        ringController.OnObservationEvent -= HandleObservation;
        ringController.OnHandSampleObserved -= HandleHandSample;
        isSubscribed = false;
    }

    private void HandleObservation(KanaInputMethodObservation obs)
    {
        OnObservationEvent?.Invoke(obs);
    }

    private void HandleHandSample(KanaHandTrackingSample sample)
    {
        OnHandSampleObserved?.Invoke(sample);
    }
}
