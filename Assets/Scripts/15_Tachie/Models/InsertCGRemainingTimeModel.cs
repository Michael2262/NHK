using System;

/// <summary>單輪插圖播放的剩餘秒數門檻；暫停續播沿用同一實例，新播放才重新建立。</summary>
public sealed class InsertCGRemainingTimeModel
{
    private readonly double threshold;
    private bool triggered;

    public InsertCGRemainingTimeModel(double threshold)
    {
        if (double.IsNaN(threshold) || double.IsInfinity(threshold) || threshold < 0d)
            throw new ArgumentOutOfRangeException(nameof(threshold), "剩餘秒數門檻必須是有限的非負數。");
        this.threshold = threshold;
    }

    /// <summary>首次達到或跨過門檻時回傳 true；先標記已觸發，避免事件回呼或續播重複通知。</summary>
    public bool TryTrigger(double remainingSeconds)
    {
        if (triggered || double.IsNaN(remainingSeconds) || double.IsInfinity(remainingSeconds)) return false;
        // 一幀跨過零秒也算到達門檻；開始時已少於門檻亦在第一次檢查時觸發。
        if (Math.Max(0d, remainingSeconds) > threshold) return false;
        triggered = true;
        return true;
    }
}
