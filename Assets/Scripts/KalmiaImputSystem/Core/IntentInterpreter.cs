using System;
using UnityEngine;

namespace KIS.Core
{
    ///<summary>
    /// GestureRecognizerで検出されたIntentを発火・中継する。
    /// </summary>
    public class IntentInterpreter
    {
        public bool EnableDebugLog { get; set; } = false;
        public event Action<IntentType, HandData> OnIntentDetected;

        public void Process(IntentType intent, HandData handData)
        {
            if (intent != IntentType.None)
            {
                if (EnableDebugLog)
                    Debug.Log($"[KIS] インテントを検出: {intent} ({handData.hand})");
                OnIntentDetected?.Invoke(intent, handData);
            }
        }
    }
}