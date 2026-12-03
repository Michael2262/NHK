using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>通用累積工具的場景入口；每個元件持有獨立 Model，透過 UnityEvent 接演出或其他工具。</summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Scene Tools/Progress Accumulator Bridge")]
public sealed class ProgressAccumulatorBridge : MonoBehaviour
{
    [Tooltip("累積到此值時觸發一次達標事件，必須大於 0。設定在首次使用時擷取，執行期間不修改。")]
    [SerializeField, Min(0.001f)] private float threshold = 10f;

    [Tooltip("預設關閉：達標後進度歸零。開啟：達標後扣除一次門檻並保留餘額。\n" +
        "每次呼叫最多觸發一次；例如門檻 10、累積到 25，保留 15，等下次正數輸入再判定。")]
    [SerializeField] private bool keepRemainder = false;

    [Tooltip("達標並結算餘額後觸發，可拖入任何無參數方法，例如 WoodenManBehaviour.NotifyAction。\n" +
        "事件內再次呼叫累積方法會被忽略，避免遞迴；仍可呼叫 ResetProgress 清零。")]
    [SerializeField] private UnityEvent onThresholdReached = new UnityEvent();

    private ProgressAccumulatorModel model;
    public double CurrentProgress => model?.CurrentProgress ?? 0d;

    /// <summary>傳入固定增加量，亦可接 UnityEvent 的 Dynamic float。</summary>
    public void AddProgress(float amount)
    {
        if (!isActiveAndEnabled || !EnsureInitialized()) return;
        if (!model.TryAddProgress(amount, out string error)) ReportError(error);
    }

    /// <summary>例如 3、3,5、3~5、2,3~5,10；每次選一項，範圍可產生小數。</summary>
    public void AddProgressFromString(string expression)
    {
        if (!isActiveAndEnabled || !EnsureInitialized()) return;
        if (!model.TryAddProgressFromString(expression, out string error)) ReportError(error);
    }

    /// <summary>清空目前進度，不觸發達標事件；停用時也可明確清零。</summary>
    public void ResetProgress() => model?.ResetProgress();

    private bool EnsureInitialized()
    {
        if (model != null) return true;
        try
        {
            model = new ProgressAccumulatorModel(threshold, keepRemainder);
            model.OnThresholdReached += InvokeThresholdReached;
        }
        catch (ArgumentException exception) { ReportError(exception.Message); }
        return model != null;
    }

    private void InvokeThresholdReached()
    {
        try { onThresholdReached?.Invoke(); }
        catch (Exception exception) { Debug.LogException(exception, this); }
    }

    private void ReportError(string error)
        => Debug.LogWarning("[ProgressAccumulatorBridge] " + error, this);
}
