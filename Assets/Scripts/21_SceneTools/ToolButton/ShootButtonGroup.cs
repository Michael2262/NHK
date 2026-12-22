using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Semen 滿值按鈕與本地清單；倒數及開啟階段由 GameStatusService 的 Model 管理。</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(CanvasGroup))]
public class ShootButtonGroup : MonoBehaviour
{
    public static ShootButtonGroup Instance { get; private set; }

    [Serializable]
    public class ButtonAction : ToolButtonGroupDisplayControl.GroupOption
    {
        public string id;
        public FlagConditionalEvent onTimeout = new FlagConditionalEvent();
        // 繼承欄位是第一個選項，其餘選項接續於後；沿用原序列化路徑。
        public List<ToolButtonGroupDisplayControl.GroupOption> options = new List<ToolButtonGroupDisplayControl.GroupOption>();
    }

    [Header("按鈕與次數顯示")]
    [Tooltip("本元件自動監聽並開啟本地清單；Button On Click 留空，功能綁在清單選項。")]
    [SerializeField] private Button shootButton;
    [SerializeField] private TMP_Text shootTimesText;
    [SerializeField, HideInInspector] private List<ButtonAction> groups = new List<ButtonAction>();
    [Tooltip("使用 Tools/NHK/ShootButtonGroup編輯器設定 ID、選項與未開清單逾時事件。留空不指定 ID。")]
    [SerializeField] private string defaultID;
    [Header("滿值閃爍（Button 使用 Color Tint）")]
    [SerializeField] private Color flashColorA = new Color(156f / 255f, 253f / 255f, 1f, 1f);
    [SerializeField] private Color flashColorB = Color.white;
    [Tooltip("主按鈕每秒閃爍次數；清單每個選項閃一次後換下一個，每項時間為 1 / 此數值秒。")]
    [Min(0.1f)] [SerializeField] private float flashFrequency = 4f;
    [Tooltip("從滿值且按鈕顯示完成開始計時；點擊後延續同一份時間。不受 Time Scale 影響。")]
    [Min(0.01f)] [SerializeField] private float flashDuration = 2f;
    [Header("本地倒數")]
    [Tooltip("獨立的文字與背景根物件，不可包含此控制器或主按鈕。")]
    [SerializeField] private GameObject countdownRoot;
    [SerializeField] private TMP_Text countdownText;
    [Header("整體顯示")]
    [SerializeField] private CanvasGroup canvasGroup;
    [Min(0.01f)] [SerializeField] private float fadeInDuration = 0.2f;
    [Min(0f)] [SerializeField] private float fadeOutDuration = 0.1f;

    [Header("本地選單")]
    [Tooltip("點擊後等待幾秒開啟清單，設 0 立即開啟。延遲期間總倒數繼續，到期仍執行未開清單逾時事件。")]
    [Min(0f)] [SerializeField] private float menuOpenDelay = 1.5f;
    [Tooltip("獨立面板，保持物件啟用；不可包含控制器或主按鈕。")]
    [SerializeField] private CanvasGroup optionsCanvasGroup;
    [Tooltip("Project 中的選項 Prefab，根物件掛 ToolButtonGroupItemView 並綁妥 Button、Text 與 Icon。")]
    [SerializeField] private ToolButtonGroupItemView shootButtonPrefab;
    [SerializeField] private RectTransform optionsContent;
    [Header("清單開啟後的倒數位置")]
    [Tooltip("清單內獨立的倒數背景與文字根物件，不可包含整個清單、控制器或主按鈕。")]
    [SerializeField] private GameObject menuCountdownRoot;
    [SerializeField] private TMP_Text menuCountdownText;
    [SerializeField] private List<ToolButtonGroupDisplayControl.IconEntry> icons = new List<ToolButtonGroupDisplayControl.IconEntry>();

    private ButtonAction currentGroup;
    private GameStatusService service;
    private ChoiceCountdownModel model;
    private long session;
    private bool configured, visible, fading, dismissed, countdownVisible = true;
    private bool flashApplied, rootWarning;
    private float visibility, fadeStart, fadeElapsed, fadeDuration, flashElapsed;
    private float optionFlashStartedAt;
    private Color normalTextColor;
    private ColorBlock originalColors;
    private bool optionsConfigured;
    private bool optionsDirty = true, optionsShown;
    private readonly List<SlotBinding> bindings = new List<SlotBinding>();
    private readonly HashSet<string> iconWarnings = new HashSet<string>();
    private sealed class SlotBinding
    {
        public ToolButtonGroupItemView view;
        public ToolButtonGroupDisplayControl.GroupOption option;
    }
    public string CurrentID => currentGroup != null ? currentGroup.id : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstance() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (Instance.gameObject.scene == gameObject.scene)
            {
                Debug.LogError("[ShootButtonGroup] 同一場景存在多個控制器，停用重複元件。", this);
                enabled = false;
                return;
            }
            Instance.Hide();
            Instance.enabled = false;
        }
        Instance = this;
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        configured = shootButton != null && canvasGroup != null && shootButton.transform.IsChildOf(canvasGroup.transform);
        if (!configured) Debug.LogError("[ShootButtonGroup] 請指定 CanvasGroup 階層內的主按鈕。", this);
        if (shootTimesText != null) normalTextColor = shootTimesText.color;
        InitializeOptions();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups)
            if (group != null && !string.IsNullOrWhiteSpace(group.id) && !ids.Add(group.id))
                Debug.LogWarning($"[ShootButtonGroup] ID「{group.id}」重複，使用第一筆。", this);
        SetID(defaultID);
    }

    private void OnEnable()
    {
        if (Instance != this) return;
        service = GameStatusService.Instance;
        model = service != null ? service.ChoiceCountdown : null;
        if (configured) shootButton.onClick.AddListener(HandleClick);
        if (service != null)
        {
            service.Protagonist.OnChanged += Refresh;
            service.OnGameStatusLoaded += ResetLocalRound;
            service.ProgressFlags.OnFlagChanged += HandleFlagChanged;
            service.ProgressFlags.OnVariableChanged += HandleVariableChanged;
        }
        PixelCrushers.UILocalizationManager.languageChanged += HandleLanguageChanged;
        SceneController.OnSceneChanged += ResetLocalRound;
        Refresh();
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        StopFlashing();
        if (shootButton != null) shootButton.onClick.RemoveListener(HandleClick);
        if (service != null)
        {
            service.Protagonist.OnChanged -= Refresh;
            service.OnGameStatusLoaded -= ResetLocalRound;
            service.ProgressFlags.OnFlagChanged -= HandleFlagChanged;
            service.ProgressFlags.OnVariableChanged -= HandleVariableChanged;
        }
        PixelCrushers.UILocalizationManager.languageChanged -= HandleLanguageChanged;
        SceneController.OnSceneChanged -= ResetLocalRound;
        fading = false;
        Render();
    }

    private void OnDestroy()
    {
        foreach (var binding in bindings)
            if (binding.view != null) { binding.view.Unbind(); Destroy(binding.view.gameObject); }
        if (Instance == this) Instance = null;
    }

    private void ResetLocalRound()
    {
        session = 0;
        dismissed = false;
        countdownVisible = true;
        Refresh();
    }

    public void SetID(string id)
    {
        if (Instance != this) return;
        bool hadGroup = currentGroup != null;
        currentGroup = string.IsNullOrWhiteSpace(id) ? null : groups.Find(g => g != null && string.Equals(g.id, id, StringComparison.Ordinal));
        if (currentGroup == null)
        {
            if (!string.IsNullOrWhiteSpace(id)) Debug.LogWarning($"[ShootButtonGroup] 找不到 ID「{id}」，已清除目前 ID。", this);
            StopFlashing();
        }
        else if (!hadGroup && (model == null || !model.Owns(session))) dismissed = false;
        Refresh();
    }

    public void RemoveID() => SetID(null);
    public void removeID() => RemoveID();
    public void Show() => SetVisible(true);
    public void Hide() => SetVisible(false);
    public void show() => Show();
    public void hide() => Hide();
    public void ShowCountdown() { countdownVisible = true; Render(); }
    public void HideCountdown() { countdownVisible = false; Render(); }

    public void SetVisible(bool value)
    {
        if (Instance != this || canvasGroup == null) return;
        // 只取消自己持有的 Shoot 倒數，不影響對話獨立啟動的倒數。
        if (!value) StopFlashing();
        if (visible == value) { Refresh(); return; }
        visible = value;
        fadeStart = visibility;
        fadeElapsed = 0f;
        float duration = value ? Mathf.Max(0.01f, fadeInDuration)
            : Mathf.Min(Mathf.Max(0f, fadeOutDuration), Mathf.Max(0.01f, fadeInDuration) * 0.5f);
        fadeDuration = duration * Mathf.Abs((value ? 1f : 0f) - fadeStart);
        fading = fadeDuration > 0f && isActiveAndEnabled;
        if (!fading) visibility = value ? 1f : 0f;
        Refresh();
    }

    public void StartFlashing()
    {
        if (Instance != this || !isActiveAndEnabled || !IsFull || currentGroup == null || model == null) return;
        if (model.IsActive && !IsLocalRound)
        {
            Debug.LogWarning("[ShootButtonGroup] 共用倒數已由對話使用；請先明確取消，不能覆蓋。", this);
            return;
        }
        model.CancelShoot(session);
        session = 0;
        dismissed = false;
        countdownVisible = true;
        Refresh();
    }

    public void StopFlashing()
    {
        if (Instance != this) return;
        model?.CancelShoot(session);
        dismissed = true;
        RestoreColors();
        Render();
    }

    private bool IsFull => service != null && service.Protagonist.Semen == service.Protagonist.SemenMax;
    private bool IsLocalRound => model != null && model.Owns(session) && model.IsShootPhase;
    private bool IsMenuOpen => IsLocalRound && model.Phase == ChoiceCountdownModel.CountdownPhase.ShootMenu;

    public void Refresh()
    {
        if (Instance != this) return;
        optionsDirty = true;
        if (!IsFull)
        {
            model?.CancelShoot(session);
            dismissed = false;
        }
        if (shootTimesText != null)
        {
            var p = service != null ? service.Protagonist : null;
            shootTimesText.text = p != null ? $"({p.ShootTimes}/{p.ShootTimesMax})" : "(--/--)";
            shootTimesText.color = p != null && p.ShootTimes < 0 ? new Color(1f, 0f, 0f, normalTextColor.a) : normalTextColor;
        }
        Render();
    }

    private void Update()
    {
        if (Instance != this) return;
        if (fading)
        {
            fadeElapsed += Time.unscaledDeltaTime;
            visibility = Mathf.Lerp(fadeStart, visible ? 1f : 0f, fadeElapsed / fadeDuration);
            if (fadeElapsed >= fadeDuration) { fading = false; visibility = visible ? 1f : 0f; }
        }
        if (session != 0 && model != null && !model.Owns(session)) session = 0;
        if (configured && visible && !fading && !dismissed && currentGroup != null && IsFull
            && shootButton.isActiveAndEnabled && model != null && !model.IsActive
            && model.TryStartShoot(flashDuration, out session))
        {
            // 預先鎖住自動重啟；未滿再次集滿或 StartFlashing 才會重新待命。
            dismissed = true;
            countdownVisible = true;
            flashElapsed = 0f;
        }
        flashElapsed += Time.unscaledDeltaTime;
        Render();
    }

    private void LateUpdate()
    {
        if (Instance != this || !IsLocalRound || !model.IsExpired) return;
        FlagConditionalEvent action;
        if (IsMenuOpen)
        {
            ToolButtonGroupDisplayControl.GroupOption selected = null;
            foreach (var option in CurrentOptions())
                if (IsEligible(option)) { selected = option; break; }
            action = ResolveEvent(selected);
            if (!model.TryTakeShootMenuTimeout(session)) return;
            if (selected == null) Debug.LogWarning("[ShootButtonGroup] 清單倒數結束時沒有可用選項，本輪結束但不執行事件。", this);
        }
        else
        {
            action = currentGroup != null ? currentGroup.onTimeout : null;
            if (!model.TryTakeShootTimeout(session)) return;
        }
        // 先結束本輪與關閉 UI，再執行事件，避免同步回呼造成重複提交。
        Render();
        InvokeAction(action);
    }

    private void HandleClick()
    {
        if (!configured || !visible || fading || !isActiveAndEnabled || !IsFull || currentGroup == null || model == null) return;
        if (!optionsConfigured || optionsCanvasGroup == null || optionsContent == null || shootButtonPrefab == null)
        {
            Debug.LogWarning("[ShootButtonGroup] 本地清單未設定完成，請指定面板、Content 與選項 Prefab。", this);
            return;
        }
        if (!model.TryOpenShootMenu(session, Mathf.Max(0f, menuOpenDelay))) return;
        Render();
    }

    private void InvokeAction(FlagConditionalEvent action)
    {
        action?.InvokeWithConditions(id => service != null ? (bool?)service.ProgressFlags.Contains(id) : null);
    }

    private void Render()
    {
        bool local = isActiveAndEnabled && IsLocalRound && !model.IsExpired && IsFull && currentGroup != null;
        bool clickable = configured && visible && !fading && local && model.Phase == ChoiceCountdownModel.CountdownPhase.Shoot;
        if (shootButton != null) shootButton.interactable = clickable;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = visibility * (clickable ? 1f : 0.5f);
            canvasGroup.interactable = visible && isActiveAndEnabled && configured && !fading;
            canvasGroup.blocksRaycasts = visible && isActiveAndEnabled && configured;
        }
        if (clickable && shootButton.transition == Selectable.Transition.ColorTint)
        {
            if (!flashApplied) { originalColors = shootButton.colors; flashApplied = true; }
            var colors = originalColors;
            Color tint = Color.Lerp(flashColorA, flashColorB, 0.5f - 0.5f * Mathf.Cos(flashElapsed * Mathf.Max(0.1f, flashFrequency) * Mathf.PI * 2f));
            colors.normalColor = colors.highlightedColor = colors.pressedColor = colors.selectedColor = tint;
            colors.fadeDuration = 0f;
            shootButton.colors = colors;
        }
        else RestoreColors();
        RenderOptions();
        bool shown = isActiveAndEnabled && visible && countdownVisible && IsLocalRound;
        RenderCountdownDisplay(countdownRoot, countdownText, shown && !IsMenuOpen);
        RenderCountdownDisplay(menuCountdownRoot, menuCountdownText, shown && IsMenuOpen);
    }

    private void RenderCountdownDisplay(GameObject root, TMP_Text text, bool shown)
    {
        if (text != null)
        {
            text.enabled = shown;
            text.text = shown ? Math.Ceiling(model.Remaining).ToString("0") : string.Empty;
        }
        if (root == null && text != null) root = text.gameObject;
        if (root == null) return;
        if (transform.IsChildOf(root.transform) || (shootButton != null && shootButton.transform.IsChildOf(root.transform))
            || (optionsCanvasGroup != null && optionsCanvasGroup.transform.IsChildOf(root.transform)))
        {
            if (!rootWarning) Debug.LogError("[ShootButtonGroup] 倒數 Root 不可包含控制器、主按鈕或整個清單。", this);
            rootWarning = true;
            return;
        }
        if (root.activeSelf != shown) root.SetActive(shown);
    }

    private void InitializeOptions()
    {
        if (optionsCanvasGroup == null) return;
        if (optionsCanvasGroup == canvasGroup || transform.IsChildOf(optionsCanvasGroup.transform)
            || (shootButton != null && shootButton.transform.IsChildOf(optionsCanvasGroup.transform)))
        {
            Debug.LogError("[ShootButtonGroup] 本地面板必須獨立，不可包含控制器或主按鈕。", this);
            optionsCanvasGroup = null;
            return;
        }
        if (optionsContent == null || !optionsContent.IsChildOf(optionsCanvasGroup.transform))
            Debug.LogError("[ShootButtonGroup] 請指定本地面板內的 Options Content，並設定 Layout。", this);
        else if (shootButtonPrefab == null || !shootButtonPrefab.IsConfigured || !shootButtonPrefab.enabled
            || shootButtonPrefab.transform.parent != null || shootButtonPrefab.gameObject.scene.IsValid())
            Debug.LogError("[ShootButtonGroup] 請指定 Project 內已完成 Button、Text、Icon 綁定的選項 Prefab。", this);
        else optionsConfigured = true;
        optionsCanvasGroup.alpha = 0f;
        optionsCanvasGroup.interactable = optionsCanvasGroup.blocksRaycasts = false;
    }

    private IEnumerable<ToolButtonGroupDisplayControl.GroupOption> CurrentOptions()
    {
        if (currentGroup == null) yield break;
        yield return currentGroup;
        if (currentGroup.options == null) yield break;
        foreach (var option in currentGroup.options)
            if (option != null) yield return option;
    }

    private bool Evaluate(ProgressFlagDefinition flag, bool invert)
    {
        if (flag == null) return true;
        if (service == null) return false;
        bool value = service.ProgressFlags.Contains(flag.FlagID);
        return invert ? !value : value;
    }

    private bool IsVisible(ToolButtonGroupDisplayControl.GroupOption option)
    {
        bool any = option.visibilityMatchMode == ToolButtonGroupDisplayControl.VisibilityMatchMode.Or;
        bool hasCondition = false;
        if (option.visibilityFlag != null)
        {
            hasCondition = true;
            bool matches = Evaluate(option.visibilityFlag, option.invertVisibility);
            if (matches == any) return any;
        }
        if (option.additionalVisibilityConditions != null)
            foreach (var condition in option.additionalVisibilityConditions)
            {
                if (condition == null || condition.flag == null) continue;
                hasCondition = true;
                bool matches = Evaluate(condition.flag, condition.invert);
                if (matches == any) return any;
            }
        return !hasCondition || !any;
    }

    private bool IsEligible(ToolButtonGroupDisplayControl.GroupOption option) => option != null
        && IsVisible(option) && Evaluate(option.interactableFlag, option.invertInteractable);
    private bool IsNg(ToolButtonGroupDisplayControl.GroupOption option) => option.iconName == "Ng"
        || (option.ngFlag != null && Evaluate(option.ngFlag, option.invertNgFlag));
    private FlagConditionalEvent ResolveEvent(ToolButtonGroupDisplayControl.GroupOption option) => option == null
        ? null : option.useNgClickEvent && IsNg(option) ? option.onNgClick : option.onClick;

    private void HandleFlagChanged(string id, bool value) => Refresh();
    private void HandleVariableChanged(string id, int value) => Refresh();
    private void HandleLanguageChanged(string language) => Refresh();

    private void RenderOptions()
    {
        bool shown = IsMenuOpen && visible && isActiveAndEnabled && IsFull && currentGroup != null
            && optionsConfigured && optionsCanvasGroup != null && optionsContent != null;
        bool canSelect = shown && !fading && !model.IsExpired;
        bool restartFlashing = shown != optionsShown;
        if (optionsCanvasGroup != null)
        {
            optionsCanvasGroup.alpha = shown ? 1f : 0f;
            optionsCanvasGroup.interactable = canSelect;
            optionsCanvasGroup.blocksRaycasts = shown;
        }
        if (optionsDirty || shown != optionsShown)
        {
            optionsDirty = false;
            optionsShown = shown;
            bindings.RemoveAll(binding => binding.view == null);
            var choices = new List<ToolButtonGroupDisplayControl.GroupOption>();
            if (shown)
                foreach (var option in CurrentOptions())
                    if (IsVisible(option)) choices.Add(option);
            while (bindings.Count < choices.Count)
            {
                var view = Instantiate(shootButtonPrefab, optionsContent, false);
                // 讓選項貼齊清單平面，避免沿用 Prefab 的 Z 偏移。
                var position = view.transform.localPosition;
                position.z = 0f;
                view.transform.localPosition = position;
                view.name = shootButtonPrefab.name + "_" + (bindings.Count + 1);
                view.Hide();
                var binding = new SlotBinding { view = view };
                bindings.Add(binding);
                view.Bind(() => HandleOptionClick(binding));
            }
            for (int i = 0; i < bindings.Count; i++)
            {
                var binding = bindings[i];
                var nextOption = i < choices.Count ? choices[i] : null;
                if (!ReferenceEquals(binding.option, nextOption)) restartFlashing = true;
                binding.option = nextOption;
                if (binding.option == null) { binding.view.Hide(); continue; }
                binding.view.transform.SetAsLastSibling();
                bool ng = IsNg(binding.option);
                binding.view.Present(Localize(binding.option.textKey), IsEligible(binding.option),
                    ResolveIcon(ng ? "Ng" : binding.option.iconName), ng);
            }
            if (shown) LayoutRebuilder.MarkLayoutForRebuild(optionsContent);
        }
        // 開啟或選項清單變更時從第一項開始；一般數值與語言刷新不重啟動畫。
        if (restartFlashing) optionFlashStartedAt = Time.unscaledTime;
        int count = 0;
        foreach (var binding in bindings)
            if (binding.view != null && binding.option != null && binding.view.isActiveAndEnabled) count++;
        float cycle = Mathf.Max(0f, Time.unscaledTime - optionFlashStartedAt) * Mathf.Max(0.1f, flashFrequency);
        int activeIndex = count > 0 ? Mathf.FloorToInt(cycle % count) : -1;
        float progress = cycle - Mathf.Floor(cycle);
        Color tint = Color.Lerp(flashColorA, flashColorB, 0.5f - 0.5f * Mathf.Cos(progress * Mathf.PI * 2f));
        int visibleIndex = 0;
        foreach (var binding in bindings)
        {
            if (binding.view == null) { optionsDirty = true; continue; }
            bool participates = binding.option != null && binding.view.isActiveAndEnabled;
            // 同時只有輪到的選項閃爍，其餘立即恢復背景色；隱藏選項不占輪次。
            if (canSelect && participates && visibleIndex == activeIndex) binding.view.SetBackgroundFlash(tint);
            else binding.view.StopBackgroundFlash();
            if (participates) visibleIndex++;
        }
    }

    private void HandleOptionClick(SlotBinding binding)
    {
        if (!IsMenuOpen || !visible || fading || !isActiveAndEnabled || !IsFull
            || binding.view == null || !binding.view.isActiveAndEnabled
            || optionsCanvasGroup == null || !optionsCanvasGroup.interactable
            || !binding.view.Button.isActiveAndEnabled || !binding.view.Button.IsInteractable()) return;
        if (!IsEligible(binding.option)) { Refresh(); return; }
        var action = ResolveEvent(binding.option);
        if (!model.TryCompleteShootMenu(session)) return;
        Render();
        InvokeAction(action);
    }

    private string Localize(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;
        string text = PixelCrushers.DialogueSystem.DialogueManager.GetLocalizedText(key);
        if (!string.IsNullOrEmpty(text)) return text;
        Debug.LogWarning($"[ShootButtonGroup] Text Table 找不到 Key: {key}", this);
        return key;
    }

    private Sprite ResolveIcon(string name)
    {
        // Null 是刻意不顯示一般圖示；NG 狀態會先改以 Ng 名稱查找。
        if (string.Equals(name, "Null", StringComparison.Ordinal)) return null;
        foreach (var icon in icons)
            if (icon != null && icon.name == name && icon.sprite != null) return icon.sprite;
        if (iconWarnings.Add(name ?? string.Empty))
            Debug.LogWarning($"[ShootButtonGroup] Icon「{name}」不存在或未指定 Sprite。", this);
        return null;
    }

    private void RestoreColors()
    {
        if (!flashApplied) return;
        if (shootButton != null) shootButton.colors = originalColors;
        flashApplied = false;
    }
}
