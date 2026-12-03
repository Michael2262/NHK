using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Spine.Unity;
using Spine;
using MySpineSystem; // for AnimationTrack enum
using SpineAnimationState = Spine.AnimationState; // 避免與 UnityEngine.AnimationState 衝突

/// <summary>
/// Spine 動畫播放順序器（loop / random 改為「以 clip 為單位」定義後段）:
/// - 每個 SpineClip 可勾 isLoop / isRandom。第一個被勾 isLoop 的 clip 起（含）到末端 = loop 後段，
///   前段當一次性 intro 播完後，後段無限循環。想整組 loop 就勾在第一個 clip。
/// - isRandom 同理：第一個被勾 isRandom 的 clip 起到末端，每一輪播放時隨機排序（與 loop 起點各自獨立）。
/// - nextGroupName: 若有填，該組的 loop 失效；播完本輪後自動接到 nextGroupName（預設空）。保留但少用。
/// - track: 指定此動畫組要在哪個軌道(AnimationTrack)上播放（預設為 AnimationTrack 第一個值）。
/// - ConditionalTransitionCheck: 外部條件檢查委派，返回 true 表示條件滿足。
/// - checkGroupName: 各組可自訂，當條件滿足時要跳轉的目標組名。
/// - StopPlaying(): 停止並清除正在播放的軌道。
/// - PausePlaying() / ResumePlaying(): 保留目前軌道與清單進度，暫停／接續播放。
/// - PlayGroup(name): 中斷現有播放、清除目標軌道後從指定組開始；若該組含 NextGroup 會一路串接到鏈末端。
///   若指定組已暫停則接續；若正在播放則略過不重播。
/// - PlayGroupAndGoBack(name): 播放指定組一次（會先檢查外部條件轉場），然後返回播放呼叫前的組。
///   若指定組正是當前播放組，暫停時接續原流程，播放中則略過。
/// - OnGroupCompleted(string startGroupName): 整條鏈播放完畢後觸發，回傳最初 PlayGroup() 的組名。
/// - GetByControllerID(id): 透過 SpineAnimationController 的 ID 系統取得對應的 SpinePlayByList。
/// </summary>
public class SpinePlayByList : MonoBehaviour
{
    // ==========================================
    // 靜態便捷方法：透過 Controller ID 查找
    // ==========================================

    /// <summary>
    /// 透過 SpineAnimationController 的 ID 取得同物件上的 SpinePlayByList。
    /// </summary>
    public static SpinePlayByList GetByControllerID(string id)
    {
        var controller = SpineAnimationController.GetByID(id);
        if (controller == null) return null;

        var playByList = controller.GetComponent<SpinePlayByList>();
        if (playByList == null)
        {
            Debug.LogWarning($"[{nameof(SpinePlayByList)}] Controller ID '{id}' 存在，但該物件上沒有 SpinePlayByList 組件。");
        }
        return playByList;
    }

    // ==========================================

    // SpineClip 結構 - 新增 isLoop / isRandom（以 clip 為單位定義後段起點）
    [Serializable]
    public class SpineClip
    {
        [SpineAnimation] public string animationName;
        [Min(1)] public int repeatCount = 1;

        [Tooltip("勾選後：此 clip 及其後的所有 clip 形成 loop 後段（前段當一次性 intro 播完，後段無限循環）。想整組 loop 就勾在第一個 clip。")]
        public bool isLoop = false;

        [Tooltip("勾選後：此 clip 及其後的所有 clip 在每一輪播放時隨機排序（與 loop 起點各自獨立）。")]
        public bool isRandom = false;
    }

    // SpinePlayGroup 結構 - loop/random 已下放到 clip；此處僅保留軌道與串接/條件設定
    [Serializable]
    public class SpinePlayGroup
    {
        [Tooltip("編輯用集合名稱；留空顯示為未分類。播放仍使用個別 groupName。")]
        public string collection = "";
        public string groupName;
        public List<SpineClip> clips = new List<SpineClip>();

        [Header("Options (per-group)")]
        [Tooltip("指定此動畫組要在哪個軌道(AnimationTrack)上播放。")]
        public AnimationTrack track = 0;

        [Tooltip("若有填，此組播完會接續播放該組；同時忽略本組的 loop 後段。")]
        public string nextGroupName = null;

        [Tooltip("若外部條件成立，要跳轉到的目標組名；若為空則不檢查。")]
        public string checkGroupName = null;
    }

    [Header("Controller (可不填，會自動抓同物件上的)")]
    [SerializeField] private SpineAnimationController _controller;

    [Header("Groups")]
    public List<SpinePlayGroup> groups = new List<SpinePlayGroup>();

    [Header("Debug / Testing")]
    [Tooltip("若設為 true，將會強制觸發外部條件檢查 (ConditionalTransitionCheck)")]
    public bool simulateConditionalTransitionCheck = false;

    public event Action<string> OnGroupStarted;
    public event Action<string> OnGroupCompleted;

    /// <summary>單次清單流程的結果；不以組名識別，避免同名重播或條件跳轉誤判完成。</summary>
    public sealed class PlaybackHandle
    {
        public bool IsFinished { get; private set; }
        public bool Completed { get; private set; }
        internal bool RequireFinite;
        internal SpineAnimationCompletion EntryCompletion;

        internal void Finish(bool completed)
        {
            if (IsFinished) return;
            IsFinished = true;
            Completed = completed;
            EntryCompletion?.Dispose();
            EntryCompletion = null;
        }
    }

    // 暫停仍保有播放流程，既有呼叫端可繼續判斷軌道是否被此播放器佔用。
    public bool IsPlaying => _playback != null && !_playback.IsFinished;
    public bool IsPaused { get; private set; }
    public string CurrentGroupName { get; private set; }

    Coroutine _playRoutine;
    PlaybackHandle _playback;
    SpineAnimationState _state; // 快取，透過 controller 取得
    TrackEntry _pausedEntry;
    float _pausedTimeScale;

    string _rootGroupNameForCompletion;
    string _returnGroupName = null;

    public Func<bool> ConditionalTransitionCheck { get; set; }

    void Awake()
    {
        EnsureController();
    }

    private void OnDisable()
    {
        // 停用時 Coroutine 不一定能再推進，不能讓等待者永遠等不到結果。
        if (_playback != null) StopPlaying();
    }

    private void Update()
    {
        // 暫停中的清單也可能失去控制器，不能只在下一段動畫開始時才檢查。
        if (_playback != null && (_controller == null || !_controller.isActiveAndEnabled)) StopPlaying();
    }

    /// <summary>
    /// 確保 controller 與 _state 已初始化。
    /// </summary>
    private bool EnsureController()
    {
        if (_controller == null)
            _controller = GetComponent<SpineAnimationController>();

        if (_controller == null)
        {
            Debug.LogWarning($"[{nameof(SpinePlayByList)}] 找不到 SpineAnimationController，無法操作。", this);
            return false;
        }

        _controller.Initialize(); // 確保 controller 已初始化
        _state = _controller.GetAnimationState();

        if (_state == null)
        {
            Debug.LogWarning($"[{nameof(SpinePlayByList)}] SpineAnimationController 尚未取得 AnimationState。", this);
            return false;
        }

        return true;
    }

    /// <summary>暫停目前組的軌道與清單進度，不清軌、不重新建立動畫。</summary>
    public void PausePlaying()
    {
        if (IsPaused || string.IsNullOrEmpty(CurrentGroupName)) return;
        var group = FindGroup(CurrentGroupName);
        if (group == null || _state == null) return;

        IsPaused = true;
        _pausedEntry = _state.GetTrack((int)group.track);
        if (_pausedEntry != null)
        {
            _pausedTimeScale = _pausedEntry.TimeScale;
            _pausedEntry.Dispose += OnPausedEntryDisposed;
            _pausedEntry.TimeScale = 0f;
        }
    }

    /// <summary>保留原本的動畫位置、重複次數與隨機順序，接續暫停中的流程。</summary>
    public void ResumePlaying()
    {
        if (!IsPaused) return;
        IsPaused = false;
        if (_pausedEntry != null)
        {
            _pausedEntry.Dispose -= OnPausedEntryDisposed;
            _pausedEntry.TimeScale = _pausedTimeScale;
            _pausedEntry = null;
        }
    }

    private void OnPausedEntryDisposed(TrackEntry entry)
    {
        // Spine 會回收並重用 TrackEntry，不能在恢復時修改已回收的物件。
        entry.Dispose -= OnPausedEntryDisposed;
        if (ReferenceEquals(_pausedEntry, entry)) _pausedEntry = null;
    }

    public void StopPlaying()
    {
        ResumePlaying();
        CancelCurrentPlayback();

        if (_state == null && !EnsureController()) { /* 清不了，跳過 */ }
        else if (!string.IsNullOrEmpty(CurrentGroupName))
        {
            var currentGroup = FindGroup(CurrentGroupName);
            if (currentGroup != null && _controller != null)
            {
                // 透過 controller 清軌，確保 delayed clear 等邏輯一致
                _controller.ClearTrack(currentGroup.track);
            }
        }

        CurrentGroupName = null;
        _rootGroupNameForCompletion = null;
        _returnGroupName = null;
    }

    public void PlayGroup(string groupName)
    {
        TryPlayGroup(groupName, false, out _);
    }

    /// <summary>
    /// requireFinite 用於對話等待：拒絕可能無限循環的路徑；同組播放中則取得原流程，不重新播放。
    /// 回傳 false 表示未接受要求；已接受的流程完成或取消可由 handle 判斷。
    /// </summary>
    public bool TryPlayGroup(string groupName, bool requireFinite, out PlaybackHandle handle)
    {
        handle = null;
        if (!isActiveAndEnabled || !EnsureController() || !_controller.isActiveAndEnabled) return false;

        // 同組暫停時接續；播放中略過，不重建流程或重抽隨機順序。
        if (IsPlaying && string.Equals(CurrentGroupName, groupName, StringComparison.Ordinal))
        {
            if (requireFinite && !ValidateFinitePlayback(FindGroup(groupName))) return false;
            handle = _playback;
            handle.RequireFinite |= requireFinite;
            if (IsPaused) { ResumePlaying(); return true; }
            Debug.Log($"[{nameof(SpinePlayByList)}] 組 '{groupName}' 已在播放中，略過重複呼叫。", this);
            return true;
        }

        var group = FindGroup(groupName);
        if (group == null)
        {
            Debug.LogWarning($"[{nameof(SpinePlayByList)}] 找不到名為 '{groupName}' 的組。", this);
            return false;
        }

        string immediateNext = CheckForImmediateTransition(group);
        if (!string.IsNullOrEmpty(immediateNext))
        {
            group = FindGroup(immediateNext);
            if (group == null)
            {
                Debug.LogWarning($"[{nameof(SpinePlayByList)}] 立即轉場目標 '{immediateNext}' 不存在。", this);
                return false;
            }
        }

        if (requireFinite && !ValidateFinitePlayback(group)) return false;

        // 目標驗證成功才解除暫停，無效的播放要求不改變原本狀態。
        ResumePlaying();
        _returnGroupName = null;

        CancelCurrentPlayback();

        handle = new PlaybackHandle { RequireFinite = requireFinite };
        _playback = handle;
        _rootGroupNameForCompletion = groupName;
        var routine = StartCoroutine(CoPlayGroupChain(group, handle));
        // 空清單或 OnGroupStarted 的事件可能同步結束／替換本次流程。
        if (IsCurrentPlayback(handle)) _playRoutine = routine;
        return true;
    }

    public void PlayGroupAndGoBack(string groupName)
    {
        // 同組暫停時接續原流程（包括原本的返回目標），不重新插播自己。
        if (IsPlaying && string.Equals(CurrentGroupName, groupName, StringComparison.Ordinal))
        {
            if (IsPaused) { ResumePlaying(); return; }
            Debug.Log($"[{nameof(SpinePlayByList)}] [PlayGroupAndGoBack] 組 '{groupName}' 已在播放中，略過插播。", this);
            return;
        }

        if (!isActiveAndEnabled || !EnsureController()) return;

        var groupToPlay = FindGroup(groupName);
        if (groupToPlay == null)
        {
            Debug.LogWarning($"[{nameof(SpinePlayByList)}] [PlayGroupAndGoBack] 找不到名為 '{groupName}' 的組。", this);
            return;
        }

        string immediateNext = CheckForImmediateTransition(groupToPlay);
        if (!string.IsNullOrEmpty(immediateNext))
        {
            var newGroup = FindGroup(immediateNext);
            if (newGroup == null)
            {
                Debug.LogWarning($"[{nameof(SpinePlayByList)}] [PlayGroupAndGoBack] 立即轉場目標 '{immediateNext}' 不存在。取消播放。", this);
                return;
            }
            groupToPlay = newGroup;
        }

        // 有 loop 後段 → 永遠不會結束，無法返回
        if (FindLoopStart(groupToPlay.clips) >= 0)
        {
            Debug.LogError($"[{nameof(SpinePlayByList)}] [PlayGroupAndGoBack] 最終要播放的組 '{groupToPlay.groupName}' 含有 loop 後段（某 clip 勾了 isLoop），無法用於此功能，因為它永遠不會結束。", this);
            return;
        }

        if (!string.IsNullOrEmpty(groupToPlay.nextGroupName))
        {
            Debug.LogError($"[{nameof(SpinePlayByList)}] [PlayGroupAndGoBack] 最終要播放的組 '{groupToPlay.groupName}' 包含 nextGroupName ('{groupToPlay.nextGroupName}')，無法用於此功能，因為它會串接到下一組而不是返回。", this);
            return;
        }

        ResumePlaying();
        _returnGroupName = CurrentGroupName;

        CancelCurrentPlayback();

        var handle = new PlaybackHandle();
        _playback = handle;
        var routine = StartCoroutine(CoPlayOnceAndReturn(groupToPlay, handle));
        if (IsCurrentPlayback(handle)) _playRoutine = routine;
    }

    IEnumerator CoPlayOnceAndReturn(SpinePlayGroup groupToPlay, PlaybackHandle handle)
    {
        CurrentGroupName = groupToPlay.groupName;
        OnGroupStarted?.Invoke(CurrentGroupName);
        while (IsCurrentPlayback(handle) && IsPaused) yield return null;
        if (!IsCurrentPlayback(handle)) yield break;

        int trackIndex = (int)groupToPlay.track;
        int clipCount = groupToPlay.clips?.Count ?? 0;
        int randomStart = FindRandomStart(groupToPlay.clips);

        // 播放整組一次（隨機後段依 randomStart 打亂；此處保證無 loop）
        yield return CoPlayRange(groupToPlay, trackIndex, 0, clipCount, randomStart, handle);
        while (IsCurrentPlayback(handle) && IsPaused) yield return null;
        if (!IsCurrentPlayback(handle)) yield break;
        if (_state == null) { FinishPlayback(handle, false); yield break; }

        string returnTarget = _returnGroupName;
        _returnGroupName = null;
        FinishPlayback(handle, true);

        if (!string.IsNullOrEmpty(returnTarget))
        {
            PlayGroup(returnTarget);
        }
    }

    IEnumerator CoPlayGroupChain(SpinePlayGroup startGroup, PlaybackHandle handle)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        SpinePlayGroup group = startGroup;
        bool completed = true;

        while (group != null)
        {
            if (!IsCurrentPlayback(handle)) yield break;
            // 也在每次換組時檢查，涵蓋播放期間被修改的串接／條件跳轉設定。
            if (handle.RequireFinite && !ValidateFinitePlayback(group))
            {
                FinishPlayback(handle, false);
                yield break;
            }
            if (visited.Contains(group.groupName))
            {
                Debug.LogWarning($"[{nameof(SpinePlayByList)}] 偵測到 NextGroup 循環（'{group.groupName}' 已重複）。鏈結終止。", this);
                completed = false;
                break;
            }
            visited.Add(group.groupName);

            CurrentGroupName = group.groupName;
            OnGroupStarted?.Invoke(CurrentGroupName);
            while (IsCurrentPlayback(handle) && IsPaused) yield return null;
            if (!IsCurrentPlayback(handle)) yield break;

            int trackIndex = (int)group.track;
            int clipCount = group.clips?.Count ?? 0;
            bool hasNext = !string.IsNullOrEmpty(group.nextGroupName);
            int loopStart = FindLoopStart(group.clips);
            int randomStart = FindRandomStart(group.clips);

            // 有 nextGroupName 時 loop 失效（沿用舊語意）
            bool allowLoop = !hasNext && loopStart >= 0;
            int introEnd = allowLoop ? loopStart : clipCount;

            bool transitioned = false;

            // ---- intro 段（一次性前段）----
            if (introEnd > 0)
            {
                yield return CoPlayRange(group, trackIndex, 0, introEnd, randomStart, handle);
                if (!IsCurrentPlayback(handle)) yield break;
                if (_state == null) { FinishPlayback(handle, false); yield break; }
            }

            while (IsCurrentPlayback(handle) && IsPaused) yield return null;
            if (!IsCurrentPlayback(handle)) yield break;
            // intro 播完檢查一次外部條件
            string ctarget = GetConditionTransitionTarget(group);
            if (!IsCurrentPlayback(handle)) yield break;
            if (ctarget != null)
            {
                group = FindGroup(ctarget);
                transitioned = true;
            }

            // ---- loop 後段 [loopStart, clipCount) 無限循環 ----
            if (!transitioned && allowLoop)
            {
                while (true)
                {
                    yield return CoPlayRange(group, trackIndex, loopStart, clipCount, randomStart, handle);
                    while (IsCurrentPlayback(handle) && IsPaused) yield return null;
                    if (!IsCurrentPlayback(handle)) yield break;
                    if (_state == null) { FinishPlayback(handle, false); yield break; }

                    ctarget = GetConditionTransitionTarget(group);
                    if (!IsCurrentPlayback(handle)) yield break;
                    if (ctarget != null)
                    {
                        group = FindGroup(ctarget);
                        transitioned = true;
                        break;
                    }
                }
            }

            if (transitioned)
            {
                continue;
            }

            if (hasNext)
            {
                var next = FindGroup(group.nextGroupName);
                if (next == null)
                {
                    Debug.LogWarning($"[{nameof(SpinePlayByList)}] NextGroup '{group.nextGroupName}' 不存在（來源 '{group.groupName}'）。鏈結終止。", this);
                    completed = false;
                    break;
                }
                group = next;
                continue;
            }

            break;
        }

        var startName = _rootGroupNameForCompletion ?? startGroup.groupName;
        FinishPlayback(handle, completed);
        OnGroupCompleted?.Invoke(startName);
    }

    /// <summary>
    /// 播放 clips 索引範圍 [start, end)。位於 randomStart 之後的部分會被隨機排序。
    /// 若過程中 _state 變為 null（例如被中斷）會提前結束。
    /// </summary>
    IEnumerator CoPlayRange(SpinePlayGroup group, int trackIndex, int start, int end, int randomStart,
        PlaybackHandle handle)
    {
        var order = BuildRangeOrder(start, end, randomStart);
        for (int oi = 0; oi < order.Count; oi++)
        {
            var clip = SafeGet(group.clips, order[oi]);
            if (clip == null || string.IsNullOrEmpty(clip.animationName)) continue;

            int times = Mathf.Max(1, clip.repeatCount);
            for (int r = 0; r < times; r++)
            {
                while (IsCurrentPlayback(handle) && IsPaused) yield return null;
                if (!IsCurrentPlayback(handle)) yield break;
                if (_state == null || trackIndex < 0 || _controller == null || !_controller.isActiveAndEnabled ||
                    _state.Data.SkeletonData.FindAnimation(clip.animationName) == null)
                {
                    Debug.LogWarning($"[{nameof(SpinePlayByList)}] 組 '{group.groupName}' 無法播放 '{clip.animationName}'，本次流程取消。", this);
                    FinishPlayback(handle, false);
                    yield break;
                }

                _controller.ClearTrack(group.track);
                if (!IsCurrentPlayback(handle)) yield break;
                TrackEntry te = _state.SetAnimation(trackIndex, clip.animationName, false);
                if (!IsCurrentPlayback(handle)) yield break;
                var completion = new SpineAnimationCompletion(_state, te);
                handle.EntryCompletion = completion;

                // 即使剛好在動畫完成的影格按暫停，也不能前進到下一段。
                while (IsCurrentPlayback(handle) && (IsPaused || !completion.IsFinished))
                {
                    if (_controller == null || !_controller.isActiveAndEnabled)
                    {
                        FinishPlayback(handle, false);
                        yield break;
                    }
                    completion.Tick();
                    if (completion.IsFinished && !completion.Completed) break;
                    yield return null;
                }
                if (!IsCurrentPlayback(handle)) yield break;
                handle.EntryCompletion = null;
                completion.Dispose();
                if (!completion.Completed)
                {
                    FinishPlayback(handle, false);
                    yield break;
                }
            }
        }
    }

    private bool IsCurrentPlayback(PlaybackHandle handle)
        => ReferenceEquals(_playback, handle) && !handle.IsFinished;

    private void CancelCurrentPlayback()
    {
        _playback?.Finish(false);
        _playback = null;
        var routine = _playRoutine;
        _playRoutine = null;
        if (routine != null) StopCoroutine(routine);
    }

    private void FinishPlayback(PlaybackHandle handle, bool completed)
    {
        if (!IsCurrentPlayback(handle)) return;
        handle.Finish(completed);
        _playback = null;
        _playRoutine = null;
        CurrentGroupName = null;
        _rootGroupNameForCompletion = null;
    }

    private bool ValidateFinitePlayback(SpinePlayGroup group)
    {
        if (ValidateFiniteGroup(group, new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal), out string reason)) return true;
        Debug.LogWarning($"[{nameof(SpinePlayByList)}] auto / wait 無法等待此清單：{reason}。請修正清單，或省略模式以射後不理。", this);
        return false;
    }

    private bool ValidateFiniteGroup(SpinePlayGroup group, HashSet<string> visiting,
        HashSet<string> checkedGroups, out string reason)
    {
        reason = null;
        if (group == null || string.IsNullOrEmpty(group.groupName))
        {
            reason = "群組不存在或名稱為空";
            return false;
        }
        if (checkedGroups.Contains(group.groupName)) return true;
        if (!visiting.Add(group.groupName))
        {
            reason = $"群組 '{group.groupName}' 存在循環串接／條件跳轉";
            return false;
        }
        if (string.IsNullOrEmpty(group.nextGroupName) && FindLoopStart(group.clips) >= 0)
        {
            reason = $"群組 '{group.groupName}' 含有無限循環後段";
            return false;
        }
        if ((int)group.track < 0)
        {
            reason = $"群組 '{group.groupName}' 的軌道無效";
            return false;
        }
        if (group.clips != null)
        {
            foreach (var clip in group.clips)
            {
                if (clip == null || string.IsNullOrEmpty(clip.animationName)) continue;
                if (_state.Data.SkeletonData.FindAnimation(clip.animationName) != null) continue;
                reason = $"群組 '{group.groupName}' 的動畫 '{clip.animationName}' 不存在";
                return false;
            }
        }
        // 條件可能在演出中途改變，因此檢查所有可能到達的分支。
        foreach (string target in new[] { group.nextGroupName, group.checkGroupName })
        {
            if (string.IsNullOrEmpty(target)) continue;
            var next = FindGroup(target);
            if (next == null)
            {
                reason = $"群組 '{group.groupName}' 的目標 '{target}' 不存在";
                return false;
            }
            if (!ValidateFiniteGroup(next, visiting, checkedGroups, out reason)) return false;
        }
        visiting.Remove(group.groupName);
        checkedGroups.Add(group.groupName);
        return true;
    }

    /// <summary>
    /// 若組設定了 checkGroupName 且外部條件成立，回傳要跳轉的目標組名；否則回傳 null。
    /// </summary>
    private string GetConditionTransitionTarget(SpinePlayGroup group)
    {
        if (string.IsNullOrEmpty(group.checkGroupName)) return null;
        if (!IsConditionMet()) return null;

        var target = FindGroup(group.checkGroupName);
        if (target != null)
        {
            Debug.Log($"[{nameof(SpinePlayByList)}] 外部條件滿足。從 '{group.groupName}' 跳轉至 '{group.checkGroupName}'。", this);
            return group.checkGroupName;
        }

        Debug.LogWarning($"[{nameof(SpinePlayByList)}] 組 '{group.groupName}' 的條件跳轉目標 '{group.checkGroupName}' 不存在。繼續正常流程。", this);
        return null;
    }

    private string CheckForImmediateTransition(SpinePlayGroup initialGroup)
    {
        if (string.IsNullOrEmpty(initialGroup.checkGroupName))
            return null;

        if (IsConditionMet())
        {
            var targetGroup = FindGroup(initialGroup.checkGroupName);
            if (targetGroup != null)
            {
                Debug.Log($"[{nameof(SpinePlayByList)}] [立即跳轉] 外部條件滿足。從 '{initialGroup.groupName}' 跳轉至 '{initialGroup.checkGroupName}'。", this);
                return initialGroup.checkGroupName;
            }
            else
            {
                Debug.LogWarning($"[{nameof(SpinePlayByList)}] [立即跳轉] 組 '{initialGroup.groupName}' 的條件跳轉目標 '{initialGroup.checkGroupName}' 不存在。", this);
            }
        }
        return null;
    }

    private bool IsConditionMet()
    {
        if (simulateConditionalTransitionCheck)
        {
            return true;
        }
        if (ConditionalTransitionCheck != null)
        {
            return ConditionalTransitionCheck.Invoke();
        }
        return false;
    }

    SpinePlayGroup FindGroup(string name)
    {
        return groups.Find(g => string.Equals(g.groupName, name, StringComparison.Ordinal));
    }

    /// <summary>回傳第一個勾了 isLoop 的 clip 索引；沒有則回傳 -1。</summary>
    static int FindLoopStart(List<SpineClip> clips)
    {
        if (clips == null) return -1;
        for (int i = 0; i < clips.Count; i++)
            if (clips[i] != null && clips[i].isLoop) return i;
        return -1;
    }

    /// <summary>回傳第一個勾了 isRandom 的 clip 索引；沒有則回傳 -1。</summary>
    static int FindRandomStart(List<SpineClip> clips)
    {
        if (clips == null) return -1;
        for (int i = 0; i < clips.Count; i++)
            if (clips[i] != null && clips[i].isRandom) return i;
        return -1;
    }

    /// <summary>
    /// 產生 [start, end) 的播放索引順序。若 randomStart >= 0，則 max(start, randomStart) 起的尾段會被洗牌。
    /// </summary>
    static List<int> BuildRangeOrder(int start, int end, int randomStart)
    {
        var order = new List<int>();
        if (end <= start) return order;
        for (int i = start; i < end; i++) order.Add(i);

        if (randomStart >= 0)
        {
            int rStart = Mathf.Max(start, randomStart);
            int firstPos = rStart - start; // 洗牌區在 order 中的起始位置
            if (firstPos < 0) firstPos = 0;

            if (order.Count - firstPos > 1)
            {
                for (int i = order.Count - 1; i > firstPos; i--)
                {
                    int j = UnityEngine.Random.Range(firstPos, i + 1);
                    (order[i], order[j]) = (order[j], order[i]);
                }
            }
        }
        return order;
    }

    static T SafeGet<T>(List<T> list, int index) where T : class
    {
        if (list == null) return null;
        if (index < 0 || index >= list.Count) return null;
        return list[index];
    }
}
