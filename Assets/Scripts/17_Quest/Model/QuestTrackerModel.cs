using System;
using System.Collections.Generic;

/// <summary>
/// 單一追蹤面板的暫存名單，不掛場景、不存檔、不修改 Quest 進度。
/// 同日保留追蹤名單，整批結算後切換為兌換提示或下一輪 Mission 條件。
/// </summary>
public sealed class QuestTrackerModel
{
    private readonly QuestModel _quests;
    private readonly QuestStageModel _missions;
    private readonly List<string> _visibleIDs = new List<string>();

    public int DisplayDay { get; private set; } = -1;
    public int MaxCount { get; private set; }

    public QuestTrackerModel(QuestModel quests, QuestStageModel missions = null)
    {
        _quests = quests;
        _missions = missions;
    }

    // 以全部任務判斷，不能因為顯示上限或同日撤下項目而提早提示。
    private bool HasPendingQuests => _quests.HasActiveIncompleteQuests || _quests.HasUnclaimedRewards;

    public MissionHintState GetHint()
    {
        if (!CanReadProgress || DisplayDay < 0 || MaxCount == 0 || _missions == null || HasPendingQuests)
            return default;
        return _missions.GetMissionHint();
    }

    /// <summary>依資料庫順序重新選取啟動中且未領獎的前 N 筆，包含已完成任務。</summary>
    public void RefreshTasks(int day, int maxCount)
    {
        DisplayDay = day;
        MaxCount = Math.Max(0, maxCount);
        _visibleIDs.Clear();
        if (!CanReadProgress || day < 0 || MaxCount == 0) return;
        foreach (string id in _quests.GetActiveQuestIDs())
        {
            var progress = _quests.GetProgress(id);
            if (progress == null || progress.IsRewarded) continue;
            _visibleIDs.Add(id);
            if (_visibleIDs.Count == MaxCount) break;
        }
        // 已完成的 Quest 即使停用仍可領獎。沒有啟用項目時保留下一筆待領項目。
        if (_visibleIDs.Count == 0)
        {
            string unclaimed = _quests.GetNextUnclaimedQuestID();
            if (unclaimed != null) _visibleIDs.Add(unclaimed);
        }
    }

    /// <summary>名單還有項目時同日不補位，清空後可立即接上新發放的任務。</summary>
    public void UpdateProgress(int day, int maxCount)
    {
        if (DisplayDay != day || MaxCount != Math.Max(0, maxCount))
        {
            RefreshTasks(day, maxCount);
            return;
        }
        if (!CanReadProgress)
        {
            _visibleIDs.Clear();
            return;
        }
        _visibleIDs.RemoveAll(id =>
        {
            var progress = _quests.GetProgress(id);
            return progress == null || progress.IsRewarded;
        });
        if (!HasPendingQuests) _visibleIDs.Clear();
        else if (_visibleIDs.Count == 0 && MaxCount > 0) RefreshTasks(day, maxCount);
    }

    /// <summary>目前項目的唯讀顯示資料；順序不隨任務啟停或完成狀態改變。</summary>
    public QuestTrackerItemState[] GetItems()
    {
        var items = new List<QuestTrackerItemState>();
        if (CanReadProgress)
            foreach (string id in _visibleIDs)
            {
                var info = _quests.GetDefinition(id);
                var progress = _quests.GetProgress(id);
                if (info != null && progress != null && !progress.IsRewarded)
                    items.Add(new QuestTrackerItemState(info, progress, DisplayDay));
            }
        return items.ToArray();
    }

    private bool CanReadProgress
        => _quests != null && _quests.ConfigurationError == null && _quests.LoadError == null;
}

public enum MissionHintKind { None, RewardReady, Requirements, Ready }

/// <summary>一次只顯示一種提示。兩個門檻各自判斷，僅呈現尚未滿足的項目。</summary>
public readonly struct MissionHintState
{
    public MissionHintKind Kind { get; }
    public int RequiredTrust { get; }
    public int Trust { get; }
    public int RequiredInterest { get; }
    public int Interest { get; }
    public bool ShowTrust => Kind == MissionHintKind.Requirements && Trust < RequiredTrust;
    public bool ShowInterest => Kind == MissionHintKind.Requirements && Interest < RequiredInterest;

    internal MissionHintState(MissionHintKind kind, int requiredTrust = 0, int trust = 0,
        int requiredInterest = 0, int interest = 0)
    {
        Kind = kind;
        RequiredTrust = requiredTrust;
        Trust = trust;
        RequiredInterest = requiredInterest;
        Interest = interest;
    }
}

/// <summary>單筆追蹤 UI 所需的顯示狀態，避免 View 自行推斷任務規則。</summary>
public sealed class QuestTrackerItemState
{
    public string QuestID { get; }
    public string TitleTextKey { get; }
    public int StickerCount { get; }
    public bool ShowStickerCount => StickerCount > 0;
    public bool ShowSticker => StickerCount != 0;
    public bool ShowDailyProgress { get; }
    public bool PerformedToday { get; }
    public int CurrentCount { get; }
    public int RequiredCount { get; }
    public bool IsCompleted { get; }

    internal QuestTrackerItemState(QuestInfo info, QuestProgressSaveData progress, int day)
    {
        QuestID = info.QuestID;
        TitleTextKey = info.TitleTextKey;
        StickerCount = info.Rewards.StickerDelta;
        ShowDailyProgress = info.OncePerDay;
        PerformedToday = info.OncePerDay && day >= 0 && progress.LastPerformedDay == day;
        CurrentCount = progress.CurrentCount;
        RequiredCount = info.RequiredCount;
        IsCompleted = progress.IsCompleted;
    }
}
