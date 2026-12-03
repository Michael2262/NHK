using System;
using Spine;

/// <summary>
/// 觀察單次 TrackEntry 的第一個完成事件；被替換或清除視為取消。
/// 不控制播放，也不持有已釋放、可能被 Spine 物件池重用的 TrackEntry。
/// </summary>
public sealed class SpineAnimationCompletion : IDisposable
{
    private AnimationState state;
    private TrackEntry entry;

    public bool IsFinished { get; private set; }
    public bool Completed { get; private set; }

    public SpineAnimationCompletion(AnimationState state, TrackEntry entry)
    {
        this.state = state ?? throw new ArgumentNullException(nameof(state));
        this.entry = entry ?? throw new ArgumentNullException(nameof(entry));
        entry.Complete += OnComplete;
        entry.Interrupt += OnReleased;
        entry.End += OnReleased;
        entry.Dispose += OnReleased;
        Tick();
    }

    public void Tick()
    {
        if (!IsFinished && state.GetTrack(entry.TrackIndex) != entry) Finish(false);
    }

    private void OnComplete(TrackEntry completedEntry)
    {
        // 混合中的舊動畫也可能完成，只接受仍佔用該軌道的本次播放。
        Finish(state.GetTrack(completedEntry.TrackIndex) == completedEntry);
    }

    private void OnReleased(TrackEntry releasedEntry) => Finish(false);

    private void Finish(bool completed)
    {
        if (IsFinished) return;
        IsFinished = true;
        Completed = completed;
        entry.Complete -= OnComplete;
        entry.Interrupt -= OnReleased;
        entry.End -= OnReleased;
        entry.Dispose -= OnReleased;
        entry = null;
        state = null;
    }

    public void Dispose() => Finish(false);
}
