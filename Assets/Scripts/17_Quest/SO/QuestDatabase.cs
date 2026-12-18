using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>任務目錄；清單順序決定待領獎勵的優先順序。設定在 Model 建立時取快照。</summary>
[CreateAssetMenu(menuName = "Game/Quest/任務資料庫", fileName = "QuestDatabase")]
public sealed class QuestDatabase : ScriptableObject
{
    [Header("好寶寶任務單 Mission")]
    [Tooltip("整張門檻表共用的女主角 ID。")]
    public string HeroineID = "sister";
    [InspectorName("任務單 Missions")]
    [Tooltip("依已兌換的 RewardLevel 查表。門檻 0 表示不限制，未指定 Quest 的任務單不發放。")]
    public List<QuestStageRequirement> StageRequirements = new List<QuestStageRequirement>();

    public List<QuestDefinition> Tasks = new List<QuestDefinition>();

    // 門檻表獨立驗證，避免設定錯誤影響既有任務的計次、領獎或讀檔。
    public string GetStageConfigurationError()
    {
        if (StageRequirements == null || StageRequirements.Count == 0) return null;
        if (string.IsNullOrWhiteSpace(HeroineID) || HeroineID != HeroineID.Trim())
            return "好寶寶任務需要女主角 ID，且頭尾不可有空白。";

        var levels = new HashSet<int>();
        var assigned = new HashSet<QuestDefinition>();
        for (int i = 0; i < StageRequirements.Count; i++)
        {
            var row = StageRequirements[i];
            if (row == null) return $"第 {i + 1} 筆解鎖條件未設定。";
            if (row.RewardLevel < ProtagonistStatusModel.RewardLevelMin || row.RewardLevel > ProtagonistStatusModel.RewardLevelMax)
                return $"第 {i + 1} 筆 RewardLevel 超出主角獎勵階段範圍。";
            if (!levels.Add(row.RewardLevel)) return $"RewardLevel {row.RewardLevel} 的解鎖條件重複。";
            if (row.RequiredTrust < HeroineStatusModel.TrustMin || row.RequiredTrust > HeroineStatusModel.TrustMax)
                return $"RewardLevel {row.RewardLevel} 的所需 Trust 超出信任度範圍。";
            if (row.RequiredInterest < HeroineStatusModel.InterestMin || row.RequiredInterest > HeroineStatusModel.InterestMax)
                return $"RewardLevel {row.RewardLevel} 的所需 Interest 超出性興味範圍。";
            // 允許先排好未來的門檻，等填好清單才能發放。
            if (row.Quests == null) continue;
            foreach (var quest in row.Quests)
            {
                if (quest == null) return $"RewardLevel {row.RewardLevel} 有未指定的 Quest。";
                if (Tasks == null || !Tasks.Contains(quest))
                    return $"RewardLevel {row.RewardLevel} 的 {quest.name} 尚未加入任務總表。";
                if (quest.InitiallyActive)
                    return $"{quest.name} 設為初始啟動，請先取消初始啟動再加入 Mission。";
                // 每個 Quest ID 只有一筆進度及領獎紀錄，不能跨輪重用。
                if (!assigned.Add(quest)) return $"{quest.name} 重複指定，每個 Quest 只能加入一張 Mission 一次。";
            }
        }
        return null;
    }

    public string GetConfigurationError()
    {
        if (Tasks == null) return "任務清單不可為 null。";
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Tasks.Count; i++)
        {
            var task = Tasks[i];
            if (task == null) return $"任務第 {i + 1} 筆未指定定義。";
            if (string.IsNullOrWhiteSpace(task.QuestID) || task.QuestID != task.QuestID.Trim())
                return $"任務第 {i + 1} 筆需要有效的 SO 名稱，且頭尾不可有空白。";
            if (!ids.Add(task.QuestID)) return $"任務 SO 名稱（ID）重複：{task.QuestID}。";
            if (task.RequiredCount < 1) return $"任務 {task.QuestID} 的目標次數必須至少為 1。";
        }
        return null;
    }
}

[Serializable]
public sealed class QuestStageRequirement
{
    [Tooltip("已兌換的獎勵階段，0 對應第一輪任務，1 對應第二輪。")]
    public int RewardLevel;
    [InspectorName("所需信任度 Trust")] public int RequiredTrust;
    [InspectorName("所需性興味 Interest")] public int RequiredInterest;
    [Tooltip("從任務總表選取本輪要一起發放的 Quest。")]
    public List<QuestDefinition> Quests = new List<QuestDefinition>();
}
