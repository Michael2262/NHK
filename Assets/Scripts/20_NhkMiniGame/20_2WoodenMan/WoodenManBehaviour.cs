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
        [Tooltip("跨入此階段或啟動／恢復到此階段時通知；建議接輔助圖示或音效。")]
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
    [SerializeField, Min(0.01f)] private float lookingIncrease = 10f;
    [SerializeField, Min(0.01f)] private float warningSeconds = 0.8f;
    [SerializeField, Min(0.01f)] private float idleSeconds = 4f;
    [SerializeField] private List<StageSettings> stages = new List<StageSettings>
    {
        new StageSettings(),
        new StageSettings { stageName = "起疑", threshold = 30f, normalIncreaseChance = 0.3f,
            normalIncrease = 2f, warningChance = 0.1f, lookingChance = 0.5f },
        new StageSettings { stageName = "高度警覺", threshold = 70f, normalIncreaseChance = 0.4f,
            normalIncrease = 3f, warningChance = 0.2f, lookingChance = 0.8f }
    };

    [Tooltip("啟動／恢復或解除檢查時通知；在此接笑嘻嘻與關閉警告。")]
    [SerializeField] private UnityEvent onSafe = new UnityEvent();
    [Tooltip("預告開始時通知；在此接可能回頭的表情。")]
    [SerializeField] private UnityEvent onWarningStarted = new UnityEvent();
    [Tooltip("真正回頭時通知；在此接回頭演出與立即顯示警告。")]
    [SerializeField] private UnityEvent onLookingStarted = new UnityEvent();
    [Tooltip("角色 Awake 滿值後通知一次，停止判定與倒數。外部降低 Awake 不會自動恢復，需呼叫 StartOrResume。")]
    [SerializeField] private UnityEvent onAwarenessFull = new UnityEvent();
    [Tooltip("本局啟動後，角色 Awake 改變及啟動／恢復時通知，傳入正式 Awake。")]
    [SerializeField] private FloatEvent onAwarenessChanged = new FloatEvent();
    [Tooltip("數值改變及啟動／恢復時通知，傳入 0～1 比例；可接 Slider.value 或 Image.fillAmount。")]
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
    public WoodenManModel.PlayState CurrentState => model?.State ?? WoodenManModel.PlayState.Inactive;
    public float Awareness => heroine?.Awake ?? 0f;
    public int CurrentStageIndex => model?.StageIndex ?? -1;
    public string CurrentStageName => model?.StageName ?? string.Empty;
    public double WarningRemaining => model?.GetWarningRemaining(Time.timeAsDouble) ?? 0d;
    public double IdleRemaining => model?.GetIdleRemaining(Time.timeAsDouble) ?? 0d;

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
        if (Time.timeScale > 0f) model?.Tick(Time.timeAsDouble);
    }
    private void OnDisable() => ReleaseBinding();
    private void OnDestroy() => ReleaseBinding();

    /// <summary>設定正式角色 Awake 後開始／恢復；每次啟動重新擷取 Inspector 設定。</summary>
    public void StartOrResume(float awareness)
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
            WoodenManModel.Stage[] definitions = BuildDefinitions();
            HeroineStatusModel source = heroine;
            var next = new WoodenManModel(MaxAwareness, lookingIncrease, warningSeconds, idleSeconds, definitions,
                () => source.Awake, source.SetAwake, source.AddAwake);
            if (float.IsNaN(awareness) || float.IsInfinity(awareness)
                || awareness < HeroineStatusModel.AwakeMin || awareness >= MaxAwareness)
                throw new ArgumentException("啟動警覺值必須介於 0（含）與警覺上限（不含）之間。");

            StageSettings[] selected = GetStageSettings();
            var nextEvents = new UnityEvent[selected.Length];
            for (int i = 0; i < selected.Length; i++) nextEvents[i] = selected[i].onEntered;
            DetachModel();
            stageEvents = nextEvents;
            model = next;
            model.OnAwarenessChanged += HandleAwarenessChanged;
            model.OnStageEntered += HandleStageEntered;
            model.OnStateEntered += HandleStateEntered;
            model.StartOrResume(awareness);
        }
        catch (ArgumentException exception)
        {
            Debug.LogError("[WoodenManBehaviour] 無法啟動：" + exception.Message, this);
        }
        finally { starting = false; }
    }

    /// <summary>由按鈕或場景計時器通知一次；停手只需停止呼叫，元件仍需保持啟用。</summary>
    public void NotifyAction()
    {
        if (!isActiveAndEnabled || starting || Time.timeScale <= 0f) return;
        RefreshBinding();
        model?.NotifyAction(Time.timeAsDouble);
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
            WoodenManModel.ValidateSettings(MaxAwareness, lookingIncrease, warningSeconds, idleSeconds, BuildDefinitions());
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
