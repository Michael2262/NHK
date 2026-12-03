using System;
using System.Globalization;

/// <summary>場景內的進度累積與隨機輸入規則，不依賴 Unity 或任何小遊戲。</summary>
public sealed class ProgressAccumulatorModel
{
    private struct Option
    {
        public float Minimum;
        public float Maximum;
    }

    private readonly Func<double> nextRandom;
    private bool notifying;

    public float Threshold { get; }
    public bool KeepRemainder { get; }
    public double CurrentProgress { get; private set; }
    public event Action OnThresholdReached;

    public ProgressAccumulatorModel(float threshold, bool keepRemainder = false, Func<double> nextRandom = null)
    {
        if (!IsFinite(threshold) || threshold <= 0f)
            throw new ArgumentException("達標門檻必須是有限的正數。", nameof(threshold));
        Threshold = threshold;
        KeepRemainder = keepRemainder;
        var random = new Random();
        this.nextRandom = nextRandom ?? random.NextDouble;
    }

    /// <summary>零不累積；每次正數輸入最多觸發一次，先結算餘額再通知。</summary>
    public bool TryAddProgress(float amount, out string error)
    {
        error = null;
        if (notifying) return true; // 忽略達標事件內的巢狀累積，避免接線造成無限遞迴。
        if (!IsFinite(amount) || amount < 0f)
        {
            error = "增加量必須是有限的非負數。";
            return false;
        }
        if (amount == 0f) return true;

        double total = CurrentProgress + amount;
        if (!IsFinite(total))
        {
            error = "累積結果超出可表示範圍，已保留原進度。";
            return false;
        }
        if (total < Threshold)
        {
            CurrentProgress = total;
            return true;
        }

        // 即使超過多倍門檻也只扣一次；剩餘值留待下次正數輸入判定，不自動補發。
        CurrentProgress = KeepRemainder ? total - Threshold : 0d;
        notifying = true;
        try { OnThresholdReached?.Invoke(); }
        finally { notifying = false; }
        return true;
    }

    /// <summary>逗號分隔等機率選項，單一 ~ 表示連續範圍；整段有效才抽選與累積。</summary>
    public bool TryAddProgressFromString(string expression, out string error)
    {
        error = null;
        if (notifying) return true;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "輸入不可空白；例如 3、3~5 或 2,3~5,10。";
            return false;
        }

        string[] entries = expression.Split(',');
        var options = new Option[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            string[] bounds = entries[i].Split('~');
            if (bounds.Length > 2 || !TryReadNumber(bounds[0], out float minimum))
            {
                error = $"第 {i + 1} 項格式無效；請用非負數或 最小值~最大值，小數點使用 .。";
                return false;
            }
            float maximum = minimum;
            if (bounds.Length == 2 && (!TryReadNumber(bounds[1], out maximum) || maximum < minimum))
            {
                error = $"第 {i + 1} 項範圍無效；上下限須為有限非負數，且最小值不可大於最大值。";
                return false;
            }
            options[i] = new Option { Minimum = minimum, Maximum = maximum };
        }

        int index = 0;
        if (options.Length > 1)
        {
            if (!TryRoll(out double choice, out error)) return false;
            index = (int)(choice * options.Length);
        }
        Option selected = options[index];
        float amount = selected.Minimum;
        if (selected.Maximum > selected.Minimum)
        {
            if (!TryRoll(out double fraction, out error)) return false;
            amount = (float)(selected.Minimum + ((double)selected.Maximum - selected.Minimum) * fraction);
        }
        return TryAddProgress(amount, out error);
    }

    /// <summary>清零但不觸發達標事件；允許由達標事件回呼清除餘額。</summary>
    public void ResetProgress() => CurrentProgress = 0d;

    private bool TryRoll(out double value, out string error)
    {
        value = nextRandom();
        error = null;
        if (IsFinite(value) && value >= 0d && value < 1d) return true;
        error = "隨機來源必須回傳大於等於 0 且小於 1 的有限數值，本次未累積。";
        return false;
    }

    private static bool TryReadNumber(string text, out float value)
        => float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && IsFinite(value) && value >= 0f;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
