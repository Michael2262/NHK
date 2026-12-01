using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 由 Event Trigger 傳入按下、放開事件；按下立即通知，按滿指定秒數再通知一次。
/// 請掛在接收輸入的按鈕上，進度 Image 使用獨立的子物件或其他物件。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(EventTrigger))]
public class ButtonHoldTrigger : MonoBehaviour
{
    [Header("長按設定")]
    [Tooltip("持續按住多少秒後觸發成功，不需要放開。每次按下時固定本輪秒數。")]
    [Min(0.01f)] [SerializeField] private float holdDuration = 1f;
    [Tooltip("勾選後使用實際時間，不受 Time.timeScale 影響。")]
    [SerializeField] private bool useUnscaledTime = true;

    [Header("進度門檻事件")]
    [Tooltip("達到或超過此百分比時觸發一次；每次按下時固定本輪門檻。0 表示按下後，100 表示完成前。")]
    [Range(0f, 100f)] [SerializeField] private float progressThresholdPercent = 50f;
    [Tooltip("每次長按最多觸發一次；不需要綁定進度圖片。")]
    [SerializeField] private UnityEvent onProgressThresholdReached = new UnityEvent();

    [Header("進度圖片（可留空）")]
    [Tooltip("請指定獨立 Image，不可使用按鈕本身或父物件。自動設為由左到右填滿；放開或成功後隱藏。")]
    [SerializeField] private Image progressImage;

    [Header("完成提示")]
    [Tooltip("長按成功時顯示文字並播放音效，提示文字於 0.2 秒後隱藏。")]
    [SerializeField] private bool showCompletionFeedback;
    [Tooltip("指定獨立的 TMP 文字，保持物件啟用，不要放在進度圖片底下，也不要掛 LocalizeUI。")]
    [SerializeField] private TMP_Text completionText;
    [Tooltip("成功文字的 Text Table key，留空不顯示文字。")]
    [SerializeField] private string completionTextKey = "Result.Success";
    [Tooltip("AudioManager 的音效 Key，留空不播放。")]
    [SerializeField] private string successSoundKey = "action_success";

    [Header("事件")]
    [Tooltip("有效按下的瞬間觸發一次。")]
    [SerializeField] private UnityEvent onPressed = new UnityEvent();
    [Tooltip("按滿指定秒數時立即觸發一次；繼續按住不會重複觸發。")]
    [SerializeField] private UnityEvent onHoldCompleted = new UnityEvent();
    [Tooltip("有效長按在未完成時放開，觸發一次。離開、停用或 CancelPress 只取消，不觸發此事件。")]
    [SerializeField] private UnityEvent onHoldUncompleted = new UnityEvent();

    public UnityEvent OnPressed => onPressed;
    public UnityEvent OnHoldCompleted => onHoldCompleted;
    public UnityEvent OnProgressThresholdReached => onProgressThresholdReached;
    public UnityEvent OnHoldUncompleted => onHoldUncompleted;

    private readonly HoldState state = new HoldState();
    private Selectable selectable;
    private Image fillImage;
    private bool currentUseUnscaledTime;
    private const double FeedbackSeconds = 0.2d;
    private double hideFeedbackAt;

    private bool CanReceiveInput => isActiveAndEnabled &&
        (selectable == null || (selectable.isActiveAndEnabled && selectable.IsInteractable()));
    private double CurrentTime => currentUseUnscaledTime ? Time.unscaledTimeAsDouble : Time.timeAsDouble;

    private void Awake()
    {
        selectable = GetComponent<Selectable>();
        if (completionText != null) completionText.raycastTarget = false;
        if (progressImage == null) return;
        if (transform.IsChildOf(progressImage.transform))
        {
            Debug.LogWarning("[ButtonHoldTrigger] 進度 Image 不可放在按鈕本身或父物件，請改用獨立子物件；本次不顯示進度條。", this);
            return;
        }

        fillImage = progressImage;
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImage.raycastTarget = false;
        fillImage.enabled = true;
    }

    private void OnEnable()
    {
        CancelPress();
        HideFeedback();
    }

    private void OnDisable()
    {
        CancelPress();
        HideFeedback();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) CancelPress();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) CancelPress();
    }

    /// <summary>綁到 Event Trigger 的 Pointer Down，選擇 Dynamic BaseEventData 版本。</summary>
    public void HandlePointerDown(BaseEventData data)
    {
        if (!CanReceiveInput || !(data is PointerEventData pointer) ||
            pointer.button != PointerEventData.InputButton.Left || state.IsPressed) return;

        currentUseUnscaledTime = useUnscaledTime;
        double now = CurrentTime;
        if (!state.Begin(pointer.pointerId, now, holdDuration, progressThresholdPercent)) return;
        ulong pressVersion = state.PressVersion;
        RenderProgress();
        // 顯示 Image 的 OnEnable 回呼可能取消本輪或停用按鈕。
        if (!CanReceiveInput || !state.IsCurrentPress(pressVersion)) return;
        onPressed.Invoke();
        // 0% 門檻在 OnPressed 之後觸發；回呼若已取消本輪則不再通知。
        NotifyProgressThreshold(now, pressVersion);
    }

    /// <summary>綁到 Pointer Up；只接受開始本輪長按的指標，其他手指不會打斷。</summary>
    public void HandlePointerUp(BaseEventData data)
    {
        if (!(data is PointerEventData pointer) || pointer.button != PointerEventData.InputButton.Left ||
            !state.Matches(pointer.pointerId)) return;

        if (!CanReceiveInput)
        {
            CancelPress();
            return;
        }

        // 使用放開當下的時間，先補發門檻事件，再判斷完成或未完成。
        double now = CurrentTime;
        ulong pressVersion = state.PressVersion;
        if (!NotifyProgressThreshold(now, pressVersion)) return;
        bool completed = state.TryComplete(now);
        bool uncompleted = !state.IsCompleted;
        CancelPress();
        if (!CanReceiveInput || state.PressVersion != pressVersion) return;
        if (completed) NotifyCompleted();
        else if (uncompleted) onHoldUncompleted.Invoke();
    }

    /// <summary>可選綁到 Pointer Exit：指標離開按鈕範圍時取消本輪。</summary>
    public void HandlePointerExit(BaseEventData data)
    {
        if (data is PointerEventData pointer && state.Matches(pointer.pointerId)) CancelPress();
    }

    /// <summary>外部可透過 UnityEvent 取消長按，取消不觸發成功事件。</summary>
    public void CancelPress()
    {
        state.Reset();
        RenderProgress();
    }

    private void Update()
    {
        // 提示使用實際時間，放開或取消長按後仍須繼續計時。
        if (hideFeedbackAt > 0d && Time.unscaledTimeAsDouble >= hideFeedbackAt) HideFeedback();
        if (!state.IsPressed) return;
        if (!CanReceiveInput)
        {
            CancelPress();
            return;
        }

        double now = CurrentTime;
        ulong pressVersion = state.PressVersion;
        if (!NotifyProgressThreshold(now, pressVersion)) return;
        bool completed = state.TryComplete(now);
        // 先標記完成並隱藏圖片，再通知外部，避免回呼重複觸發。
        RenderProgress();
        if (completed && CanReceiveInput && state.IsCurrentPress(pressVersion) && state.IsCompleted)
            NotifyCompleted();
    }

    private bool NotifyProgressThreshold(double now, ulong pressVersion)
    {
        if (!CanReceiveInput || !state.IsCurrentPress(pressVersion)) return false;
        // Model 先標記已觸發，避免事件回呼再次檢查時重複通知。
        if (state.TryReachProgressThreshold(now)) onProgressThresholdReached.Invoke();
        // 事件可以取消、停用或重新開始長按，舊流程不能繼續處理新一輪。
        return CanReceiveInput && state.IsCurrentPress(pressVersion);
    }

    private void NotifyCompleted()
    {
        // 先顯示提示並播放音效，完成事件可立即停用按鈕或切換畫面。
        if (showCompletionFeedback)
        {
            if (completionText != null && !string.IsNullOrWhiteSpace(completionTextKey))
            {
                completionText.text = Localize(completionTextKey);
                completionText.enabled = true;
                hideFeedbackAt = Time.unscaledTimeAsDouble + FeedbackSeconds;
            }
            if (!string.IsNullOrWhiteSpace(successSoundKey) && AudioManager.Instance != null)
                AudioManager.Instance.PlaySound(successSoundKey);
        }
        onHoldCompleted.Invoke();
    }

    private void HideFeedback()
    {
        hideFeedbackAt = 0d;
        if (completionText != null) completionText.enabled = false;
    }

    private string Localize(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        string text = PixelCrushers.DialogueSystem.DialogueManager.GetLocalizedText(key);
        if (!string.IsNullOrEmpty(text)) return text;
        Debug.LogWarning($"[ButtonHoldTrigger] Text Table 找不到 Key：{key}", this);
        return key;
    }

    private void RenderProgress()
    {
        if (fillImage == null) return;
        bool visible = state.IsPressed && !state.IsCompleted;
        fillImage.fillAmount = visible ? (float)state.Progress(CurrentTime) : 0f;
        if (fillImage.gameObject.activeSelf != visible) fillImage.gameObject.SetActive(visible);
    }

    /// <summary>單次長按的純 C# 狀態；由 UI 傳入時間，不讀取 Unity 輸入或修改遊戲資料。</summary>
    private sealed class HoldState
    {
        public bool IsPressed { get; private set; }
        public bool IsCompleted { get; private set; }
        public ulong PressVersion { get; private set; }
        private int pointerID;
        private double startedAt;
        private double duration;
        private double progressThreshold;
        private bool progressThresholdReached;

        public bool Begin(int id, double now, double seconds, double thresholdPercent)
        {
            if (IsPressed) return false;
            pointerID = id;
            startedAt = now;
            duration = double.IsNaN(seconds) || double.IsInfinity(seconds) ? 1d : Math.Max(0.01d, seconds);
            progressThreshold = double.IsNaN(thresholdPercent) || double.IsInfinity(thresholdPercent)
                ? 0.5d : Math.Max(0d, Math.Min(100d, thresholdPercent)) / 100d;
            progressThresholdReached = false;
            PressVersion++;
            IsPressed = true;
            IsCompleted = false;
            return true;
        }

        public bool Matches(int id) => IsPressed && pointerID == id;
        public bool IsCurrentPress(ulong version) => IsPressed && PressVersion == version;

        public double Progress(double now)
            => IsPressed ? Math.Max(0d, Math.Min(1d, (now - startedAt) / duration)) : 0d;

        public bool TryReachProgressThreshold(double now)
        {
            if (!IsPressed || IsCompleted || progressThresholdReached || Progress(now) < progressThreshold)
                return false;
            progressThresholdReached = true;
            return true;
        }

        public bool TryComplete(double now)
        {
            if (!IsPressed || IsCompleted || now - startedAt < duration) return false;
            IsCompleted = true;
            return true;
        }

        public void Reset()
        {
            IsPressed = false;
            IsCompleted = false;
            progressThresholdReached = false;
        }
    }
}
