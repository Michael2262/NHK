using System;
using UnityEngine;

/// <summary>
/// 共用場景的中央動畫顯示器。與 Animator、CanvasGroup 掛在同一物件；
/// 動畫 ID 同時對應第一層根目錄的 State 與 Trigger，結尾事件呼叫 NotifyFinished。
/// 單次播放的生命週期由純 C# Model 管理，不保存遊戲進度。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(CanvasGroup))]
public sealed class CenterAnimationPlayer : MonoBehaviour
{
    [SerializeField, Tooltip("同一物件上的 Animator；留空時自動取得。使用單一 Layer。")]
    private Animator targetAnimator;
    [SerializeField, Tooltip("同一物件上的 CanvasGroup；請勿用動畫修改這個 Group 的 Alpha。")]
    private CanvasGroup canvasGroup;
    [SerializeField, Tooltip("第一層根目錄的空白待機 State 名稱。")]
    private string idleStateName = "Idle";
    [SerializeField, Min(1f), Tooltip("防止漏設完成事件或錯誤轉場造成無限等待；逾時視為取消，不自動跳句。長動畫請提高此值。")]
    private float timeoutSeconds = 120f;

    private readonly CenterAnimationPlaybackModel playback = new CenterAnimationPlaybackModel();
    private GameStatusService service;
    private int idleHash;
    private int stateHash;
    private int triggerHash;
    private bool started;
    private bool enteredState;
    private bool completionPending;
    private bool resetPending;
    private double deadline;

    public bool IsPlaying => playback.IsPlaying;
    public string CurrentAnimationID => playback.AnimationID;

    /// <summary>只接受已載入場景中唯一啟用的播放器，避免選到錯誤的 UI。</summary>
    public static CenterAnimationPlayer Find()
    {
        CenterAnimationPlayer found = null;
        foreach (var candidate in UnityEngine.Object.FindObjectsByType<CenterAnimationPlayer>(FindObjectsSortMode.None))
        {
            if (!candidate.isActiveAndEnabled || !candidate.gameObject.scene.isLoaded) continue;
            if (found != null)
            {
                Debug.LogWarning("[CenterAnimationPlayer] 找到多個啟用的播放器，請只保留一個。", candidate);
                return null;
            }
            found = candidate;
        }
        return found;
    }

    private void Awake()
    {
        if (targetAnimator == null) targetAnimator = GetComponent<Animator>();
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        SetVisible(false);
    }

    private void OnEnable()
    {
        SceneController.OnBeforeSceneChange += CancelPlayback;
        BindService();
        SetVisible(false);
    }

    private void OnDisable()
    {
        SceneController.OnBeforeSceneChange -= CancelPlayback;
        if (service != null) service.OnGameStatusLoaded -= CancelPlayback;
        service = null;
        CancelPlayback();
    }

    private void BindService()
    {
        var current = GameStatusService.Instance;
        if (service == current) return;
        if (service != null) service.OnGameStatusLoaded -= CancelPlayback;
        service = current;
        if (service != null) service.OnGameStatusLoaded += CancelPlayback;
    }

    /// <summary>供 UnityEvent 使用；播放一次後自動隱藏。</summary>
    public void Play(string animationID) => TryPlay(animationID, null, out _);

    /// <summary>有效的新播放取代舊播放；失敗時保留原播放。回呼 true 只代表正常完成。</summary>
    internal bool TryPlay(string animationID, Action<bool> onFinished, out long requestID)
    {
        requestID = 0;
        animationID = animationID?.Trim();
        if (!Validate(animationID, out int nextIdleHash, out int nextStateHash, out int nextTriggerHash)) return false;

        BindService();
        var previous = playback.Begin(animationID, onFinished);
        requestID = playback.Version;
        idleHash = nextIdleHash;
        stateHash = nextStateHash;
        triggerHash = nextTriggerHash;
        started = false;
        enteredState = false;
        completionPending = false;
        resetPending = false;
        deadline = Time.unscaledTimeAsDouble + timeoutSeconds;
        SetVisible(false);
        // 先建立新一輪，再通知舊等待者；舊指令銷毀時無法取消新一輪。
        Notify(previous, false);
        return true;
    }

    private bool Validate(string animationID, out int nextIdleHash, out int nextStateHash, out int nextTriggerHash)
    {
        nextIdleHash = nextStateHash = nextTriggerHash = 0;
        if (!isActiveAndEnabled || targetAnimator == null || !targetAnimator.isActiveAndEnabled ||
            targetAnimator.gameObject != gameObject || canvasGroup == null || canvasGroup.gameObject != gameObject ||
            targetAnimator.runtimeAnimatorController == null || targetAnimator.layerCount != 1)
            return Warn("需要同一物件上已啟用的 Animator、CanvasGroup，以及只有一層的 Animator Controller。");
        if (string.IsNullOrWhiteSpace(animationID) || string.IsNullOrWhiteSpace(idleStateName) ||
            string.Equals(animationID, idleStateName.Trim(), StringComparison.Ordinal))
            return Warn("請提供有效動畫 ID，且不可使用 Idle 名稱作為播放 ID。");
        if (float.IsNaN(timeoutSeconds) || float.IsInfinity(timeoutSeconds) || timeoutSeconds < 1f)
            return Warn("Timeout Seconds 必須是至少 1 秒的有限數值。");

        string layer = targetAnimator.GetLayerName(0) + ".";
        nextIdleHash = Animator.StringToHash(layer + idleStateName.Trim());
        nextStateHash = Animator.StringToHash(layer + animationID);
        if (!targetAnimator.HasState(0, nextIdleHash) || !targetAnimator.HasState(0, nextStateHash))
            return Warn($"找不到待機 State 或動畫 State「{animationID}」。請放在第一層根目錄，名稱需完全一致。");
        foreach (var parameter in targetAnimator.parameters)
        {
            if (parameter.type != AnimatorControllerParameterType.Trigger || parameter.name != animationID) continue;
            nextTriggerHash = parameter.nameHash;
            return true;
        }
        return Warn($"找不到 Trigger「{animationID}」，請確認名稱與大小寫。");
    }

    private bool Warn(string message)
    {
        Debug.LogWarning($"[CenterAnimationPlayer] {message}", this);
        return false;
    }

    private void Update()
    {
        BindService();
        if (!playback.IsPlaying)
        {
            if (resetPending) ResetAnimator();
            return;
        }
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled || targetAnimator.runtimeAnimatorController == null)
        {
            Warn("Animator 已停用或遺失 Controller，取消播放。");
            CancelPlayback();
            return;
        }
        if (Time.unscaledTimeAsDouble >= deadline)
        {
            Warn($"動畫「{playback.AnimationID}」等待逾時，已取消。請檢查 Trigger 轉場與 NotifyFinished 結尾事件。");
            CancelPlayback();
            return;
        }
        if (started) return;

        // 延到 Update 啟動，避免動畫事件內重播時接收到上一輪尚未派發完的事件。
        targetAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        targetAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        ResetAnimator();
        targetAnimator.SetTrigger(triggerHash);
        started = true;
    }

    private void LateUpdate()
    {
        if (!playback.IsPlaying || !started) return;
        if (completionPending)
        {
            Finish(true);
            return;
        }
        // 進入指定 State 才顯示，避免重播時閃出上一段動畫或 Idle 的畫面。
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled) return;
        var state = targetAnimator.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != stateHash)
        {
            if (enteredState)
            {
                Warn($"動畫「{playback.AnimationID}」在完成事件前離開了 State，已取消播放。");
                CancelPlayback();
            }
            return;
        }
        enteredState = true;
        if (state.loop)
        {
            Warn($"動畫「{playback.AnimationID}」開啟了循環，請關閉 Clip 的 Loop Time。");
            CancelPlayback();
            return;
        }
        if (state.normalizedTime >= 1f)
        {
            Warn($"動畫「{playback.AnimationID}」已到結尾但沒有收到 NotifyFinished，已取消播放。");
            CancelPlayback();
            return;
        }
        SetVisible(true);
    }

    /// <summary>在 Clip 結尾加入此 Animation Event；不需填參數，由 Unity 傳入事件來源。</summary>
    public void NotifyFinished(AnimationEvent animationEvent)
    {
        if (!playback.IsPlaying || !started || animationEvent == null || !animationEvent.isFiredByAnimator) return;
        if (animationEvent.animatorStateInfo.fullPathHash != stateHash) return;
        if (animationEvent.animatorStateInfo.loop)
        {
            Warn($"動畫「{playback.AnimationID}」開啟了循環，請關閉 Clip 的 Loop Time。");
            CancelPlayback();
            return;
        }
        // 動畫評估結束後才清理，避免在事件回呼內切換 Animator 狀態。
        completionPending = true;
    }

    /// <summary>停止並隱藏；取消不會被當成播完。</summary>
    public void CancelPlayback() => Finish(false);

    internal void CancelPlayback(long requestID)
    {
        if (playback.IsPlaying && playback.Version == requestID) Finish(false);
    }

    private void Finish(bool completed)
    {
        var callback = playback.Finish(playback.Version);
        started = false;
        completionPending = false;
        resetPending = true;
        SetVisible(false);
        Notify(callback, completed);
    }

    private void ResetAnimator()
    {
        resetPending = false;
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled || targetAnimator.runtimeAnimatorController == null) return;
        foreach (var parameter in targetAnimator.parameters)
            if (parameter.type == AnimatorControllerParameterType.Trigger) targetAnimator.ResetTrigger(parameter.nameHash);
        if (idleHash != 0 && targetAnimator.HasState(0, idleHash))
        {
            targetAnimator.Play(idleHash, 0, 0f);
            targetAnimator.Update(0f);
        }
        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        if (canvasGroup == null) return;
        canvasGroup.alpha = visible ? 1f : 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
    }

    private void Notify(Action<bool> callback, bool completed)
    {
        try { callback?.Invoke(completed); }
        catch (Exception exception) { Debug.LogException(exception, this); }
    }
}

/// <summary>純 C# 單次播放狀態；版本號避免舊指令取消新播放，完成回呼只會被取出一次。</summary>
internal sealed class CenterAnimationPlaybackModel
{
    public long Version { get; private set; }
    public string AnimationID { get; private set; }
    public bool IsPlaying => AnimationID != null;
    private Action<bool> onFinished;

    public Action<bool> Begin(string animationID, Action<bool> callback)
    {
        var previous = onFinished;
        Version++;
        AnimationID = animationID;
        onFinished = callback;
        return previous;
    }

    public Action<bool> Finish(long version)
    {
        if (!IsPlaying || version != Version) return null;
        var callback = onFinished;
        AnimationID = null;
        onFinished = null;
        return callback;
    }
}
