using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>木頭人的場景接線入口。啟動、操作與演出由場景安排，規則交給純 C# Model。</summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Mini Game/Wooden Man Behaviour")]
public sealed class WoodenManBehaviour : MonoBehaviour
{
    public enum StageMode { Manual, AwakeDefaults }

    [Serializable]
    public sealed class FloatEvent : UnityEvent<float> { }

    [Serializable]
    public sealed class StageSettings
    {
        [Tooltip("僅供辨識，例如放鬆、起疑。")]
        public string stageName = "放鬆";
        [Min(0f)] public float threshold;
        [Range(0f, 1f)] public float normalIncreaseChance = 0.2f;
        [Min(0f)] public float normalIncrease = 1f;
        [Range(0f, 1f)] public float warningChance = 0.05f;
        [Range(0f, 1f)] public float lookingChance = 0.3f;
        [Tooltip("新一輪開始或跨入此階段時通知；暫停後接續不重播相同階段。")]
        public UnityEvent onEntered = new UnityEvent();

        public WoodenManModel.Stage ToDefinition(string name, float lowerBound)
            => new WoodenManModel.Stage(name, lowerBound, normalIncreaseChance,
                normalIncrease, warningChance, lookingChance);
    }

    /// <summary>固定六個欄位，不允許增減、重新排序；與手動清單分開保存。</summary>
    [Serializable]
    public sealed class AwakeStageSettings
    {
        public StageSettings deepSleep = new StageSettings();
        public StageSettings soundSleep = new StageSettings();
        public StageSettings sleep = new StageSettings();
        public StageSettings halfAwake = new StageSettings();
        public StageSettings dazed = new StageSettings();
        public StageSettings wake = new StageSettings();

        public StageSettings[] ToArray()
            => new[] { deepSleep, soundSleep, sleep, halfAwake, dazed, wake };
    }

    [Tooltip("同時作為正式角色 ID 與本元件的 Sequencer 定位 ID；區分大小寫，同時啟用的元件不可重複。")]
    [SerializeField] private string heroineID = "sister";
    [SerializeField] private StageMode stageMode = StageMode.Manual;
    [SerializeField] private AwakeStageSettings awakeStages = new AwakeStageSettings();
    [Tooltip("預設開啟。關閉後仍接受操作、增加 Awake、觸發預告與滿值事件；但預告結束時即使抽中回頭，也會返回安全並進入冷卻。\n" +
        "可在遊玩中切換，依預告結束當下的設定判定。已開始的注視不會強制解除；此開關不等於 Pause。")]
    [SerializeField] private bool canTriggerLooking = true;
    [Tooltip("注視期間每次脈衝到達時，若尚未停手，角色 Awake 增加此數值。")]
    [SerializeField, Min(0.01f)] private float lookingIncrease = 10f;
    [SerializeField, Min(0.01f)] private float warningSeconds = 0.8f;
    [Tooltip("從進入注視或最近一次 NotifyAction 起算。到期後自動停手並解除注視。NotifyIdle 可提前停手，保留原本的解除時間。")]
    [SerializeField, Min(0.01f)] private float idleSeconds = 4f;
    [Tooltip("進入注視後先等待此秒數，再開始計算第一個脈衝間隔。寬限內仍記錄操作與停手，操作會重設解除倒數，但不增加 Awake。")]
    [SerializeField, Min(0f)] private float lookingGraceSeconds = 0.5f;
    [Tooltip("寬限結束後每隔此秒數判定一次。停手時略過該次，恢復操作不重排節拍。脈衝不延長注視，Pause 與 Time.timeScale 會影響倒數。")]
    [SerializeField, Min(0.01f)] private float lookingPulseInterval = 0.5f;
    [Tooltip("預告結束時（不論是否進入注視）開始冷卻；注視解除時重新起算。\n" +
        "冷卻期間不觸發新預告，但操作仍照常判定 Awake 增加與滿值。\n" +
        "倒數跟隨 Time.timeScale，Pause 時保留剩餘時間。0 表示取消結束後的冷卻，預告期間仍不重複觸發。")]
    [SerializeField, Min(0f)] private float warningCooldownSeconds = 1f;
    [Tooltip("以次數計算，不是秒數。每次預告結束且允許注視時，沒抽中就扣 1；扣到 0 後的下一次抽選必定注視。\n" +
        "例如設定 10：連續 10 次沒抽中，第 11 次必定注視。每次實際進入注視後重設，0 表示每次都必定注視。\n" +
        "關閉注視權限時不扣減或重設；暫停與接續保留次數，新一輪重設。")]
    [SerializeField, Min(0)] private int forcedLookingCountdown = 10;
    [SerializeField] private List<StageSettings> stages = new List<StageSettings>
    {
        new StageSettings(),
        new StageSettings { stageName = "起疑", threshold = 30f, normalIncreaseChance = 0.3f,
            normalIncrease = 2f, warningChance = 0.1f, lookingChance = 0.5f },
        new StageSettings { stageName = "高度警覺", threshold = 70f, normalIncreaseChance = 0.4f,
            normalIncrease = 3f, warningChance = 0.2f, lookingChance = 0.8f }
    };

    [Tooltip("新一輪開始或解除檢查時通知；暫停後接續不重播。在此接笑嘻嘻與關閉警告。")]
    [SerializeField] private UnityEvent onSafe = new UnityEvent();
    [Tooltip("預告開始時通知；在此接可能回頭的表情。")]
    [SerializeField] private UnityEvent onWarningStarted = new UnityEvent();
    [Tooltip("真正回頭時通知；在此接回頭演出與立即顯示警告。")]
    [SerializeField] private UnityEvent onLookingStarted = new UnityEvent();
    [Tooltip("角色 Awake 滿值後通知一次，停止判定與倒數。由場景降低 Awake 後呼叫 StartGame，才會重新開始。")]
    [SerializeField] private UnityEvent onAwarenessFull = new UnityEvent();
    [Tooltip("新一輪開始與遊玩中的 Awake 改變時通知；暫停期間的變更延至接續時通知，傳入正式 Awake。")]
    [SerializeField] private FloatEvent onAwarenessChanged = new FloatEvent();
    [Tooltip("與警覺值變更事件同步，傳入 0～1 比例；可接 Slider.value 或 Image.fillAmount。")]
    [SerializeField] private FloatEvent onAwarenessRatioChanged = new FloatEvent();

    private WoodenManModel model;
    private UnityEvent[] stageEvents;
    private bool starting;
    private GameStatusService service;
    private HeroineStatusModel heroine;
    private Action<float> awakeListener;

    public string ID => heroineID;
    public string HeroineID => ID;
    public float MaxAwareness => HeroineStatusModel.AwakeMax;
    public bool IsRunning => model != null && model.IsRunning;
    public bool IsAcceptingAction => isActiveAndEnabled && !starting && Time.timeScale > 0f
        && model != null && model.CanAcceptAction(Time.timeAsDouble);
    public bool IsPaused => model != null && model.IsPaused;
    public bool IsIdle => model?.IsIdle ?? true;
    public bool CanTriggerLooking => canTriggerLooking;
    public WoodenManModel.PlayState CurrentState => model?.State ?? WoodenManModel.PlayState.Inactive;
    public float Awareness => heroine?.Awake ?? 0f;
    public int CurrentStageIndex => model?.StageIndex ?? -1;
    public string CurrentStageName => model?.StageName ?? string.Empty;
    public double WarningRemaining => model?.GetWarningRemaining(Time.timeAsDouble) ?? 0d;
    public double IdleRemaining => model?.GetIdleRemaining(Time.timeAsDouble) ?? 0d;
    public double LookingGraceRemaining => model?.GetLookingGraceRemaining(Time.timeAsDouble) ?? 0d;
    public int ForcedLookingRemaining => model?.ForcedLookingRemaining ?? forcedLookingCountdown;

    /// <summary>在已載入場景尋找唯一啟用中的元件；每次查找目前 ID，避免換角或轉場後使用舊參照。</summary>
    public static bool TryFindByID(string id, out WoodenManBehaviour target, out string error)
    {
        target = null;
        error = null;
        if (string.IsNullOrWhiteSpace(id) || id != id.Trim())
        {
            error = "角色／Behaviour ID 不可空白或含前後空格。";
            return false;
        }

        var candidates = UnityEngine.Object.FindObjectsByType<WoodenManBehaviour>(
            FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var candidate in candidates)
        {
            if (candidate == null || !candidate.isActiveAndEnabled) continue;
            var scene = candidate.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || !string.Equals(candidate.ID, id, StringComparison.Ordinal)) continue;
            if (target != null)
            {
                error = $"ID '{id}' 對應多個啟用中的 WoodenManBehaviour（{target.name}、{candidate.name}），本次不執行。";
                target = null;
                return false;
            }
            target = candidate;
        }
        if (target != null) return true;
        error = $"找不到 ID '{id}' 的 WoodenManBehaviour，請確認 ID 大小寫、場景已載入且物件與元件皆已啟用。";
        return false;
    }

    private void OnEnable() => RefreshBinding();
    private void Update()
    {
        RefreshBinding();
        if (model != null) model.CanTriggerLooking = canTriggerLooking;
        if (Time.timeScale > 0f) model?.Tick(Time.timeAsDouble);
    }
    private void OnDisable() => ReleaseBinding();
    private void OnDestroy() => ReleaseBinding();

    /// <summary>開始新一輪或接續暫停；不修改 Awake。避免命名為 Unity 自動呼叫的 Start。</summary>
    public void StartGame()
    {
        if (!isActiveAndEnabled || starting) return;
        RefreshBinding();
        if (heroine == null)
        {
            Debug.LogWarning($"[WoodenManBehaviour] 找不到女主角：{heroineID}，未啟動木頭人。", this);
            return;
        }
        starting = true;
        try
        {
            if (model != null)
            {
                model.CanTriggerLooking = canTriggerLooking;
                if (model.IsRunning || model.IsPaused)
                {
                    model.Start(Time.timeAsDouble);
                    return;
                }
                if (model.State == WoodenManModel.PlayState.Full && heroine.Awake >= MaxAwareness) return;
            }

            // 新一輪才擷取設定；暫停後接續保留原本狀態、機率與剩餘倒數。
            WoodenManModel.Stage[] definitions = BuildDefinitions();
            HeroineStatusModel source = heroine;
            var next = new WoodenManModel(MaxAwareness, lookingIncrease, warningSeconds, idleSeconds, definitions,
                () => source.Awake, source.AddAwake, warningCooldownSeconds: warningCooldownSeconds,
                lookingGraceSeconds: lookingGraceSeconds, forcedLookingCountdown: forcedLookingCountdown,
                lookingPulseInterval: lookingPulseInterval);
            next.CanTriggerLooking = canTriggerLooking;

            StageSettings[] selected = GetStageSettings();
            var nextEvents = new UnityEvent[selected.Length];
            for (int i = 0; i < selected.Length; i++) nextEvents[i] = selected[i].onEntered;
            DetachModel();
            stageEvents = nextEvents;
            model = next;
            model.OnAwarenessChanged += HandleAwarenessChanged;
            model.OnStageEntered += HandleStageEntered;
            model.OnStateEntered += HandleStateEntered;
            model.Start(Time.timeAsDouble);
        }
        catch (ArgumentException exception)
        {
            Debug.LogError("[WoodenManBehaviour] 無法啟動：" + exception.Message, this);
        }
        finally { starting = false; }
    }

    /// <summary>凍結本局判定與倒數，保留狀態；接續請呼叫 StartGame，不修改 Awake。</summary>
    public void Pause()
    {
        if (!isActiveAndEnabled) return;
        RefreshBinding();
        model?.Pause(Time.timeAsDouble);
    }

    /// <summary>清除本局判定與倒數，不修改 Awake，也不補發安全演出。</summary>
    public void Stop() => DetachModel();

    /// <summary>供 UnityEvent／C# 即時切換注視觸發權限；不修改 Awake、倒數或目前狀態。</summary>
    public void SetCanTriggerLooking(bool allowed)
    {
        canTriggerLooking = allowed;
        if (model != null) model.CanTriggerLooking = allowed;
    }

    /// <summary>通知一次操作。注視中只恢復操作並重設解除倒數，Awake 由固定脈衝增加。</summary>
    public void NotifyAction()
    {
        if (!isActiveAndEnabled || starting || Time.timeScale <= 0f) return;
        RefreshBinding();
        if (model != null) model.CanTriggerLooking = canTriggerLooking;
        model?.NotifyAction(Time.timeAsDouble);
    }

    /// <summary>供 UnityEvent 立即標記停手，保留預告、注視與原定的解除時間。</summary>
    public void NotifyIdle()
    {
        if (!isActiveAndEnabled || Time.timeScale <= 0f) return;
        RefreshBinding();
        model?.NotifyIdle();
    }

    /// <summary>同時變更角色與 Behaviour ID，並停止本局；不修改新舊角色 Awake，需由場景重新啟動。</summary>
    public void SetHeroineID(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id != id.Trim())
        {
            Debug.LogWarning("[WoodenManBehaviour] 角色／Behaviour ID 不可空白或含前後空格。", this);
            return;
        }
        heroineID = id;
        if (isActiveAndEnabled) RefreshBinding();
    }

    /// <summary>供 Inspector 顯示設定錯誤，不建立執行期 Model。</summary>
    public string GetConfigurationError()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(heroineID) || heroineID != heroineID.Trim())
                return "角色／Behaviour ID 不可空白或含前後空格。";
            WoodenManModel.ValidateSettings(MaxAwareness, lookingIncrease, warningSeconds, idleSeconds,
                BuildDefinitions(), warningCooldownSeconds, lookingGraceSeconds, forcedLookingCountdown,
                lookingPulseInterval);
            return null;
        }
        catch (ArgumentException exception) { return exception.Message; }
    }

    private WoodenManModel.Stage[] BuildDefinitions()
    {
        StageSettings[] selected = GetStageSettings();
        var definitions = new WoodenManModel.Stage[selected.Length];
        for (int i = 0; i < selected.Length; i++)
        {
            StageSettings settings = selected[i];
            if (settings == null) throw new ArgumentException($"第 {i + 1} 階段不可為空。");
            definitions[i] = stageMode == StageMode.Manual
                ? settings.ToDefinition(settings.stageName, settings.threshold)
                : settings.ToDefinition(((HeroineSleepState)i).ToString(), GetAwakeStageThreshold((HeroineSleepState)i));
        }
        return definitions;
    }

    private StageSettings[] GetStageSettings()
    {
        if (stageMode == StageMode.Manual && stages != null) return stages.ToArray();
        if (stageMode == StageMode.AwakeDefaults && awakeStages != null) return awakeStages.ToArray();
        throw new ArgumentException("階段模式或設定清單無效。");
    }

    public static float GetAwakeStageThreshold(HeroineSleepState state)
    {
        switch (state)
        {
            case HeroineSleepState.DeepSleep: return HeroineStatusModel.AwakeMin;
            case HeroineSleepState.SoundSleep: return HeroineStatusModel.SleepStateSoundSleepMin;
            case HeroineSleepState.Sleep: return HeroineStatusModel.SleepStateSleepMin;
            case HeroineSleepState.HalfAwake: return HeroineStatusModel.SleepStateHalfAwakeMin;
            case HeroineSleepState.Dazed: return HeroineStatusModel.SleepStateDazedMin;
            case HeroineSleepState.Wake: return HeroineStatusModel.SleepStateWakeMin;
            default: throw new ArgumentOutOfRangeException(nameof(state));
        }
    }

    private void RefreshBinding()
    {
        var nextService = GameStatusService.Instance;
        if (service != nextService)
        {
            DetachModel();
            if (service != null) service.OnGameStatusLoaded -= HandleGameStatusLoaded;
            service = nextService;
            if (service != null) service.OnGameStatusLoaded += HandleGameStatusLoaded;
        }
        HeroineStatusModel next = null;
        if (service != null && service.Heroines != null && !string.IsNullOrEmpty(heroineID))
            service.Heroines.TryGetValue(heroineID, out next);
        if (ReferenceEquals(heroine, next)) return;
        DetachModel();
        if (heroine != null) heroine.OnAwakeChanged -= awakeListener;
        heroine = next;
        awakeListener = null;
        if (heroine == null) return;
        HeroineStatusModel source = heroine;
        awakeListener = unused =>
        {
            if (!isActiveAndEnabled) return;
            RefreshBinding();
            // 其他 Awake 回呼可能換角或改值；忽略舊來源，直接重讀正式數值。
            if (ReferenceEquals(heroine, source)) model?.SynchronizeAwareness();
        };
        heroine.OnAwakeChanged += awakeListener;
    }

    private void HandleGameStatusLoaded()
    {
        // 正式 Awake 已由存檔還原；本局倒數不延續，也不將舊數值寫回角色。
        DetachModel();
        RefreshBinding();
    }

    private void ReleaseBinding()
    {
        DetachModel();
        if (heroine != null) heroine.OnAwakeChanged -= awakeListener;
        if (service != null) service.OnGameStatusLoaded -= HandleGameStatusLoaded;
        awakeListener = null;
        heroine = null;
        service = null;
    }

    private void DetachModel()
    {
        if (model == null) return;
        model.Stop();
        model.OnAwarenessChanged -= HandleAwarenessChanged;
        model.OnStageEntered -= HandleStageEntered;
        model.OnStateEntered -= HandleStateEntered;
        model = null;
        stageEvents = null;
    }

    private void HandleAwarenessChanged(float value)
    {
        WoodenManModel source = model;
        int revision = source.Revision;
        InvokeSafely(() => onAwarenessChanged?.Invoke(value));
        if (!isActiveAndEnabled || source != model || revision != source.Revision) return;
        InvokeSafely(() => onAwarenessRatioChanged?.Invoke(source.AwarenessRatio));
    }

    private void HandleStageEntered(int index)
    {
        if (stageEvents != null && index >= 0 && index < stageEvents.Length)
            InvokeSafely(() => stageEvents[index]?.Invoke());
    }

    private void HandleStateEntered(WoodenManModel.PlayState state)
    {
        switch (state)
        {
            case WoodenManModel.PlayState.Safe: InvokeSafely(() => onSafe?.Invoke()); break;
            case WoodenManModel.PlayState.Warning: InvokeSafely(() => onWarningStarted?.Invoke()); break;
            case WoodenManModel.PlayState.Looking: InvokeSafely(() => onLookingStarted?.Invoke()); break;
            case WoodenManModel.PlayState.Full: InvokeSafely(() => onAwarenessFull?.Invoke()); break;
        }
    }

    private void InvokeSafely(Action callback)
    {
        try { callback(); }
        catch (Exception exception) { Debug.LogException(exception, this); }
    }
}
