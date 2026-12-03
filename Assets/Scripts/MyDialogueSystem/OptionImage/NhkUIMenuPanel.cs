using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PixelCrushers.DialogueSystem
{
    /// <summary>
    /// 自動產生選項時，依節點的 Button Style 選擇完整模板。
    /// 原生流程繼續負責文字、點擊、可用狀態、編號、導覽與關閉時的回收。
    /// </summary>
    [AddComponentMenu("Pixel Crushers/Dialogue System/UI/Standard UI/Dialogue/Nhk UI Menu Panel")]
    public class NhkUIMenuPanel : StandardUIMenuPanel
    {
        public const string RightClickSelectField = "Right Click Select";
        private int responsesAssignedFrame = -1;
        private Response[] currentResponses = new Response[0];
        private string choiceMenuKey;
        private long choiceSession, choiceConversation;
        private bool responseSubmitted;
        private bool submitting;
        private ChoiceCountdownModel ChoiceModel => GameStatusService.Instance != null ? GameStatusService.Instance.ChoiceCountdown : null;

        [Serializable]
        public class ButtonPrefabStyle
        {
            [Tooltip("對話選項 Button Style 欄位填入的 ID，區分大小寫。")]
            public string id;

            [Tooltip("完整按鈕模板的根物件須同時有 Button 與 NhkUIResponseButton（或 StandardUIResponseButton）。")]
            public StandardUIResponseButton prefab;
        }

        [SerializeField, Tooltip("選項節點的樣式欄位名稱。未填 ID 或查不到時使用原本的 Button Template。")]
        private string buttonStyleFieldName = "Button Style";

        [SerializeField, Tooltip("樣式 ID 對應完整 Button Prefab。僅適用 Auto-Created Buttons；固定位置的 Buttons 維持原生處理。")]
        private List<ButtonPrefabStyle> buttonPrefabStyles = new List<ButtonPrefabStyle>();

        private Queue<StandardUIResponseButton> pendingTemplates;
        private readonly Dictionary<GameObject, StandardUIResponseButton> instanceTemplates =
            new Dictionary<GameObject, StandardUIResponseButton>();
        private readonly HashSet<string> warnings = new HashSet<string>();

        public override void Awake()
        {
            base.Awake();
            // 也允許使用場景內的模板；只有場景物件需要先隱藏，不修改 Prefab 資產。
            if (buttonPrefabStyles == null) return;
            foreach (var style in buttonPrefabStyles)
            {
                if (style != null && IsValidTemplate(style.prefab) && style.prefab.gameObject.scene.IsValid())
                    style.prefab.gameObject.SetActive(false);
            }
        }

        protected override void SetResponseButtons(Response[] responses, Transform target)
        {
            FinishCountdown();
            currentResponses = responses ?? new Response[0];
            choiceMenuKey = Guid.NewGuid().ToString("N");
            choiceSession = 0;
            responseSubmitted = false;
            var nhkUI = dialogueUI as NhkDialogueUI;
            choiceConversation = nhkUI != null ? nhkUI.ChoiceConversationId : 0;
            nhkUI?.RegisterChoiceMenu(this);
            responsesAssignedFrame = Time.frameCount;
            // 原生實作以 buttons != null 作為產生模板按鈕的前提。
            if (buttons == null) buttons = new StandardUIResponseButton[0];
            var previousTemplates = pendingTemplates;
            pendingTemplates = new Queue<StandardUIResponseButton>();
            if (responses != null && buttonTemplate != null && buttonTemplateHolder != null)
            {
                foreach (var response in responses)
                {
                    // 原生先處理指定位置的選項，之後才依序生成未指定位置的選項。
                    if (response != null && response.formattedText != null &&
                        response.formattedText.position == FormattedText.NoAssignedPosition)
                        pendingTemplates.Enqueue(ResolveTemplate(response));
                }
            }
            try
            {
                base.SetResponseButtons(responses, target);
                AttachCountdown();
            }
            finally
            {
                pendingTemplates = previousTemplates;
            }
        }

        protected override void OnHidden()
        {
            FinishCountdown();
            responsesAssignedFrame = -1;
            currentResponses = new Response[0];
            choiceMenuKey = null;
            base.OnHidden();
        }

        public override void HideResponses()
        {
            FinishCountdown();
            responsesAssignedFrame = -1;
            base.HideResponses();
        }

        protected override void OnDisable()
        {
            FinishCountdown();
            responsesAssignedFrame = -1;
            base.OnDisable();
        }

        // 接管時保留原生按鈕流程，但不讓原生 Timer 再選一次。
        public override void StartTimer(float timeout, Action timeoutHandler)
        {
            var model = ChoiceModel;
            if (model != null && model.MenuRequested && model.ConversationId == choiceConversation
                && (model.MenuKey == null || model.MenuKey == choiceMenuKey))
            {
                base.StopTimer();
                return;
            }
            base.StartTimer(timeout, timeoutHandler);
        }

        internal void AttachCountdown()
        {
            // 原生先建立按鈕才啟用面板，因此這裡不可要求 activeInHierarchy。
            if (responsesAssignedFrame < 0 || responseSubmitted || submitting) return;
            var model = ChoiceModel;
            if (model != null && model.TryBindMenu(choiceConversation, choiceMenuKey, out long run))
            {
                choiceSession = run;
                base.StopTimer();
            }
        }

        private void FinishCountdown()
        {
            ChoiceModel?.TryCompleteMenu(choiceSession, choiceMenuKey);
            choiceSession = 0;
        }

        internal bool AcceptResponse(Response response)
        {
            if (Array.IndexOf(currentResponses, response) < 0) return true;
            if (responseSubmitted || responsesAssignedFrame < 0) return false;
            AttachCountdown();
            responseSubmitted = true;
            // 先完成本輪，再交給節點 Script / Sequence；它們可以立即開始下一輪。
            FinishCountdown();
            return true;
        }

        protected override void Update()
        {
            base.Update();
            AttachCountdown();
            // 建立當幀不提交，避免同一個輸入或到期狀態穿透到下一組。
            if (responseSubmitted || responsesAssignedFrame < 0 || responsesAssignedFrame == Time.frameCount ||
                panelState != PanelState.Open || !hasFocus || topPanel != this || s_isInputDisabled ||
                !InputDeviceManager.isInputAllowed || !UIButtonKeyTrigger.monitorInput) return;

            var model = ChoiceModel;
            if (model != null && model.OwnsMenu(choiceSession, choiceMenuKey) && model.IsExpired)
            {
                var selected = FindChoice(true) ?? FindChoice(false);
                if (!model.TryCompleteMenu(choiceSession, choiceMenuKey)) return;
                if (selected != null) Submit(selected);
                else Debug.LogWarning("[NhkUIMenuPanel] 倒數到期但沒有可用選項，本輪不提交，也不重複嘗試。", this);
                return;
            }
            if (!InputDeviceManager.DefaultGetMouseButtonDown(1)) return;
            // 右鍵只選勾選項，不套用逾時的第一項備援。
            var rightClickChoice = FindChoice(true);
            if (rightClickChoice != null) Submit(rightClickChoice);
        }

        private StandardUIResponseButton FindChoice(bool markedOnly)
        {
            // 使用實際 Response 順位，不讓固定位置、樣式池或回收順序改變預設項。
            foreach (var response in currentResponses)
            {
                if (response == null || !response.enabled || response.destinationEntry == null) continue;
                if (markedOnly && !Field.LookupBool(response.destinationEntry.fields, RightClickSelectField)) continue;
                foreach (var candidate in buttons)
                    if (IsEligible(candidate, response)) return candidate;
                foreach (var instance in instantiatedButtons)
                {
                    var candidate = instance != null ? instance.GetComponent<StandardUIResponseButton>() : null;
                    if (IsEligible(candidate, response)) return candidate;
                }
            }
            return null;
        }

        private static bool IsEligible(StandardUIResponseButton candidate, Response response)
        {
            return candidate != null && candidate.response == response && candidate.isVisible && candidate.isClickable
                && candidate.button != null && candidate.button.isActiveAndEnabled && candidate.button.IsInteractable();
        }

        private void Submit(StandardUIResponseButton responseButton)
        {
            // 提交期間不讓按鈕自訂回呼把新本輪綁回即將消失的選單。
            submitting = true;
            try { responseButton.button.OnSubmit(new UnityEngine.EventSystems.BaseEventData(eventSystem)); }
            finally { submitting = false; }
        }

        private StandardUIResponseButton ResolveTemplate(Response response)
        {
            string id = response.destinationEntry != null && !string.IsNullOrEmpty(buttonStyleFieldName)
                ? Field.LookupValue(response.destinationEntry.fields, buttonStyleFieldName) : null;
            if (string.IsNullOrWhiteSpace(id)) return buttonTemplate;
            if (buttonPrefabStyles != null)
            {
                foreach (var style in buttonPrefabStyles)
                {
                    if (style == null || !string.Equals(style.id, id, StringComparison.Ordinal)) continue;
                    if (IsValidTemplate(style.prefab)) return style.prefab;
                    WarnOnce(id, "樣式 '" + id + "' 的模板無效：根物件需要 Button，且 Response Button 的 Button 引用須指向根物件。改用預設模板。");
                    return buttonTemplate;
                }
            }
            WarnOnce(id, "找不到 Button Style '" + id + "' 的完整模板，改用預設 Button Template。");
            return buttonTemplate;
        }

        private static bool IsValidTemplate(StandardUIResponseButton template)
        {
            if (template == null) return false;
            var rootButton = template.GetComponent<Button>();
            return rootButton != null && (template.button == null || template.button == rootButton);
        }

        private void WarnOnce(string id, string message)
        {
            if (warnings.Add(id)) Debug.LogWarning("[NhkUIMenuPanel] " + message, this);
        }

        protected override GameObject InstantiateButton()
        {
            var template = pendingTemplates != null && pendingTemplates.Count > 0
                ? pendingTemplates.Dequeue() : buttonTemplate;
            if (!IsValidTemplate(template))
            {
                WarnOnce("__default", "預設 Button Template 無效，請指定根物件有 Button 的完整按鈕模板。");
                return null;
            }

            // 原生回收池混放各種樣式，取出時按來源模板比對，避免取消樣式被一般選項誤用。
            for (int i = instantiatedButtonPool.Count - 1; i >= 0; i--)
            {
                var candidate = instantiatedButtonPool[i];
                if (candidate == null)
                {
                    instantiatedButtonPool.RemoveAt(i);
                    if (!ReferenceEquals(candidate, null)) instanceTemplates.Remove(candidate);
                    continue;
                }
                if (!instanceTemplates.TryGetValue(candidate, out var source) || source != template) continue;
                instantiatedButtonPool.RemoveAt(i);
                candidate.GetComponent<StandardUIResponseButton>().Reset();
                return candidate;
            }

            var instance = Instantiate(template.gameObject, buttonTemplateHolder.transform, false);
            instanceTemplates.Add(instance, template);
            return instance;
        }
    }
}
