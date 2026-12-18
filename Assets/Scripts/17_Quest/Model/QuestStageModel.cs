using System;
using System.Collections.Generic;

/// <summary>開局時固定每張 Mission 的門檻與成員，發放及舊存檔轉換共用同一份清單。</summary>
internal sealed class MissionInfo
{
    internal int RequiredTrust { get; }
    internal int RequiredInterest { get; }
    internal IReadOnlyList<string> QuestIDs { get; }

    internal MissionInfo(QuestStageRequirement row)
    {
        RequiredTrust = row.RequiredTrust;
        RequiredInterest = row.RequiredInterest;
        QuestIDs = (row.Quests ?? new List<QuestDefinition>()).ConvertAll(quest => quest.QuestID).AsReadOnly();
    }
}

/// <summary>依已兌換的 RewardLevel 查詢 Mission 資格，由劇情明確要求才發放。</summary>
public sealed class QuestStageModel
{
    // 與 Sticker 對話的累計兌換條件 (GetRewardLevel() + 1) * 5 一致。
    private const int StickersPerReward = 5;
    private readonly QuestModel _quests;
    private readonly ProtagonistStatusModel _protagonist;
    private readonly Func<string, HeroineStatusModel> _resolveHeroine;

    public string HeroineID => _quests.MissionHeroineID;
    public string ConfigurationError => _quests.MissionConfigurationError;

    public QuestStageModel(QuestModel quests, ProtagonistStatusModel protagonist,
        Func<string, HeroineStatusModel> resolveHeroine)
    {
        _quests = quests ?? throw new ArgumentNullException(nameof(quests));
        _protagonist = protagonist;
        _resolveHeroine = resolveHeroine;
    }

    public bool IsIssued(int level) => _quests.IsMissionIssued(level);

    public bool IsRewardReady => _protagonist != null
        && _protagonist.StickerCount >= (_protagonist.RewardLevel + 1) * StickersPerReward;

    /// <summary>本輪結算後才查詢。待兌換期間不讀取後續 Mission，最後一輪也可提示兌換。</summary>
    internal MissionHintState GetMissionHint()
    {
        if (_protagonist == null) return default;
        if (IsRewardReady) return new MissionHintState(MissionHintKind.RewardReady);

        int level = _protagonist.RewardLevel;
        // 第一輪由教學劇情開啟，避免新遊戲提早出現任務提示。
        if (level == 0 || !_quests.CanIssueMission(level)) return default;
        var mission = _quests.GetMission(level);
        var heroine = _resolveHeroine?.Invoke(HeroineID);
        if (heroine == null) return default;
        if (MeetsThresholds(mission, heroine)) return new MissionHintState(MissionHintKind.Ready);
        return new MissionHintState(MissionHintKind.Requirements,
            mission.RequiredTrust, heroine.Trust, mission.RequiredInterest, heroine.Interest);
    }

    public bool CanIssue(int level) => MeetsRequirements(level) && _quests.CanIssueMission(level);

    public bool TryIssue(int level) => MeetsRequirements(level) && _quests.TryIssueMission(level);

    private bool MeetsRequirements(int level)
    {
        if (_protagonist == null || level != _protagonist.RewardLevel) return false;
        var mission = _quests.GetMission(level);
        if (mission == null) return false;
        var heroine = _resolveHeroine?.Invoke(HeroineID);
        return heroine != null && MeetsThresholds(mission, heroine);
    }

    private static bool MeetsThresholds(MissionInfo mission, HeroineStatusModel heroine)
        => heroine.Trust >= mission.RequiredTrust && heroine.Interest >= mission.RequiredInterest;

    /// <summary>只取指定階段，缺少設定時回傳 -1，與無限制的 0 區分。</summary>
    public int GetRequiredTrustForRewardLevel(int level)
        => _quests.GetMission(level)?.RequiredTrust ?? -1;

    public int GetRequiredInterestForRewardLevel(int level)
        => _quests.GetMission(level)?.RequiredInterest ?? -1;

    public int GetNextQuestRequiredTrust()
        => _protagonist == null ? -1 : GetRequiredTrustForRewardLevel(_protagonist.RewardLevel);

    public int GetNextQuestRequiredInterest()
        => _protagonist == null ? -1 : GetRequiredInterestForRewardLevel(_protagonist.RewardLevel);

    public bool HasNextQuestStage() => GetNextQuestRequiredTrust() >= 0;

    /// <summary>已達標為 0，階段或角色不存在為 -1。每次查詢都解析讀檔後的正式角色。</summary>
    public int GetNextQuestMissingTrust()
    {
        int required = GetNextQuestRequiredTrust();
        if (required < 0) return -1;
        var heroine = _resolveHeroine?.Invoke(HeroineID);
        return heroine == null ? -1 : Math.Max(0, required - heroine.Trust);
    }

    public bool IsNextQuestTrustMet() => GetNextQuestMissingTrust() == 0;

    public int GetNextQuestMissingInterest()
    {
        int required = GetNextQuestRequiredInterest();
        if (required < 0) return -1;
        var heroine = _resolveHeroine?.Invoke(HeroineID);
        return heroine == null ? -1 : Math.Max(0, required - heroine.Interest);
    }
}
