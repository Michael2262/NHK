using UnityEngine;
using PixelCrushers.DialogueSystem;

/// <summary>
/// 提供整張 Mission 的資格、發放與單項 Quest 的查詢、啟停、計次和領獎。
/// 掛在 GameStatusService 同一個常駐 GameObject，整個遊戲保留一份。
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Quest/Quest Lua Bridge")]
public sealed class QuestLuaBridge : MonoBehaviour
{
    private static QuestLuaBridge _registeredBridge;

    private void OnEnable()
    {
        if (_registeredBridge != null)
        {
            if (_registeredBridge != this)
                Debug.LogWarning("[QuestLuaBridge] 已有啟用中的 Quest Lua Bridge，略過重複註冊；請只保留一份常駐元件。", this);
            return;
        }
        Lua.RegisterFunction(nameof(MissionCanIssue), this,
            SymbolExtensions.GetMethodInfo(() => MissionCanIssue(0d)));
        Lua.RegisterFunction(nameof(MissionIsIssued), this,
            SymbolExtensions.GetMethodInfo(() => MissionIsIssued(0d)));
        Lua.RegisterFunction(nameof(MissionIssue), this,
            SymbolExtensions.GetMethodInfo(() => MissionIssue(0d)));
        Lua.RegisterFunction(nameof(QuestIsActive), this,
            SymbolExtensions.GetMethodInfo(() => QuestIsActive(string.Empty)));
        Lua.RegisterFunction(nameof(QuestIsCompleted), this,
            SymbolExtensions.GetMethodInfo(() => QuestIsCompleted(string.Empty)));
        Lua.RegisterFunction(nameof(QuestCanClaim), this,
            SymbolExtensions.GetMethodInfo(() => QuestCanClaim(string.Empty)));
        Lua.RegisterFunction(nameof(QuestHasIncomplete), this,
            SymbolExtensions.GetMethodInfo(() => QuestHasIncomplete()));
        Lua.RegisterFunction(nameof(QuestHasUnclaimedRewards), this,
            SymbolExtensions.GetMethodInfo(() => QuestHasUnclaimedRewards()));
        Lua.RegisterFunction(nameof(QuestSetActive), this,
            SymbolExtensions.GetMethodInfo(() => QuestSetActive(string.Empty, false)));
        Lua.RegisterFunction(nameof(QuestIncreaseSuccessCount), this,
            SymbolExtensions.GetMethodInfo(() => QuestIncreaseSuccessCount(string.Empty)));
        Lua.RegisterFunction(nameof(QuestClaimNextReward), this,
            SymbolExtensions.GetMethodInfo(() => QuestClaimNextReward()));
        Lua.RegisterFunction(nameof(QuestClaimReward), this,
            SymbolExtensions.GetMethodInfo(() => QuestClaimReward(string.Empty)));
        _registeredBridge = this;
    }

    private void OnDisable()
    {
        // 未取得註冊權的重複場景物件，不得解除常駐 Bridge 的函式。
        if (_registeredBridge != this) return;
        Lua.UnregisterFunction(nameof(MissionCanIssue));
        Lua.UnregisterFunction(nameof(MissionIsIssued));
        Lua.UnregisterFunction(nameof(MissionIssue));
        Lua.UnregisterFunction(nameof(QuestIsActive));
        Lua.UnregisterFunction(nameof(QuestIsCompleted));
        Lua.UnregisterFunction(nameof(QuestCanClaim));
        Lua.UnregisterFunction(nameof(QuestHasIncomplete));
        Lua.UnregisterFunction(nameof(QuestHasUnclaimedRewards));
        Lua.UnregisterFunction(nameof(QuestSetActive));
        Lua.UnregisterFunction(nameof(QuestIncreaseSuccessCount));
        Lua.UnregisterFunction(nameof(QuestClaimNextReward));
        Lua.UnregisterFunction(nameof(QuestClaimReward));
        _registeredBridge = null;
    }

    private static bool IsValidLevel(double level)
        => level >= ProtagonistStatusModel.RewardLevelMin && level <= ProtagonistStatusModel.RewardLevelMax
            && level == System.Math.Truncate(level);

    /// <summary>Condition：MissionCanIssue(1) 查第二輪是否可發放，不改變進度。</summary>
    public bool MissionCanIssue(double level)
        => IsValidLevel(level) && GameStatusService.Instance?.Missions?.CanIssue((int)level) == true;

    /// <summary>Condition：MissionIsIssued(1) 查本存檔是否曾發放第二輪。</summary>
    public bool MissionIsIssued(double level)
        => IsValidLevel(level) && GameStatusService.Instance?.Missions?.IsIssued((int)level) == true;

    /// <summary>Script：MissionIssue(1) 重新確認門檻後整輪發放，不改變貼紙或獎勵階段。</summary>
    public bool MissionIssue(double level)
    {
        if (IsValidLevel(level) && GameStatusService.Instance?.Missions?.TryIssue((int)level) == true) return true;
        Debug.LogWarning($"[QuestLuaBridge] 無法發放 Mission（RewardLevel {level}），請檢查階段、門檻、任務清單與發放紀錄。", this);
        return false;
    }

    /// <summary>Condition：QuestIsActive("Quest_ID")。未知 ID 或尚未初始化時為 false。</summary>
    public bool QuestIsActive(string questID)
    {
        var model = GameStatusService.Instance?.Quests;
        return !string.IsNullOrWhiteSpace(questID) && model?.GetProgress(questID)?.IsActive == true;
    }

    /// <summary>
    /// Condition：QuestIsCompleted("Quest_ID")。查目前是否全部完成，不限制啟動或領獎狀態。
    /// 空白／未知 ID、尚未初始化或進度無效時回傳 false。
    /// </summary>
    public bool QuestIsCompleted(string questID)
    {
        var model = GameStatusService.Instance?.Quests;
        return !string.IsNullOrWhiteSpace(questID) && model?.GetProgress(questID)?.IsCompleted == true;
    }

    /// <summary>
    /// Condition：QuestCanClaim("Quest_ID")。指定任務已完成且未領獎時為 true，不限制啟動狀態。
    /// 沿用 Model 的領獎資格檢查，不發放獎勵；空白／未知 ID、尚未初始化、資料無效或忙碌時為 false。
    /// </summary>
    public bool QuestCanClaim(string questID)
    {
        var model = GameStatusService.Instance?.Quests;
        return !string.IsNullOrWhiteSpace(questID) && model?.CanMarkRewarded(questID) == QuestResult.Success;
    }

    /// <summary>Condition：QuestHasIncomplete()。只查已啟動且未完成的任務。</summary>
    public bool QuestHasIncomplete()
        => GameStatusService.Instance?.Quests?.HasActiveIncompleteQuests == true;

    /// <summary>Condition：QuestHasUnclaimedRewards()。查任一已完成但未領取的任務，不限制啟動狀態。</summary>
    public bool QuestHasUnclaimedRewards()
        => GameStatusService.Instance?.Quests?.HasUnclaimedRewards == true;

    /// <summary>Script：QuestSetActive("Quest_ID", true/false)。保留既有次數、日期與領獎紀錄。</summary>
    public bool QuestSetActive(string questID, bool active)
    {
        var model = GameStatusService.Instance?.Quests;
        if (model == null)
        {
            Debug.LogWarning("[QuestLuaBridge] Quest 尚未初始化，無法設定任務啟停。", this);
            return false;
        }
        var result = model.SetActive(questID, active);
        if (result == QuestResult.Success) return true;
        Debug.LogWarning($"[QuestLuaBridge] 任務「{questID}」啟停設定未執行：{result}。", this);
        return false;
    }

    /// <summary>Script：QuestIncreaseSuccessCount("Quest_ID")。成功次數加一，沿用啟動、完成與每日限制。</summary>
    public bool QuestIncreaseSuccessCount(string questID)
    {
        var model = GameStatusService.Instance?.Quests;
        if (model == null)
        {
            Debug.LogWarning("[QuestLuaBridge] Quest 尚未初始化，無法增加任務成功次數。", this);
            return false;
        }
        var result = model.TryRecordAction(questID);
        if (result == QuestResult.Success) return true;
        Debug.LogWarning($"[QuestLuaBridge] 任務「{questID}」成功次數加一未執行：{result}。", this);
        return false;
    }

    /// <summary>Script：QuestClaimReward("Quest_ID")。只領指定任務，成功後標記已領取並停用任務。</summary>
    public bool QuestClaimReward(string questID)
    {
        var rewards = GameStatusService.Instance?.QuestRewards;
        if (rewards == null)
        {
            Debug.LogWarning("[QuestLuaBridge] Quest 獎勵服務尚未初始化，無法領獎。", this);
            return false;
        }
        var result = rewards.ClaimReward(questID);
        if (result == QuestResult.Success) return true;
        // 獎勵設定錯誤已由服務輸出明確原因。
        if (result != QuestResult.InvalidReward)
            Debug.LogWarning($"[QuestLuaBridge] 任務「{questID}」未領取獎勵：{result}。", this);
        return false;
    }

    /// <summary>Script：QuestClaimNextReward()。依資料庫順序領取一筆，成功後標記已領取並停用任務。</summary>
    public bool QuestClaimNextReward()
    {
        var rewards = GameStatusService.Instance?.QuestRewards;
        if (rewards == null)
        {
            Debug.LogWarning("[QuestLuaBridge] Quest 獎勵服務尚未初始化，無法領獎。", this);
            return false;
        }
        var result = rewards.ClaimNextReward();
        if (result == QuestResult.Success) return true;
        // 無待領獎勵是正常結果；獎勵設定錯誤已由服務輸出明確原因。
        if (result != QuestResult.NoUnclaimedReward && result != QuestResult.InvalidReward)
            Debug.LogWarning($"[QuestLuaBridge] 本次未領取獎勵：{result}。", this);
        return false;
    }
}
