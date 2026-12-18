using DG.Tweening.Core.Easing;
using PixelCrushers;
using PixelCrushers.DialogueSystem;
using UnityEngine.SceneManagement;
using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-900)]

// 職責：作為全局唯一的存取點 (Singleton)，持有並管理所有核心 Model 和 Manager 的生命週期。
// GameStatusService 繼承自 MonoBehaviour，必須附加到場景中的一個 GameObject 上。
public class GameStatusService : MonoBehaviour
{
    // ==========================================================
    // Singleton 設置
    // ==========================================================
    public static GameStatusService Instance { get; private set; }

    [Header("配置檔案 (Config)")]
    // 必須在 Unity Inspector 中拖曳相對應的 ScriptableObject
    [SerializeField] private HeroineStatusConfig heroineConfig; // 女主角數值配置
    [SerializeField] private TimeConfig timeConfig;             // 時間系統配置
    [SerializeField] private SkillConfig skillConfig;           // 技能樹配置
    [SerializeField] private ItemDatabase itemDatabase; // 拖曳你的 ItemDatabase SO 進來
    [SerializeField] public StatusEffectDatabase StatusEffectDatabase; // 狀態效果數據庫
    [SerializeField] private RiskDatabase riskDatabase;         // 風險代理人(家人)配置
    [SerializeField] private LocationDatabase locationDatabase; //  ScenarioManager 需要的地點資料庫
    [SerializeField] private DailyScheduleConfig dailyScheduleConfig; //
    [SerializeField] private DayTriggerConfig dayTriggerConfig; //
    [SerializeField] private StatChangePackageDatabase statChangePackageDatabase; // 數值變化套組資料庫
    [SerializeField] private QuestDatabase questDatabase; // 好寶寶任務設定；可暫留空，之後在 Editor 指定

    [Header("存檔通知（已改為事件驅動，此欄位不再使用）")]
    [SerializeField] private SaveNotification saveNotification; // 保留欄位避免序列化報錯，但不再使用

    // 存檔完成事件：SaveNotification 等 UI 元件訂閱這些事件即可
    public static event Action OnAutoSaveCompleted;
    public static event Action OnManualSaveCompleted;

    // 註：女主角數值觸發 / 映射已退役，改由 ProgressUnlockManager 統一處理
    // (門檻規則 → Rule Asset；忠實映射 → Config 的 mirrors)。

    [Header("通用數值觸發設定")]
    [SerializeField] private List<ValueTriggerContainer> valueTriggerContainers = new List<ValueTriggerContainer>();
    public ValueTriggerManager ValueTriggerManager { get; private set; }

    [Header("進度解鎖系統")]
    [UnityEngine.Serialization.FormerlySerializedAs("heroineUnlockConfigs")]
    [SerializeField] private List<ProgressUnlockConfig> progressUnlockConfigs = new List<ProgressUnlockConfig>();

    public ProgressUnlockManager ProgressUnlockManager { get; private set; }

    // ==========================================================
    // Model 實例 (數據層) - 可供外部查詢
    // ==========================================================
    public ProtagonistStatusModel Protagonist { get; private set; }
    public ProtagonistInventoryModel Inventory { get; private set; }
    public ProtagonistSkillModel Skills { get; private set; }
    public TimeSystemModel Time { get; private set; }
    public SceneActionQueueModel SceneActionQueue { get; private set; }
    public TimedNormalRareRouterModel TimedRouters { get; private set; }
    public SpineSkinStateModel SpineSkins { get; private set; }
    public ShopStatusModel ShopStatus { get; private set; }
    public PendingDeliveryModel PendingDelivery { get; private set; }
    public ProgressFlagModel ProgressFlags { get; private set; }// 進度開關模型
    public QuestModel Quests { get; private set; } // 任務進度與已發獎勵紀錄；不執行獎勵效果
    public QuestStageModel Missions { get; private set; } // 好寶寶任務單的條件與整輪發放

    // 處理多女主角：使用 Dictionary 來儲存多個 Heroine Model
    public Dictionary<string, HeroineStatusModel> Heroines { get; private set; }
        = new Dictionary<string, HeroineStatusModel>();

    // RiskAgent Model：也是用Dictionary
    public Dictionary<string, RiskAgentModel> RiskAgents { get; private set; }
        = new Dictionary<string, RiskAgentModel>();
    public ProtagonistStatusEffectModel StatusEffectModel { get; private set; }
    public CurrentScenarioModel Scenario { get; private set; } // 當前情境 Model
    public HeroineScheduleMode ActiveHeroineScheduleMode { get; private set; }
    public HeroineFlagScheduleModel HeroineFlagSchedule { get; private set; }
    public GlobalProgressModel GlobalProgress { get; private set; } // 全域進度（跨存檔）
    public VisualModeModel VisualMode { get; private set; } // 視覺 mode（Tachie body mode + 全域 BG/CG mode）

    // ==========================================================
    // 公開的 Config 存取點 (讓 Manager 讀取)
    // ==========================================================
    public ItemDatabase ItemDatabase => itemDatabase; //讓外部可以安全地存取 ItemDatabase（僅供「商店貨架」用；查道具設定請用 ItemCatalog）

    // 全域道具目錄：ID → ItemConfigData 的唯一來源（自動掃 Resources/SHOP/Item）。
    // 所有「拿 ID 查設定」都走這裡，與商店貨架 ItemDatabase 解耦。
    public ItemCatalog ItemCatalog { get; private set; }

    public HeroineStatusConfig HeroineConfig => heroineConfig;
    public LocationDatabase LocationDB => locationDatabase;
    public RiskDatabase RiskDB => riskDatabase;

    public TimeConfig TimeConfig => timeConfig;

    private static int _slotToLoad = -1; // 新增一個靜態變數，用於跨場景傳遞要加載的數據
    //private static GameSaveData _pendingSaveDataToLoad = null;//好像暫時用不到，先註解掉

    // ==========================================================
    // Manager/Service 實例 (邏輯層) - 可供外部呼叫行為
    // ==========================================================
    public TimeSystemManager TimeManager { get; private set; }
    public TimePlaybackModel TimePlayback { get; private set; }
    public ChoiceCountdownModel ChoiceCountdown { get; private set; }
    public BulletTimeModel BulletTime { get; private set; }
    public BulletTimeBridge BulletTimeControls { get; internal set; }
    public SkillSystemManager SkillManager { get; private set; }
    public ShopService ShopService { get; private set; } // ShopService 的實例
    public StatChangeService StatChangeService { get; private set; } // 數值變化套組執行核心
    public QuestRewardService QuestRewards { get; private set; } // 依資料庫順序領取固定任務獎勵
    public SaveGameManager SaveManager { get; private set; } // 存檔管理器

    private DailyScheduleProcessor _scheduleProcessor;

    private DayTriggerProcessor _dayTriggerProcessor;

    // ==========================================================
    // event - 通知外部做事
    // ==========================================================

    public event Action OnGameStatusLoaded; // 當遊戲數據被載入或重設時觸發

    void Awake()
    {

        // 確保 Singleton 唯一性
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject); // 確保場景切換時不會被銷毀

            // 系統啟動流程
            InitializeGameModels();
            SubscribeToEvents();

        }
        else
        {
            Debug.LogWarning("發現重複的 GameStatusService，已銷毀。");
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 初始化所有 Model 和 Manager 實例 (遊戲啟動時執行)。
    /// </summary>
    private void InitializeGameModels()
    {
        // --- 1. 實例化 Model (數據層) ---
        // ProtagonistStatusModel: 無參數建構函式
        Protagonist = new ProtagonistStatusModel();
        ChoiceCountdown = new ChoiceCountdownModel();

        Inventory = new ProtagonistInventoryModel();
        ProgressFlags = new ProgressFlagModel();

        // 分流倒數跨 State / FSM 共用，跟隨遊戲時間；切幕、新遊戲與讀檔清除，不存檔。
        TimedRouters = new TimedNormalRareRouterModel(
            () => UnityEngine.Time.timeAsDouble, () => UnityEngine.Random.value);
        OnGameStatusLoaded += () => TimedRouters.ClearTimers();

        Skills = new ProtagonistSkillModel();
        ShopStatus = new ShopStatusModel();
        PendingDelivery = new PendingDeliveryModel();
        StatusEffectModel = new ProtagonistStatusEffectModel();
        VisualMode = new VisualModeModel(); // 視覺 mode（無依賴）
        SpineSkins = new SpineSkinStateModel();

        // TimeSystemModel: 注入 TimeConfig
        Time = new TimeSystemModel(timeConfig);
        // Quest 讀取遊戲日以判斷每日限制；成功判定與消耗由遊戲層處理。
        Quests = new QuestModel(questDatabase,
            () => Time.DayIndex,
            message => Debug.LogWarning(message));
        if (Quests.ConfigurationError != null)
            Debug.LogWarning($"[GameStatusService] Quest 設定無效：{Quests.ConfigurationError}");
        TimePlayback = new TimePlaybackModel(Time, timeConfig);
        OnGameStatusLoaded += TimePlayback.Cancel;
        BulletTime = new BulletTimeModel(Time, timeConfig, TimePlayback);
        OnGameStatusLoaded += BulletTime.Cancel;

        // 場景動作佇列：跨轉場暫存「時間推進 / 強制移動 / Flag 變更」，
        // 由下個場景 SceneReadyCoordinator 的 Task_ExecuteSceneActionQueue 消費
        SceneActionQueue = new SceneActionQueueModel(Time, timeConfig, ProgressFlags);

        // 佇列為一次性轉場資料，不存檔；新遊戲 / 讀檔完成時清空殘留命令並重置暫停狀態
        OnGameStatusLoaded += () => SceneActionQueue.ResetForNewSession();

        // 呼叫獨立方法來初始化女主角
        InitializeHeroineModels();
        Missions = new QuestStageModel(Quests, Protagonist, GetHeroine);
        if (Missions.ConfigurationError != null)
            Debug.LogWarning($"[GameStatusService] Mission 設定無效：{Missions.ConfigurationError}");
        else if (Quests.ConfigurationError == null && questDatabase != null && questDatabase.StageRequirements?.Count > 0 && GetHeroine(Missions.HeroineID) == null)
            Debug.LogWarning($"[GameStatusService] Mission 找不到女主角：{Missions.HeroineID}");
        // 也呼叫獨立方法來初始化家人
        InitializeRiskAgentModels();

        Scenario = new CurrentScenarioModel(); // 實例化情境 Model
        ActiveHeroineScheduleMode = heroineConfig != null ? heroineConfig.ScheduleMode : HeroineScheduleMode.Legacy;
        if (ActiveHeroineScheduleMode == HeroineScheduleMode.FlagRules)
            HeroineFlagSchedule = new HeroineFlagScheduleModel(ProgressFlags, Scenario, Heroines.Keys,
                heroineConfig.FlagSchedules, message => Debug.LogWarning(message));

        // --- 實例化 Manager/Service (邏輯層) ---
        // TimeSystemManager: 注入 Time Model 和 Time Config
        TimeManager = new TimeSystemManager(Time, timeConfig);
        // SkillSystemManager: 注入 Protagonist Model, Skill Model 和 Skill Config
        SkillManager = new SkillSystemManager(Protagonist, Skills, skillConfig, ProgressFlags, Time);
        // 全域道具目錄：自動掃 Resources/SHOP/Item，作為 ID → ItemConfigData 唯一來源。
        // 需在依賴它的 Service 之前建立。
        ItemCatalog = new ItemCatalog();
        // 實例化 ShopService，將所有它需要的依賴項從上面已經創建好的實例中傳入
        ShopService = new ShopService(Protagonist, Inventory, ShopStatus, PendingDelivery,
            ItemCatalog, ProgressFlags, () => Time.DayIndex);
        // 數值變化套組服務（套用時透過 Instance 取 Protagonist / Heroines）
        StatChangeService = new StatChangeService(statChangePackageDatabase);
        QuestRewards = new QuestRewardService(Quests, Protagonist,
            id => Heroines.TryGetValue(id, out var heroine) ? heroine : null,
            ProgressFlags, message => Debug.LogWarning(message));

        // --- 執行依賴注入與事件訂閱 ---
        // NHK 版 ProtagonistStatusModel 不再使用 Attack / Defense / RecalculateTotalStats。

        // SaveManager 依賴 this (GameStatusService)，所以最後實例化
        SaveManager = new SaveGameManager(this);

        // 全域進度：實例化 Model 並從獨立檔案載入
        GlobalProgress = new GlobalProgressModel();
        var globalData = SaveManager.LoadGlobalProgress();
        GlobalProgress.LoadFromSaveData(globalData);
        Debug.Log("GlobalProgress initialized from file.");

        // 啟動通用數值觸發系統
        ValueTriggerManager = new ValueTriggerManager(ProgressFlags, valueTriggerContainers);

        // 訂閱讀檔事件，刷新所有規則
        OnGameStatusLoaded += () => ValueTriggerManager.RefreshAll();

        // 啟動進度解鎖系統
        RebuildProgressUnlockManager();
        OnGameStatusLoaded += () =>
        {
            RebuildProgressUnlockManager();     // 讀檔後 Heroines 被重建，重新訂閱
            ProgressUnlockManager.RefreshAllRules();
        };

        // NHK 版不使用主角 SuspicionGateManager。

        // 建立 DailyScheduleProcessor，讓它自動監聽時間事件並執行排程
        if (dailyScheduleConfig != null)
        {
            _scheduleProcessor = new DailyScheduleProcessor(

                Time,               // 用來讀取目前是哪個 Phase、哪個 Slot、是否假日
                ProgressFlags,      // 用來讀 EnableFlag、寫 TargetFlag / TargetValue
                dailyScheduleConfig // 你在 Inspector 拖入的規則設定檔
            );
        }
        else
        {
            Debug.LogWarning("[GameStatusService] dailyScheduleConfig 未指定，排程系統不會啟動。");
        }
        if (dayTriggerConfig != null)
            _dayTriggerProcessor = new DayTriggerProcessor(Time, ProgressFlags, dayTriggerConfig);

        // 套用 Flag / Value 預設值。
        // 這樣即使「直接 Play 進場景」(未走開新遊戲 / 讀檔流程) 也能看到預設旗標生效。
        // 正式流程 (StartNewGame / LoadGame) 會先清空 ProgressFlags 再重套，故此處不會殘留或衝突。
        ApplyAllDefaults();

        // 直接 Play 進場景時也做一次初始刷新，讓 mirror / 規則一開場就正確。
        // (正式流程 StartNewGame / LoadGame 之後仍會再經 OnGameStatusLoaded 刷新一次，idempotent)
        ProgressUnlockManager.RefreshAllRules();

        HeroineFlagSchedule?.InitializeNewGame();
        Debug.Log("GameStatusService: All core systems initialized.");

    }

    /// <summary>
    /// 訂閱核心事件：時間流逝。
    /// </summary>
    private void SubscribeToEvents()
    {
        // 1. 訂閱 TimeManager 的事件 (即有邏輯)
        TimeManager.OnDayPassed += HandleDayPassed;

        // 按每格消耗前的 Phase 結算，批次跨階段也不會漏扣或誤扣。
        Time.OnTimeSlotConsumed += (consumedPhaseIndex) =>
        {
            Protagonist.ApplyHardnessSlotDecay();
            foreach (var heroine in Heroines.Values)
                heroine.ApplyAwakeSlotDecay(consumedPhaseIndex);
        };

        // 2. 訂閱 Time Model 的細節變化，用於自動清理 Flag
        // 當時間推進(消耗 Slot)時，清理 "UntilNextSlot" 類型的 Flag
        Time.OnTimeSlotAdvanced += (slotsAdvanced) =>
        {

            ProgressFlags.ClearSlotFlags();

            _scheduleProcessor?.NotifySlotAdvanced();
            _dayTriggerProcessor?.NotifySlotAdvanced();

            // ── 網購到貨檢查：P0 S1 ──
            if (Time.CurrentPhaseIndex == 0 && Time.CurrentSlotInPhase == 1)
            {
                PendingDelivery.ProcessDeliveries(Time.DayIndex, ShopService);
            }
        };

        // 當進入下一個大階段(Phase)時，清理 Flag 並觸發數值映射
        Time.OnPhaseChanged += () =>
        {
            ProgressFlags.ClearPhaseFlags();
            // 舊不良依賴與壓力結算已退役。
            _scheduleProcessor?.NotifyPhaseChanged();
            _dayTriggerProcessor?.NotifyPhaseChanged();
            ValueTriggerManager.OnValueChanged("Phase", Time.CurrentPhaseIndex);

        };
        TimeManager.OnDayPassed += () =>
        {
            if (_suppressDaySettlement) return;

            ValueTriggerManager.OnValueChanged("Phase", Time.CurrentPhaseIndex);
            // 換日：每位女主角獨立重設 Awake 並結算性欲、興奮與高潮。
            foreach (var heroine in Heroines.Values)
            {
                heroine.ApplyAwakeDailyReset();
                heroine.ApplyLibidoDecay();
                heroine.ApplyExcitementDailyReset();
                heroine.ApplyOrgasmDailyReset();
                heroine.AdvanceCycleDay(); // 推進排卵週期計數器
            }
        };

        // ★ 初始化時觸發一次，確保遊戲開始時 Phase Flag 狀態正確
        ValueTriggerManager.OnValueChanged("Phase", Time.CurrentPhaseIndex, isRefresh: true);

        // 3. 訂閱 SceneController 的場景切換完成事件
        SceneController.OnSceneChanged += HandleSceneChanged;
        SceneController.OnBeforeSceneChange += HandleChoiceCountdownSceneLeaving;
    }

    // ==========================================================
    // 遊戲流程控制
    // ==========================================================

    /// <summary>
    /// 處理新遊戲開始時的流程。
    /// </summary>
    public void StartNewGame()
    {
        ChoiceCountdown.Reset();
        HeroineFlagSchedule?.BeginRestore();
        // ★★★ 重置 Dialogue System 的變數和狀態 ★★★
        SaveSystem.ResetGameState(); // 清除所有槽位的記憶
        DialogueManager.ResetDatabase(DatabaseResetOptions.KeepAllLoaded); // 重置當前的對話資料庫

        // 重置所有 Model 的數值
        // 重設時間會發出初始跨日通知；先停用舊規則，等所有資料就緒後統一重建刷新。
        ProgressUnlockManager?.UnsubscribeAll();
        Protagonist.NewGame(notify: false);
        Skills.NewGame();
        Inventory.NewGame();
        ShopStatus.NewGame();
        PendingDelivery.NewGame();
        Quests.NewGame();

        // Time.NewGame() → LoadInitialState() 會發一次 OnDayPassed 當「初始刷新」，
        // 但開新遊戲不是換日，不應執行每日結算（依賴+5、房間髒亂+1、女主角衰減等），
        // 故在此期間抑制結算，只讓一般訂閱者收到刷新。
        _suppressDaySettlement = true;
        Time.NewGame();
        _suppressDaySettlement = false;
        StatusEffectModel.NewGame();
        ProgressFlags.NewGame();
        ApplyAllDefaults();

        //新遊戲時刷新通用觸發規則
        ValueTriggerManager.OnValueChanged("Phase", Time.CurrentPhaseIndex, isRefresh: true);

        InitializeHeroineModels();// 呼叫獨立方法來初始化女主角

        RebuildProgressUnlockManager(); // Heroines 已重建，重新訂閱解鎖規則

        InitializeRiskAgentModels();// 也呼叫獨立方法來重置家人

        Scenario.NewGame();// 重設情境 Model
        HeroineFlagSchedule?.InitializeNewGame();

        VisualMode.NewGame();// 視覺 mode 回歸預設
        SpineSkins.NewGame(); // 清除外觀選擇，接收器回到各自預設

        NotifyGameStatusLoaded();//通知所有系統，數據已重置完畢

        Debug.Log("GameStatusService: New Game Started.");
    }

    // ==========================================================
    // 自動存檔
    // ==========================================================

    /// <summary>
    /// 自動存檔：將當前遊戲狀態存入槽位 0，並顯示通知。
    /// 用法：GameStatusService.Instance.AutoSave();
    /// </summary>
    public void AutoSave()
    {
        Debug.Log("<color=yellow>[AutoSave] 執行自動存檔到槽位 0...</color>");
        SaveManager.SaveGame(SaveGameManager.AUTOSAVE_SLOT_INDEX);

        // 發送事件，讓 SaveNotification 等 UI 自行響應
        OnAutoSaveCompleted?.Invoke();
    }

    // ==========================================================
    // 讀取最近存檔（Game Over 用）
    // ==========================================================

    /// <summary>
    /// 讀取最近一次的存檔（不分手動或自動）。
    /// 用法：GameStatusService.Instance.LoadLatestSave();
    /// 適合綁定在 Game Over 畫面的「從上一次存檔繼續」按鈕上。
    /// </summary>
    public bool LoadLatestSave()
    {
        int latestSlot = SaveManager.FindLatestSaveSlot();

        if (latestSlot == -1)
        {
            Debug.LogWarning("[LoadLatestSave] 找不到任何存檔！");
            return false;
        }

        Debug.Log($"<color=cyan>[LoadLatestSave] 找到最近存檔：槽位 {latestSlot}，正在讀取...</color>");
        SaveManager.LoadGame(latestSlot);
        return true;
    }

    /// <summary>
    /// 立刻將全域進度寫入磁碟。
    /// 建議在每次 UnlockFlag / SetValue 後呼叫，確保即使玩家沒存檔也不會遺失。
    /// </summary>
    public void SaveGlobalProgress()
    {
        SaveManager.SaveGlobalProgress(GlobalProgress);
    }

    /// <summary>
    /// 解鎖全域旗標並立刻寫入磁碟。
    /// 用法範例：GameStatusService.Instance.UnlockGlobalFlag("GALLERY_CG_ENDING_A");
    /// </summary>
    public void UnlockGlobalFlag(string flag)
    {
        GlobalProgress.UnlockFlag(flag);
        SaveGlobalProgress();
    }

    /// <summary>
    /// 設定全域數值並立刻寫入磁碟。
    /// 用法範例：GameStatusService.Instance.SetGlobalValue("ClearCount", 1);
    /// </summary>
    public void SetGlobalValue(string key, int value)
    {
        GlobalProgress.SetValue(key, value);
        SaveGlobalProgress();
    }

    /// <summary>
    /// 累加全域數值並立刻寫入磁碟。
    /// 用法範例：GameStatusService.Instance.AddGlobalValue("ClearCount", 1);
    /// </summary>
    public void AddGlobalValue(string key, int amount)
    {
        GlobalProgress.AddValue(key, amount);
        SaveGlobalProgress();
    }

    /// 公共接口：用於觸發 OnGameStatusLoaded 事件 (由 Service 內部呼叫)。
    public void NotifyGameStatusLoaded()
    {
        // 先清除暫時選擇，再讓 UI 依完整存檔狀態刷新。
        ChoiceCountdown.Reset();
        // 載入完成的訂閱者應先看到 Flag 對應的正式行程，而非存檔中的臨時演出位置。
        HeroineFlagSchedule?.CompleteRestore(notify: false);
        OnGameStatusLoaded?.Invoke();
        if (HeroineFlagSchedule != null)
        {
            // 進度映射可能再調整 Flag；整批處理完後才統一刷新畫面。
            HeroineFlagSchedule.FlushPending(notify: false);
            Scenario.NotifyScenarioRecalculated();
        }
    }

    public void ApplyDataAfterSceneLoad()
    {
        // 【v4 改動】讀檔流程已改走 SceneController 正規管線
        // (SaveGameManager.LoadGame → ChangeScene → onFullyReady → ApplyLoadedDataAfterSceneReady)
        // 
        // 此方法保留僅為向下相容(若 Unity Inspector 的 Save System 事件還有綁定此方法)。
        // 實際讀檔邏輯已全部移至 SaveGameManager.ApplyLoadedDataAfterSceneReady。

        if (_slotToLoad != -1)
        {
            Debug.LogWarning($"[GameStatusService] ApplyDataAfterSceneLoad 被呼叫,但讀檔流程已改走 SceneController 管線,此處不執行任何動作。Slot: {_slotToLoad}");
            _slotToLoad = -1;
        }
    }

    // 我們需要一個新的公共方法來啟動整個流程
    public void SetSlotIndex(int slotIndex)
    {
        _slotToLoad = slotIndex;
    }

    // ==========================================================
    // 協調邏輯：處理隔天重置 (NextDay)
    // ==========================================================

    /// <summary>
    /// StartNewGame 期間為 true：Time.NewGame() 的初始刷新會發 OnDayPassed，
    /// 但那不是真正的換日，每日結算（HandleDayPassed、女主角每日衰減）須跳過。
    /// </summary>
    private bool _suppressDaySettlement;

    /// <summary>
    /// 當時間系統通知新的一天開始時，協調所有 Model 執行重置。
    /// </summary>
    // 在 GameStatusService.cs 內
    private void HandleDayPassed()
    {
        if (_suppressDaySettlement) return;

        Debug.Log($"GameStatusService: Starting NextDay Reset for Day {Time.DayIndex}.");

        foreach (var heroine in Heroines.Values)
            heroine.SetNotFollowMood(false);

        // 1. 清除昨日標記，並啟用隔日預約。
        ProgressFlags.HandleDayPassed();

        // 2. 正式主角跨日結算（體力、射精次數、射精感與房間髒亂）
        Protagonist.NextDay();

        // 3. 從全域道具目錄重置所有商店的每日限購
        ShopStatus.ResetDailyLimits(ItemCatalog);

        // 4. 狀態效果每日處理
        StatusEffectModel.HandleDayPassed(Protagonist);

        _dayTriggerProcessor?.NotifyDayPassed();

        Debug.Log("GameStatusService: All systems NextDay reset complete.");
        // 在這裡觸發 UI/Scene 事件，例如：Fade Out/In，或 UIManager.Instance.ShowDayStartUI()
    }

    // ==========================================================
    // 協調邏輯：處理場景切換 (Scene Change)
    // ==========================================================

    /// <summary>
    /// 當場景切換完成時 (舊場景已卸載，新場景剛載入)，執行清理工作。
    /// </summary>
    private void HandleSceneChanged()
    {
        ChoiceCountdown.Reset();
        Debug.Log("GameStatusService: Handling Scene Changed. Clearing temporary flags...");

        // 正規轉場完成載入後、ReadyHandlers 執行前清除共用倒數。
        TimedRouters.ClearTimers();

        // 通知 ProgressFlags 清除所有標記為 "Temporary" 的 Flag
        // (前提是你的 ProgressFlagModel 已經照著上一步驟加了 OnSceneChanged 方法)
        ProgressFlags.OnSceneChanged();

        // 場景動作佇列：過期保險（撐過一次完整轉場仍未被消費的命令會被丟棄並警告）
        SceneActionQueue.HandleSceneChanged();
    }

    private void Update()
    {
        ChoiceCountdown?.Tick(UnityEngine.Time.unscaledDeltaTime);
        TimePlayback?.Tick(UnityEngine.Time.unscaledDeltaTime);
    }

    private void HandleChoiceCountdownSceneLeaving() => ChoiceCountdown?.Reset(true);

    private void OnDisable()
    {
        TimePlayback?.Cancel();
        ChoiceCountdown?.Reset();
    }

    private void LateUpdate() => HeroineFlagSchedule?.FlushPending();

    private void OnDestroy()
    {
        HeroineFlagSchedule?.Dispose();
        TimePlayback?.Cancel();
        SceneController.OnSceneChanged -= HandleSceneChanged;
        SceneController.OnBeforeSceneChange -= HandleChoiceCountdownSceneLeaving;

        // 解除解鎖系統的事件訂閱
        ProgressUnlockManager?.UnsubscribeAll();
        //_scheduleProcessor?.Dispose();
    }

    // ==========================================================
    // 負責初始化/重置所有女主角的方法
    // ==========================================================

    /// <summary>以 ID 查找正式女主角；僅有一位時允許省略 ID，多角色時必須指定。</summary>
    public HeroineStatusModel GetHeroine(string heroineID)
    {
        if (Heroines == null) return null;
        if (!string.IsNullOrWhiteSpace(heroineID))
            return Heroines.TryGetValue(heroineID, out var heroine) ? heroine : null;
        if (Heroines.Count == 1)
            foreach (var onlyHeroine in Heroines.Values) return onlyHeroine;
        return null;
    }

    private void InitializeHeroineModels()
    {
        // 清空現有的字典，為重置做準備
        Heroines.Clear();

        // 遍歷 HeroineStatusConfig 中定義的所有角色
        foreach (var stat in heroineConfig.HeroineStats)
        {
            if (string.IsNullOrEmpty(stat.ID))
            {
                Debug.LogWarning("HeroineStatusConfig 中發現一個沒有 ID 的角色，已跳過。");
                continue;
            }

            // 為列表中的每一個角色，創建一個對應的 Model 實例
            Heroines[stat.ID] = new HeroineStatusModel(stat, heroineConfig);
            Debug.Log($"已成功創建/重置女主角: {stat.Name} (ID: {stat.ID})");
        }
    }
    // ==========================================================
    // 負責初始化/重置所有家人的方法
    // ==========================================================
    private void InitializeRiskAgentModels()
    {
        RiskAgents.Clear();

        // 檢查 Config 是否已在 Inspector 中指派
        if (riskDatabase == null)
        {
            Debug.LogError("RiskDatabase config is not assigned in GameStatusService! 請在 Inspector 中拖曳 .asset 檔案。");
            return;
        }

        // 遍歷 RiskDatabase 中定義的所有家人
        foreach (var agentData in riskDatabase.allAgents)
        {
            if (string.IsNullOrEmpty(agentData.agentID))
            {
                Debug.LogWarning("RiskDatabase 中發現一個沒有 agentID 的角色，已跳過。");
                continue;
            }

            // 為列表中的每一個家人，創建一個對應的 Model 實例
            RiskAgents[agentData.agentID] = new RiskAgentModel(agentData.agentID);
            Debug.Log($"已成功創建/重置風險代理人: {agentData.agentName} (ID: {agentData.agentID})");
        }
    }

    // ==========================================================
    // ProgressUnlockManager
    // ==========================================================
    private void RebuildProgressUnlockManager()
    {
        // 解除舊的事件訂閱，避免記憶體洩漏或重複觸發
        ProgressUnlockManager?.UnsubscribeAll();

        // 重新建立，對新的 Heroines 實例、主角與時間訂閱。
        ProgressUnlockManager = new ProgressUnlockManager(ProgressFlags, Heroines, Protagonist, Time, progressUnlockConfigs);
    }
    // ==========================================================
    // 開啟初始flag、value設定
    // ==========================================================
    private void ApplyAllDefaults()
    {
        var allDefs = Resources.LoadAll<ProgressBaseDefinition>("Progress");

        foreach (var def in allDefs)
        {
            if (def is ProgressFlagDefinition flagDef)
            {
                if (flagDef.DefaultValue)
                    ProgressFlags.AddPersistentFlag(flagDef.FlagID);
            }
            else if (def is ProgressValueDefinition valDef)
            {
                if (valDef.DefaultValue != 0)
                    ProgressFlags.SetValue(valDef.FlagID, valDef.DefaultValue);
            }
        }
    }
}
