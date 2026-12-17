using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 監聽女主角、主角與遊戲天數的變化，依照設定表內的規則
/// 對 ProgressFlagModel 做對應的開關 / 附值操作。
///
/// 使用方式：在 GameStatusService 中傳入一個 List&lt;ProgressUnlockConfig&gt;，
///          Manager 會把所有 Config 內的 Rule 攤平並依條件來源建立索引。
///
/// 設計原則：
/// - Config 直接保存各列條件與動作
/// - Rule 上的 heroineID 與 conditions 才是真正的權威
/// - 同一份 Config 重複掛載時，Manager 只讀取一次
/// - 一個 Rule 可以混合女主角、主角與天數條件，任一來源變化都會觸發重評
/// </summary>
public class ProgressUnlockManager
{
    private readonly ProgressFlagModel _progress;
    private readonly Dictionary<string, HeroineStatusModel> _heroines;
    private readonly ProtagonistStatusModel _protagonist;
    private readonly TimeSystemModel _time;

    // 以 heroineID 為 key，value 是含該女主角條件的所有 Rule (去重後)
    private readonly Dictionary<string, List<ProgressUnlockRule>> _rulesByHeroine
        = new Dictionary<string, List<ProgressUnlockRule>>();

    // 含主角條件的所有 Rule (去重後)
    private readonly List<ProgressUnlockRule> _protagonistRules
        = new List<ProgressUnlockRule>();
    private readonly List<ProgressUnlockRule> _timeRules
        = new List<ProgressUnlockRule>();

    // 數值映射 (Sync)：女主角依 heroineID 分組，主角與時間分別儲存。
    private readonly Dictionary<string, List<StatMirror>> _mirrorsByHeroine
        = new Dictionary<string, List<StatMirror>>();
    private readonly List<StatMirror> _protagonistMirrors
        = new List<StatMirror>();

    private readonly List<StatMirror> _timeMirrors
        = new List<StatMirror>();

    // 紀錄每條 Rule「目前是否已套用」(以表內資料實例為 key，不依賴列名稱或排序)
    private readonly Dictionary<ProgressUnlockRule, bool> _ruleApplied
        = new Dictionary<ProgressUnlockRule, bool>();

    // 每位女主角共用一個 handler，掛在 Libido / Trust / HCount / Affinity / Mood。
    private readonly Dictionary<string, Action<int>> _heroineHandlers
        = new Dictionary<string, Action<int>>();

    // Awake 使用浮點數事件，另存 handler 以便解除訂閱。
    private readonly Dictionary<string, Action<float>> _heroineAwakeHandlers
        = new Dictionary<string, Action<float>>();

    // 主角整數數值共用的 handler
    private Action<int> _protagonistHandler;

    // RefreshAllRules (讀檔 / 新遊戲) 期間不發公告，避免載入時整批已達成規則同時彈 Alert
    private bool _suppressAlerts = false;

    public ProgressUnlockManager(
        ProgressFlagModel progress,
        Dictionary<string, HeroineStatusModel> heroines,
        ProtagonistStatusModel protagonist,
        TimeSystemModel time,
        List<ProgressUnlockConfig> configs)
    {
        _progress = progress;
        _heroines = heroines;
        _protagonist = protagonist;
        _time = time;

        if (configs == null || configs.Count == 0)
        {
            Debug.LogWarning("[ProgressUnlockManager] 未傳入任何 ProgressUnlockConfig，解鎖規則不會啟動。");
            return;
        }

        // 攤平所有 Rule，依條件來源建立索引
        // 使用 HashSet 避免同一份 Config 重複掛載時重複執行
        var seenConfigs = new HashSet<ProgressUnlockConfig>();

        foreach (var cfg in configs)
        {
            if (cfg == null || !seenConfigs.Add(cfg)) continue;

            CollectMirrors(cfg);

            if (cfg.entries == null) continue;
            foreach (var rule in cfg.entries)
            {
                if (rule == null) continue;

                if (rule.conditions == null || rule.conditions.Count == 0)
                {
                    Debug.LogWarning(
                        $"[ProgressUnlockManager] Rule '{rule.name}' 沒有設定任何條件，已跳過。"
                    );
                    continue;
                }

                bool indexed = false;

                if (rule.HasHeroineCondition)
                {
                    if (string.IsNullOrEmpty(rule.heroineID))
                    {
                        Debug.LogWarning(
                            $"[ProgressUnlockManager] Rule '{rule.name}' 含女主角條件但未設定 heroineID，已跳過。"
                        );
                        continue;
                    }

                    if (!_rulesByHeroine.TryGetValue(rule.heroineID, out var list))
                    {
                        list = new List<ProgressUnlockRule>();
                        _rulesByHeroine[rule.heroineID] = list;
                    }
                    list.Add(rule);
                    indexed = true;
                }

                if (rule.HasProtagonistCondition)
                {
                    _protagonistRules.Add(rule);
                    indexed = true;
                }

                if (rule.HasTimeCondition)
                {
                    _timeRules.Add(rule);
                    indexed = true;
                }

                if (indexed)
                    _ruleApplied[rule] = false;
            }
        }

        SubscribeAll();
    }

    /// <summary>
    /// 收集一個 Config 內的數值映射，依來源 (女主角 / 主角 / 時間) 分流索引。
    /// </summary>
    private void CollectMirrors(ProgressUnlockConfig cfg)
    {
        if (cfg.mirrors == null) return;

        foreach (var mirror in cfg.mirrors)
        {
            if (mirror == null) continue;

            if (mirror.target == null)
            {
                Debug.LogWarning(
                    $"[ProgressUnlockManager] Config '{cfg.name}' 有一筆映射未設定 target，已跳過。"
                );
                continue;
            }

            if (mirror.IsHeroineStat)
            {
                if (string.IsNullOrEmpty(mirror.heroineID))
                {
                    Debug.LogWarning(
                        $"[ProgressUnlockManager] Config '{cfg.name}' 的映射 '{mirror.ToSummary()}' " +
                        "是女主角數值卻未填 heroineID，已跳過。"
                    );
                    continue;
                }

                if (!_mirrorsByHeroine.TryGetValue(mirror.heroineID, out var list))
                {
                    list = new List<StatMirror>();
                    _mirrorsByHeroine[mirror.heroineID] = list;
                }
                list.Add(mirror);
            }
            else if (ProgressUnlockUtility.IsProtagonistStat(mirror.stat))
            {
                _protagonistMirrors.Add(mirror);
            }
            else if (ProgressUnlockUtility.IsTimeStat(mirror.stat))
            {
                _timeMirrors.Add(mirror);
            }
        }
    }

    // ==========================================================
    // 訂閱數值變化事件
    // ==========================================================
    private void SubscribeAll()
    {
        // ── 女主角：Libido / Trust / HCount / Affinity / Mood / Awake ──
        foreach (var kv in _heroines)
        {
            string id = kv.Key;
            HeroineStatusModel model = kv.Value;

            // 沒有任何 Rule 或映射對應此女主角的話，不用訂閱
            if (!_rulesByHeroine.ContainsKey(id) && !_mirrorsByHeroine.ContainsKey(id)) continue;

            Action<int> handler = (_) =>
            {
                EvaluateRulesForHeroine(id);
                ApplyMirrorsForHeroine(id);
            };

            model.OnLibidoChanged += handler;
            model.OnTrustChanged += handler;
            model.OnHCountChanged += handler;
            model.OnAffinityChanged += handler;
            model.OnMoodChanged += handler;

            _heroineHandlers[id] = handler;

            Action<float> awakeHandler = (_) =>
            {
                EvaluateRulesForHeroine(id);
                ApplyMirrorsForHeroine(id);
            };
            model.OnAwakeChanged += awakeHandler;
            _heroineAwakeHandlers[id] = awakeHandler;
        }

        // ── 主角：RoomMessLevel / Semen ──
        if ((_protagonistRules.Count > 0 || _protagonistMirrors.Count > 0) && _protagonist != null)
        {
            _protagonistHandler = (_) =>
            {
                EvaluateProtagonistRules();
                ApplyProtagonistMirrors();
            };

            _protagonist.OnRoomMessLevelChanged += _protagonistHandler;
            _protagonist.OnSemenChanged += _protagonistHandler;
        }

        if (_time != null && (_timeRules.Count > 0 || _timeMirrors.Count > 0))
            _time.OnDayPassed += HandleDayPassed;
    }

    private void HandleDayPassed()
    {
        ApplyTimeMirrors();
        foreach (var rule in _timeRules)
            EvaluateRule(rule);
    }

    /// <summary>
    /// 解除所有訂閱 (在重建 Heroines 或遊戲結束時呼叫)
    /// </summary>
    public void UnsubscribeAll()
    {
        foreach (var kv in _heroines)
        {
            if (!_heroineHandlers.TryGetValue(kv.Key, out var handler)) continue;

            kv.Value.OnLibidoChanged -= handler;
            kv.Value.OnTrustChanged -= handler;
            kv.Value.OnHCountChanged -= handler;
            kv.Value.OnAffinityChanged -= handler;
            kv.Value.OnMoodChanged -= handler;

            if (_heroineAwakeHandlers.TryGetValue(kv.Key, out var awakeHandler))
                kv.Value.OnAwakeChanged -= awakeHandler;
        }
        _heroineHandlers.Clear();
        _heroineAwakeHandlers.Clear();

        if (_protagonistHandler != null && _protagonist != null)
        {
            _protagonist.OnRoomMessLevelChanged -= _protagonistHandler;
            _protagonist.OnSemenChanged -= _protagonistHandler;
        }
        _protagonistHandler = null;

        if (_time != null)
            _time.OnDayPassed -= HandleDayPassed;
    }

    // ==========================================================
    // 讀檔 / 新遊戲時呼叫：刷新所有規則狀態
    // ==========================================================

    /// <summary>
    /// 檢查所有規則的當前達成狀態，並套用對應動作。
    /// 通常在遊戲載入完成、女主角字典重建後呼叫。
    /// </summary>
    public void RefreshAllRules()
    {
        var keys = new List<ProgressUnlockRule>(_ruleApplied.Keys);
        foreach (var k in keys) _ruleApplied[k] = false;

        _suppressAlerts = true;
        try
        {
            foreach (var rule in keys)
                EvaluateRule(rule);
        }
        finally
        {
            _suppressAlerts = false;
        }

        // 數值映射也一併做一次初始同步
        RefreshAllMirrors();
    }

    /// <summary>
    /// 重新把所有映射的來源數值忠實寫入對應的 Progress Value。
    /// </summary>
    private void RefreshAllMirrors()
    {
        foreach (var id in _mirrorsByHeroine.Keys)
            ApplyMirrorsForHeroine(id);

        ApplyProtagonistMirrors();
        ApplyTimeMirrors();
    }

    // ==========================================================
    // 核心：評估規則
    // ==========================================================

    private void EvaluateRulesForHeroine(string heroineID)
    {
        if (!_rulesByHeroine.TryGetValue(heroineID, out var list)) return;

        foreach (var rule in list)
            EvaluateRule(rule);
    }

    private void EvaluateProtagonistRules()
    {
        foreach (var rule in _protagonistRules)
            EvaluateRule(rule);
    }

    // ==========================================================
    // 數值映射 (Sync)：把來源數值忠實寫入 Progress Value
    // ==========================================================

    private void ApplyMirrorsForHeroine(string heroineID)
    {
        if (!_mirrorsByHeroine.TryGetValue(heroineID, out var list)) return;

        // 女主角數值映射一定要拿得到該女主角實例
        _heroines.TryGetValue(heroineID, out var heroine);

        foreach (var mirror in list)
            ApplyMirror(mirror, heroine);
    }

    private void ApplyProtagonistMirrors()
    {
        foreach (var mirror in _protagonistMirrors)
            ApplyMirror(mirror, null);
    }

    private void ApplyMirror(StatMirror mirror, HeroineStatusModel heroine)
    {
        if (mirror == null || mirror.target == null) return;

        if (ProgressUnlockUtility.TryGetStatValue(mirror.stat, heroine, _protagonist, out int value, _time))
            _progress.SetValue(mirror.target.FlagID, value);
    }

    private void ApplyTimeMirrors()
    {
        foreach (var mirror in _timeMirrors)
            ApplyMirror(mirror, null);
    }

    private void EvaluateRule(ProgressUnlockRule rule)
    {
        if (rule == null) return;

        // OnlyCondition 類型只用於 UI 阻擋，不執行任何 Progress 動作
        if (rule.action == ProgressActionType.OnlyCondition) return;

        if (rule.target == null)
        {
            Debug.LogWarning(
                $"[ProgressUnlockManager] 規則 '{rule.name}' 的 target 未設定且動作不是 OnlyCondition，已跳過。"
            );
            return;
        }

        // 含女主角條件時必須找得到該女主角；純主角條件的規則 heroine 為 null 也能評估
        HeroineStatusModel heroine = null;
        if (rule.HasHeroineCondition
            && !_heroines.TryGetValue(rule.heroineID, out heroine))
        {
            return;
        }

        bool meetsCondition = rule.IsConditionMet(heroine, _protagonist, _time);
        _ruleApplied.TryGetValue(rule, out bool isApplied);

        if (meetsCondition && !isApplied)
        {
            ApplyAction(rule, true);
            _ruleApplied[rule] = true;
            ShowUnlockAlert(rule);
        }
        else if (!meetsCondition && isApplied && rule.revertWhenConditionFails)
        {
            ApplyAction(rule, false);
            _ruleApplied[rule] = false;
        }
    }

    /// <summary>
    /// 規則達成時顯示公告 (選填；unlockAlertKey 留空則不顯示)。
    /// 只在「達成」時呼叫；撤銷 (revert) 不發公告。RefreshAllRules 期間也不發。
    /// </summary>
    private void ShowUnlockAlert(ProgressUnlockRule rule)
    {
        if (_suppressAlerts) return;
        if (string.IsNullOrEmpty(rule.unlockAlertKey)) return;

        if (StoryManager.Instance == null)
        {
            Debug.LogWarning(
                $"[ProgressUnlockManager] 規則 '{rule.name}' 想顯示公告 '{rule.unlockAlertKey}'，" +
                "但找不到 StoryManager 實例。"
            );
            return;
        }

        StoryManager.Instance.ShowLocalizedMessage(rule.unlockAlertKey);
    }

    /// <summary>
    /// 套用 (meet=true) 或撤銷 (meet=false) 規則
    /// </summary>
    private void ApplyAction(ProgressUnlockRule rule, bool meet)
    {
        string flagID = rule.target.FlagID;

        switch (rule.action)
        {
            case ProgressActionType.SetFlagOn:
                if (meet) _progress.AddPersistentFlag(flagID);
                else _progress.RemoveFlag(flagID);
                break;

            case ProgressActionType.SetFlagOff:
                if (meet) _progress.RemoveFlag(flagID);
                else _progress.AddPersistentFlag(flagID);
                break;

            case ProgressActionType.SetValue:
                if (meet) _progress.SetValue(flagID, rule.valueToSet);
                else _progress.SetValue(flagID, 0);
                break;

            case ProgressActionType.OnlyCondition:
                // 不該走到這裡 (已在 EvaluateRule 前置過濾)
                break;
        }
    }
}
