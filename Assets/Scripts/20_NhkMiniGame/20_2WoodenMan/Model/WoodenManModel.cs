using System;
using System.Collections.Generic;

/// <summary>木頭人的本局規則；透過注入的存取方法使用正式角色 Awake，不另外保存遊戲數值。</summary>
public sealed class WoodenManModel
{
    public enum PlayState { Inactive, Safe, Warning, Looking, Full }

    /// <summary>啟動時建立的階段快照；機率範圍為 0～1。</summary>
    public sealed class Stage
    {
        public readonly string Name;
        public readonly float Threshold;
        public readonly float NormalIncreaseChance;
        public readonly float NormalIncrease;
        public readonly float WarningChance;
        public readonly float LookingChance;

        public Stage(string name, float threshold, float normalIncreaseChance,
            float normalIncrease, float warningChance, float lookingChance)
        {
            Name = name;
            Threshold = threshold;
            NormalIncreaseChance = normalIncreaseChance;
            NormalIncrease = normalIncrease;
            WarningChance = warningChance;
            LookingChance = lookingChance;
        }
    }

    private readonly Stage[] stages;
    private readonly Func<double> nextRandom;
    private readonly Func<float> readAwareness;
    private readonly Action<float> addAwareness;
    private readonly float lookingIncrease;
    private readonly double warningSeconds;
    private readonly double idleSeconds;
    private readonly double lookingGraceSeconds;
    private readonly double lookingPulseInterval;
    private double nextLookingPulseAt;
    private double pausedPulseRemaining;
    private readonly int forcedLookingCountdown;
    private double lookingGraceExpiresAt;
    private double pausedLookingGraceRemaining;
    // 啟動時擷取設定；預告結束與注視解除共用此冷卻長度。
    private readonly double warningCooldownSeconds;
    private double expiresAt;
    private double pausedRemaining;
    private double warningCooldownExpiresAt;
    private double pausedWarningCooldownRemaining;
    private float pendingLookingChance;
    private bool processing;
    private bool starting;
    private bool writingValue;
    // 僅記錄已觀察／通知的數值與狀態，用於事件去重；實際數值一律讀取角色。
    private float observedAwareness;
    private int notifiedStage = -1;
    private PlayState notifiedState = PlayState.Inactive;

    public float MaxAwareness { get; }
    public float Awareness => readAwareness();
    public float AwarenessRatio => Awareness / MaxAwareness;
    public int StageIndex { get; private set; } = -1;
    public string StageName => StageIndex < 0 ? string.Empty : stages[StageIndex].Name;
    public PlayState State { get; private set; } = PlayState.Inactive;
    public bool IsPaused { get; private set; }
    public bool IsIdle { get; private set; } = true;
    /// <summary>只控制預告結束時能否進入注視；不暫停判定，也不解除已開始的注視。</summary>
    public bool CanTriggerLooking { get; set; } = true;
    /// <summary>可再未命中的次數；0 表示下次預告結束必定注視，仍受注視權限限制。</summary>
    public int ForcedLookingRemaining { get; private set; }
    public bool IsRunning => !IsPaused
        && (State == PlayState.Safe || State == PlayState.Warning || State == PlayState.Looking);
    public int Revision { get; private set; }

    public event Action<float> OnAwarenessChanged;
    public event Action<int> OnStageEntered;
    public event Action<PlayState> OnStateEntered;

    public WoodenManModel(float maxAwareness, float lookingIncrease, float warningSeconds,
        float idleSeconds, IReadOnlyList<Stage> definitions, Func<float> readAwareness,
        Action<float> addAwareness, Func<double> nextRandom = null, float warningCooldownSeconds = 1f,
        float lookingGraceSeconds = 0.5f, int forcedLookingCountdown = 10, float lookingPulseInterval = 0.5f)
    {
        ValidateSettings(maxAwareness, lookingIncrease, warningSeconds, idleSeconds, definitions,
            warningCooldownSeconds, lookingGraceSeconds, forcedLookingCountdown, lookingPulseInterval);
        this.readAwareness = readAwareness ?? throw new ArgumentNullException(nameof(readAwareness));
        this.addAwareness = addAwareness ?? throw new ArgumentNullException(nameof(addAwareness));
        MaxAwareness = maxAwareness;
        this.lookingIncrease = lookingIncrease;
        this.warningSeconds = warningSeconds;
        this.idleSeconds = idleSeconds;
        this.lookingGraceSeconds = lookingGraceSeconds;
        this.lookingPulseInterval = lookingPulseInterval;
        this.forcedLookingCountdown = forcedLookingCountdown;
        ForcedLookingRemaining = forcedLookingCountdown;
        this.warningCooldownSeconds = warningCooldownSeconds;
        stages = new Stage[definitions.Count];
        for (int i = 0; i < stages.Length; i++) stages[i] = definitions[i];
        var random = new Random();
        this.nextRandom = nextRandom ?? (() => random.NextDouble());
    }

    public static void ValidateSettings(float maxAwareness, float lookingIncrease,
        float warningSeconds, float idleSeconds, IReadOnlyList<Stage> definitions, float warningCooldownSeconds = 1f,
        float lookingGraceSeconds = 0.5f, int forcedLookingCountdown = 10, float lookingPulseInterval = 0.5f)
    {
        RequirePositive(maxAwareness, "警覺上限");
        RequirePositive(lookingIncrease, "注視時警覺增加量");
        RequirePositive(warningSeconds, "預告時間");
        RequirePositive(idleSeconds, "停手解除時間");
        RequirePositive(lookingPulseInterval, "注視脈衝間隔");
        if (forcedLookingCountdown < 0)
            throw new ArgumentException("強制注視倒數必須是非負整數；0 表示每次預告結束都必定注視（仍受注視權限限制）。");
        if (!IsFinite(lookingGraceSeconds) || lookingGraceSeconds < 0f)
            throw new ArgumentException("注視時寬限時間必須是有限的非負數，0 表示立即開始計算脈衝間隔。");
        if (!IsFinite(warningCooldownSeconds) || warningCooldownSeconds < 0f)
            throw new ArgumentException("預告冷卻時間必須是有限的非負數；0 表示不保留結束後的冷卻。");
        if (definitions == null || definitions.Count == 0)
            throw new ArgumentException("至少需要一個警覺階段。");
        float previous = -1f;
        for (int i = 0; i < definitions.Count; i++)
        {
            Stage stage = definitions[i];
            if (stage == null) throw new ArgumentException($"第 {i + 1} 階段不可為空。");
            if (string.IsNullOrWhiteSpace(stage.Name))
                throw new ArgumentException($"第 {i + 1} 階段需要名稱。");
            if (!IsFinite(stage.Threshold) || stage.Threshold < 0f || stage.Threshold >= maxAwareness
                || stage.Threshold <= previous || (i == 0 && stage.Threshold != 0f))
                throw new ArgumentException("階段門檻必須從 0 開始，依序提高、不可重複，且小於警覺上限。");
            if (!IsFinite(stage.NormalIncrease) || stage.NormalIncrease < 0f)
                throw new ArgumentException($"第 {i + 1} 階段的平常警覺增加量必須是有限的非負數。");
            RequireChance(stage.NormalIncreaseChance, i, "平常增加警覺機率");
            RequireChance(stage.WarningChance, i, "觸發預告機率");
            RequireChance(stage.LookingChance, i, "真正回頭機率");
            previous = stage.Threshold;
        }
    }

    /// <summary>開始判定，或接續暫停前的狀態與倒數；不修改角色 Awake。</summary>
    public void Start(double now)
    {
        // 重複開始不重置遊玩；滿值後需由場景降低 Awake，才可再次開始。
        if (starting || IsRunning || !IsFinite(now)) return;
        if (State == PlayState.Full && Awareness >= MaxAwareness) return;
        starting = true;
        bool wasProcessing = processing;
        processing = true;
        try
        {
            if (IsPaused)
            {
                IsPaused = false;
                expiresAt = State == PlayState.Warning || State == PlayState.Looking
                    ? now + pausedRemaining : 0d;
                pausedRemaining = 0d;
                lookingGraceExpiresAt = State == PlayState.Looking ? now + pausedLookingGraceRemaining : 0d;
                pausedLookingGraceRemaining = 0d;
                nextLookingPulseAt = State == PlayState.Looking ? now + pausedPulseRemaining : 0d;
                pausedPulseRemaining = 0d;
                warningCooldownExpiresAt = now + pausedWarningCooldownRemaining;
                pausedWarningCooldownRemaining = 0d;
                bool valueChanged = Awareness != observedAwareness;
                BumpRevision();
                ObserveAwareness();
                // 接續時不重播已派送的安全、預告或注視事件。
                Publish(valueChanged);
                return;
            }

            State = PlayState.Safe;
            ForcedLookingRemaining = forcedLookingCountdown;
            IsIdle = true;
            ClearLookingTimers();
            expiresAt = 0d;
            pausedRemaining = 0d;
            warningCooldownExpiresAt = now;
            pausedWarningCooldownRemaining = 0d;
            pendingLookingChance = 0f;
            notifiedStage = -1;
            notifiedState = PlayState.Inactive;
            BumpRevision();
            ObserveAwareness();
            Publish(true);
        }
        finally { processing = wasProcessing; starting = false; }
    }

    /// <summary>凍結操作判定與倒數，保留目前狀態；不修改角色 Awake。</summary>
    public void Pause(double now)
    {
        if (!IsRunning || !IsFinite(now)) return;
        pausedRemaining = State == PlayState.Warning || State == PlayState.Looking
            ? Math.Max(0d, expiresAt - now) : 0d;
        pausedWarningCooldownRemaining = Math.Max(0d, warningCooldownExpiresAt - now);
        pausedLookingGraceRemaining = GetLookingGraceRemaining(now);
        pausedPulseRemaining = State == PlayState.Looking ? Math.Max(0d, nextLookingPulseAt - now) : 0d;
        IsPaused = true;
        BumpRevision();
    }

    /// <summary>結束本輪判定，不補發安全演出，也不修改角色 Awake。</summary>
    public void Stop()
    {
        State = PlayState.Inactive;
        ForcedLookingRemaining = forcedLookingCountdown;
        IsIdle = true;
        ClearLookingTimers();
        IsPaused = false;
        expiresAt = 0d;
        pausedRemaining = 0d;
        warningCooldownExpiresAt = 0d;
        pausedWarningCooldownRemaining = 0d;
        pendingLookingChance = 0f;
        StageIndex = -1;
        notifiedStage = -1;
        notifiedState = PlayState.Inactive;
        BumpRevision();
    }

    /// <summary>外部修改 Awake 時同步階段與滿值；暫停中延至開始時判定，降低數值不解除滿值停止。</summary>
    public void SynchronizeAwareness()
    {
        if (writingValue || IsPaused || State == PlayState.Inactive || Awareness == observedAwareness) return;
        bool wasProcessing = processing;
        processing = true;
        try
        {
            ObserveAwareness();
            BumpRevision();
            Publish(true);
        }
        finally { processing = wasProcessing; }
    }

    /// <summary>解除時間到期優先於同時到達的脈衝。脈衝本身不延長注視。</summary>
    public void Tick(double now)
    {
        if (processing || !IsRunning || !IsFinite(now)) return;
        int revision = Revision;
        SynchronizeAwareness();
        if (Revision != revision) return;
        processing = true;
        try
        {
            if (!Advance(now) || State != PlayState.Looking || now < nextLookingPulseAt) return;
            if (IsIdle)
            {
                SkipIdlePulses(now);
                return;
            }

            // 沿用原本的節拍。先排下一次，讓事件內的暫停能保留正確的剩餘時間。
            while (nextLookingPulseAt <= now && !IsIdle)
            {
                double due = nextLookingPulseAt;
                nextLookingPulseAt += lookingPulseInterval;
                if (nextLookingPulseAt <= due) break;
                float before = Awareness;
                revision = Revision;
                Increase(lookingIncrease);
                if (Revision != revision) return;
                BumpRevision();
                revision = Revision;
                Publish(Awareness != before);
                if (Revision != revision || State != PlayState.Looking) return;
            }
        }
        finally { processing = false; }
    }

    /// <summary>立即停手，保留目前狀態、解除期限與脈衝節拍。可由預告或注視事件呼叫。</summary>
    public void NotifyIdle()
    {
        if (IsRunning) IsIdle = true;
    }

    private void SkipIdlePulses(double now)
    {
        if (nextLookingPulseAt > now) return;
        double count = Math.Floor((now - nextLookingPulseAt) / lookingPulseInterval) + 1d;
        nextLookingPulseAt += count * lookingPulseInterval;
    }

    public void NotifyAction(double now)
    {
        if (processing || !IsRunning || !IsFinite(now)) return;
        // 角色的跨階回呼可能先於 Awake 事件呼叫本方法；先同步，取消這次舊狀態操作。
        int entryRevision = Revision;
        SynchronizeAwareness();
        if (Revision != entryRevision) return;
        processing = true;
        try
        {
            // 邊界先結束已到期的狀態，避免 Update 順序改變操作的判定結果。
            if (!Advance(now) || !IsRunning) return;
            if (State == PlayState.Looking)
            {
                // 即使在寬限內也記錄動作。重新操作前先略過停手期間已到期的節拍。
                if (IsIdle) SkipIdlePulses(now);
                IsIdle = false;
                expiresAt = now + idleSeconds;
                return;
            }
            IsIdle = false;
            Stage stage = stages[StageIndex];
            PlayState beforeState = State;
            float beforeAwareness = Awareness;
            int revision = Revision;

            if (Roll(stage.NormalIncreaseChance)) Increase(stage.NormalIncrease);
            if (Revision != revision) return;
            // 預告中不重抽、不延長。冷卻中仍可增加 Awake，但不抽選新預告。
            if (State != PlayState.Full && beforeState == PlayState.Safe
                && now >= warningCooldownExpiresAt && Roll(stage.WarningChance))
            {
                State = PlayState.Warning;
                pendingLookingChance = stage.LookingChance;
                expiresAt = now + warningSeconds;
            }

            BumpRevision();
            Publish(Awareness != beforeAwareness);
        }
        finally { processing = false; }
    }

    public double GetWarningRemaining(double now) => Remaining(PlayState.Warning, now);
    public double GetIdleRemaining(double now) => Remaining(PlayState.Looking, now);

    /// <summary>是否已可判定 Awake。寬限內仍記錄操作與停手狀態。</summary>
    public bool CanAcceptAction(double now)
        => IsRunning && IsFinite(now) && GetLookingGraceRemaining(now) <= 0d;

    public double GetLookingGraceRemaining(double now)
        => State == PlayState.Looking && IsFinite(now)
            ? (IsPaused ? pausedLookingGraceRemaining : Math.Max(0d, lookingGraceExpiresAt - now)) : 0d;

    private void ClearLookingTimers()
    {
        lookingGraceExpiresAt = 0d;
        pausedLookingGraceRemaining = 0d;
        nextLookingPulseAt = 0d;
        pausedPulseRemaining = 0d;
    }

    private double Remaining(PlayState state, double now)
        => State == state && IsFinite(now)
            ? (IsPaused ? pausedRemaining : Math.Max(0d, expiresAt - now)) : 0d;

    private bool Advance(double now)
    {
        if ((State != PlayState.Warning && State != PlayState.Looking) || now < expiresAt) return true;
        bool enterLooking = false;
        if (State == PlayState.Warning)
        {
            // 先檢查剩餘次數再抽選：本次未命中扣到 0，必定注視要等下次預告結束。
            bool selectedLooking = ForcedLookingRemaining <= 0 || Roll(pendingLookingChance);
            // 關閉權限時不消耗次數或必定注視機會，且不能繞過場景的注視開關。
            if (CanTriggerLooking)
            {
                enterLooking = selectedLooking;
                ForcedLookingRemaining = selectedLooking
                    ? forcedLookingCountdown : Math.Max(0, ForcedLookingRemaining - 1);
            }
        }
        if (enterLooking)
        {
            State = PlayState.Looking;
            // 從實際派送回頭事件的時間起算，確保演出有完整的檢查時間。
            expiresAt = now + idleSeconds;
            // 先建立寬限再派送注視事件；停手倒數仍從注視開始，不因寬限延後。
            lookingGraceExpiresAt = now + lookingGraceSeconds;
            nextLookingPulseAt = lookingGraceExpiresAt + lookingPulseInterval;
        }
        else
        {
            if (State == PlayState.Looking) IsIdle = true;
            State = PlayState.Safe;
            ClearLookingTimers();
            expiresAt = 0d;
        }
        pendingLookingChance = 0f;
        // 從實際結束預告／注視的時間起算，先設定再通知演出，避免回呼繞過冷卻。
        warningCooldownExpiresAt = now + warningCooldownSeconds;
        BumpRevision();
        int revision = Revision;
        Publish(false);
        return Revision == revision;
    }

    private void Increase(float amount)
    {
        int revision = Revision;
        WriteValue(addAwareness, amount);
        if (Revision == revision) ObserveAwareness();
    }

    private void WriteValue(Action<float> write, float value)
    {
        bool wasWriting = writingValue;
        writingValue = true;
        try { write(value); }
        finally { writingValue = wasWriting; }
    }

    private void ObserveAwareness()
    {
        observedAwareness = Awareness;
        StageIndex = ResolveStage();
        if (!IsRunning || Awareness < MaxAwareness) return;
        State = PlayState.Full;
        IsIdle = true;
        ClearLookingTimers();
        expiresAt = 0d;
        warningCooldownExpiresAt = 0d;
        pausedWarningCooldownRemaining = 0d;
        pendingLookingChance = 0f;
    }

    private int ResolveStage()
    {
        for (int i = stages.Length - 1; i >= 0; i--)
            if (Awareness >= stages[i].Threshold) return i;
        return 0;
    }

    private bool Roll(float chance) => chance >= 1f || (chance > 0f && nextRandom() < chance);
    private void BumpRevision() { Revision = unchecked(Revision + 1); }

    private void Publish(bool valueChanged)
    {
        // 資料已整批套用。事件中若停用或恢復，取消舊流程剩下的通知。
        int revision = Revision;
        if (valueChanged) OnAwarenessChanged?.Invoke(Awareness);
        if (Revision != revision) return;
        if (notifiedStage != StageIndex)
        {
            notifiedStage = StageIndex;
            OnStageEntered?.Invoke(StageIndex);
        }
        if (Revision != revision) return;
        if (notifiedState != State)
        {
            notifiedState = State;
            OnStateEntered?.Invoke(State);
        }
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static void RequirePositive(float value, string label)
    {
        if (!IsFinite(value) || value <= 0f) throw new ArgumentException(label + "必須是有限的正數。");
    }
    private static void RequireChance(float chance, int index, string label)
    {
        if (!IsFinite(chance) || chance < 0f || chance > 1f)
            throw new ArgumentException($"第 {index + 1} 階段的{label}必須介於 0～1。");
    }
}
