// Copyright (c) NHK Project. All rights reserved.
// 繼承 StandardDialogueUI，實現「逐條控制」選項的顯示與可用性。
// 每個選項節點可以有兩組獨立條件：
//
//   | 欄位                        | 角色                                   |
//   |-----------------------------|----------------------------------------|
//   | 原生 Conditions             | 出現條件：不符 → 隱藏（預設行為）      |
//   | Enable Conditions（自訂）   | 可用條件：不符 → 淡灰色不可點（#A2A2A2） |
//
//   | 出現條件 | 可用條件           | 結果               |
//   |----------|--------------------|--------------------|
//   | 符合     | 符合（或欄位空白） | 顯示、可點         |
//   | 符合     | 不符               | 顯示、灰顯不可點   |
//   | 不符     | （不管）           | 隱藏               |
//
//   Enable Conditions 填 Lua 運算式（寫法與 Conditions 欄位相同），
//   例如 Variable["Trust"] >= 30；填 false 則永遠灰顯（舊 Ghost 行為）。
//
//   另保留舊欄位 "Show Invalid"（Boolean）：true = Conditions 不符時灰顯而非隱藏，
//   供既有節點沿用；新節點建議一律改用 Enable Conditions。
//
// 使用方式：
//   1. Dialogue Manager → Input Settings → 勾選 Include Invalid Entries
//   2. Em Tag for Invalid Entries 設為 [em4]
//   3. Dialogue Database → Templates → Dialogue Entries 新增 Text 欄位
//      "Enable Conditions"（勾 Main）；舊 Boolean 欄位 "Show Invalid" 照舊
//   4. 將 Dialogue Manager 上的 StandardDialogueUI 替換為此腳本
//   5. 選項節點上：Conditions 填出現條件（可空白 = 永遠出現），
//      Enable Conditions 填可用條件（可空白 = 永遠可用）

using System.Collections.Generic;
using UnityEngine;
using PixelCrushers.DialogueSystem;
using PixelCrushers.DialogueSystem.SequencerCommands;

namespace PixelCrushers.DialogueSystem
{
    [AddComponentMenu("Pixel Crushers/Dialogue System/UI/Nhk Dialogue UI")]
    public class NhkDialogueUI : StandardDialogueUI
    {
        [Header("Selective Invalid Response Settings")]
        [Tooltip("Dialogue Entry 自訂欄位名稱，Boolean 類型。True = Conditions 不符時灰顯；False = 不符時隱藏。（舊欄位，新節點建議改用 Enable Conditions）")]
        [SerializeField] private string showInvalidFieldName = "Show Invalid";

        [Tooltip("Dialogue Entry 自訂欄位名稱，Text 類型，填 Lua 運算式。空白 = 永遠可用；運算式為 false 時該選項灰顯不可點。")]
        [SerializeField] private string enableConditionsFieldName = "Enable Conditions";

        // ===================== Queue 對話無縫交接 =====================
        //
        // Dialogue System 結束一段對話時，會先呼叫 Dialogue UI.Close()，
        // 逐一關閉 Subtitle / Menu Panel，之後才發出 conversationEnded。
        // StoryManager 的 Queue 若等到 conversationEnded 才保護面板，已經太遲。
        //
        // 因此 StoryManager 在 A 還在播放時預先準備「只吞掉下一次 Close」。
        // A 結束後 UI 維持原狀；B 第一句若使用同一字幕板，只更新內容；
        // 若使用不同字幕板，交回 StandardUISubtitleControls 正常切板。
        internal long ChoiceConversationId { get; private set; }
        private NhkUIMenuPanel choiceMenu;
        private ChoiceCountdownModel ChoiceModel => GameStatusService.Instance != null ? GameStatusService.Instance.ChoiceCountdown : null;

        internal void RegisterChoiceMenu(NhkUIMenuPanel panel) => choiceMenu = panel;
        internal void AttachChoiceMenu() { if (choiceMenu != null) choiceMenu.AttachCountdown(); }

        public override void OnClick(object data)
        {
            if (data is Response response && choiceMenu != null && !choiceMenu.AcceptResponse(response)) return;
            base.OnClick(data);
        }

        private void EndChoiceConversation()
        {
            ChoiceModel?.EndConversation(ChoiceConversationId);
            ChoiceConversationId = 0;
            choiceMenu = null;
        }

        public override void OnDisable()
        {
            ClearTimedSubtitle();
            EndChoiceConversation();
            base.OnDisable();
        }

        private bool _suppressNextCloseForQueuedHandoff;
        private bool _queuedHandoffCloseWasSuppressed;

        /// <summary>準備吞掉下一次由「對話結束」引發的 Close。</summary>
        public void PrepareQueuedHandoff()
        {
            _suppressNextCloseForQueuedHandoff = true;
        }

        /// <summary>
        /// 取消待命的 Queue 交接。若上一段對話的 Close 已被吞掉，
        /// 代表已沒有下一段可接力，此時補做正常關閉，避免 UI 永久卡住。
        /// </summary>
        public void CancelQueuedHandoff()
        {
            _suppressNextCloseForQueuedHandoff = false;

            if (!_queuedHandoffCloseWasSuppressed) return;

            _queuedHandoffCloseWasSuppressed = false;
            if (isOpen) base.Close();
        }

        public override void Open()
        {
            choiceMenu = null;
            ChoiceConversationId = ChoiceModel != null ? ChoiceModel.OpenConversation() : 0;
            NhkUISubtitlePanel.ResetHiddenPanels();
            // 新對話進入 Open 就代表上一次交接已成功。
            // 放在 StartConversation 的 UI.Open 階段清除，可正確處理「啟動後立即結束」的極短對話：
            // 若它後面還有一段 Queue，隨後的 Close 會再正確留下新的抑止記號。
            _queuedHandoffCloseWasSuppressed = false;
            base.Open();
        }

        public override void Close()
        {
            ClearTimedSubtitle();
            // Queue 即使保留畫面，也不可繼承上一段的倒數或接管要求。
            EndChoiceConversation();
            // 即使 Queue 交接保留畫面，也不能把上一段的還原記錄帶進下一段。
            NhkUISubtitlePanel.ResetHiddenPanels();
            // 在 Queue 的下一段啟動前清除兩種等待模式，即使這次 Close 被無縫交接吞掉。
            NhkAutoDialogueBridge.Find()?.DisableWaitModes();
            if (_suppressNextCloseForQueuedHandoff)
            {
                _suppressNextCloseForQueuedHandoff = false; // 一次性，只吞這次 Close
                _queuedHandoffCloseWasSuppressed = true;
                return;
            }

            _queuedHandoffCloseWasSuppressed = false;
            base.Close();
        }

        // 原生順序為 ShowSubtitle → SetupContinueButton → PlaySequence。
        // 預先關閉當句按鈕，避免它隨父面板啟用，也避免排入幀末顯示。正式鎖仍由指令持有。
        private Subtitle timedSubtitle;
        private int timedWaitCount;
        private UnityEngine.UI.Image suppressedMask;
        private CanvasGroup suppressedPanel;

        public override void ShowSubtitle(Subtitle subtitle)
        {
            if (subtitle != null && ReferenceEquals(subtitle, DialogueManager.currentConversationState?.subtitle))
            {
                if (timedSubtitle != null && !ReferenceEquals(timedSubtitle, subtitle)) ClearTimedSubtitle();
                if (SequencerCommandContinueButton.HasImmediateTimedWait(subtitle.sequence))
                    PrepareTimedSubtitle(subtitle);
            }
            base.ShowSubtitle(subtitle);
        }

        public override void ShowContinueButton(Subtitle subtitle)
        {
            if (subtitle != null && ReferenceEquals(timedSubtitle, subtitle)) return;
            base.ShowContinueButton(subtitle);
        }

        private void PrepareTimedSubtitle(Subtitle subtitle)
        {
            if (ReferenceEquals(timedSubtitle, subtitle)) return;
            ClearTimedSubtitle();
            timedSubtitle = subtitle;
            var subtitlePanel = conversationUIElements.standardSubtitleControls.GetPanel(subtitle, out var actor);
            if (subtitlePanel == null) return;
            subtitlePanel.HideContinueButton();

            // 以實際選到的面板為準，避免角色改用共用框時穿透到場景。
            if (actor == null || actor.standardDialogueUISettings.customSubtitlePanel != subtitlePanel) return;
            var root = subtitlePanel.panel;
            if (root != null && root.TryGetComponent<CanvasGroup>(out var group) && group.blocksRaycasts)
            {
                suppressedPanel = group;
                group.blocksRaycasts = false;
            }

            // 主框直屬的透明點擊區獨立於字幕按鈕，現有 Prefab 名稱尾端有空白。
            var main = conversationUIElements.mainPanel;
            if (main == null) return;
            foreach (Transform child in main.transform)
            {
                if (child.name.TrimEnd() != "FullScreenMask&ContinueButton") continue;
                if (child.TryGetComponent<UnityEngine.UI.Image>(out var mask) && mask.raycastTarget)
                {
                    suppressedMask = mask;
                    mask.raycastTarget = false;
                }
                break;
            }
        }

        internal void BeginTimedWait(Subtitle subtitle)
        {
            // 無字幕、延遲命令與動態參數到這裡才接手。同句多個計時共用一次還原。
            PrepareTimedSubtitle(subtitle);
            timedWaitCount++;
        }

        internal void EndTimedWait(Subtitle subtitle)
        {
            if (!ReferenceEquals(timedSubtitle, subtitle) || timedWaitCount == 0) return;
            timedWaitCount--;
            if (timedWaitCount == 0) ClearTimedSubtitle();
        }

        private void ClearTimedSubtitle()
        {
            timedSubtitle = null;
            timedWaitCount = 0;
            // 只還原本次確實關閉的目標，保留原本就不攔截的設定。
            if (suppressedMask != null) suppressedMask.raycastTarget = true;
            if (suppressedPanel != null) suppressedPanel.blocksRaycasts = true;
            suppressedMask = null;
            suppressedPanel = null;
        }

        public override void HideSubtitle(Subtitle subtitle)
        {
            if (ReferenceEquals(timedSubtitle, subtitle)) ClearTimedSubtitle();
            base.HideSubtitle(subtitle);
        }

        public override void OnContinueConversation()
        {
            // 全螢幕點擊區與快捷鍵也會送出 UI 繼續要求，不能只隱藏繼續鈕。
            // 同時遵守演出鎖與自動對話鎖；計時完成走 Sequence 結束，不經此處。
            if (timedSubtitle != null || NhkUISubtitlePanel.IsContinueButtonLocked) return;
            base.OnContinueConversation();
        }

        public override void CloseImmediately()
        {
            ClearTimedSubtitle();
            EndChoiceConversation();
            NhkUISubtitlePanel.ResetHiddenPanels();
            NhkAutoDialogueBridge.Find()?.DisableWaitModes();
            base.CloseImmediately();
        }

        /// <summary>
        /// 依 UI 設定取得主／共用字幕面板，不依目前說話者或節點是否有台詞。
        /// 排除 Dialogue Actor 指定的自訂框；同一面板出現在多個欄位時只保留一次。
        /// </summary>
        internal static HashSet<StandardUISubtitlePanel> GetSharedSubtitlePanels(
            StandardDialogueUI ui, ICollection<StandardUISubtitlePanel> actorPanels)
        {
            var panels = new HashSet<StandardUISubtitlePanel>();
            if (ui == null || ui.conversationUIElements == null) return panels;

            var elements = ui.conversationUIElements;
            panels.Add(elements.defaultNPCSubtitlePanel);
            panels.Add(elements.defaultPCSubtitlePanel);
            if (elements.subtitlePanels != null)
            {
                foreach (var panel in elements.subtitlePanels) panels.Add(panel);
            }
            panels.RemoveWhere(panel => panel == null || !panel.gameObject.scene.IsValid() || actorPanels.Contains(panel));
            return panels;
        }

        /// <summary>
        /// 覆寫顯示選項的核心方法：在交給 base 之前，
        /// 過濾掉不需要灰顯的 invalid response，並依 Enable Conditions 把選項轉為失能灰顯。
        /// </summary>
        protected override void ShowResponsesImmediate(Subtitle subtitle, Response[] responses, float timeout)
        {
            responses = FilterResponses(responses);
            // Menu 可能等待字幕板關閉才生成，先在 UI 入口禁止原生 timeout 啟動。
            if (ChoiceModel != null && ChoiceModel.MenuRequested && ChoiceModel.ConversationId == ChoiceConversationId)
                timeout = 0f;
            base.ShowResponsesImmediate(subtitle, responses, timeout);
        }

        /// <summary>
        /// 過濾邏輯（逐條判斷）：
        ///   - response.enabled == true（Conditions 通過 → 會出現）：
        ///       - Enable Conditions 空白或評估為 true → 原樣保留（可點）
        ///       - Enable Conditions 評估為 false → 轉失能灰顯後保留（可見不可點）
        ///   - response.enabled == false（Conditions 不通過）：
        ///       - Show Invalid == true  → 保留（原生管線已包 [em4] 灰顯）
        ///       - Show Invalid == false → 移除（完全不顯示）
        /// </summary>
        private Response[] FilterResponses(Response[] responses)
        {
            if (responses == null || responses.Length == 0) return responses;

            var filtered = new List<Response>(responses.Length);
            for (int i = 0; i < responses.Length; i++)
            {
                var response = responses[i];
                var fields = response.destinationEntry.fields;

                if (response.enabled)
                {
                    // 出現條件通過 → 再檢查可用條件
                    string enableConditions = Field.LookupValue(fields, enableConditionsFieldName);
                    if (!string.IsNullOrWhiteSpace(enableConditions) && !Lua.IsTrue(enableConditions))
                    {
                        // 可用條件不符 → 灰顯不可點
                        MakeGhost(response);
                        if (DialogueDebug.logInfo)
                        {
                            Debug.Log($"Dialogue System: Disabling response '{response.destinationEntry.currentMenuText}' (Enable Conditions = false: {enableConditions})");
                        }
                    }
                    filtered.Add(response);
                }
                else if (Field.LookupBool(fields, showInvalidFieldName))
                {
                    // 出現條件不通過但 Show Invalid = true → 保留（[em4] 灰顯 + 不可點擊）
                    filtered.Add(response);
                }
                else if (DialogueDebug.logInfo)
                {
                    Debug.Log($"Dialogue System: Hiding invalid response '{response.destinationEntry.currentMenuText}' (Show Invalid = false)");
                }
            }

            return filtered.ToArray();
        }

        /// <summary>
        /// 把一個「條件通過、可點」的 response 改成失能淡灰色（幽靈狀態）。
        /// 沿用失效選項的字型樣式，顏色改用 LightGray；僅套用於此 response，不修改資料庫色票。
        /// 關閉 forceAuto / forceMenu，最後 enabled = false。
        /// </summary>
        private void MakeGhost(Response response)
        {
            var emTag = EmTag.None;
            if (DialogueManager.displaySettings != null && DialogueManager.displaySettings.inputSettings != null)
            {
                emTag = DialogueManager.displaySettings.inputSettings.emTagForInvalidResponses;
            }

            var database = DialogueManager.masterDatabase;
            var emphasisSettings = (database != null) ? database.emphasisSettings : null;
            int emphasisIndex = (int)emTag - 1;
            var originalStyle = (emphasisSettings != null && emphasisIndex >= 0 && emphasisIndex < emphasisSettings.Length)
                ? emphasisSettings[emphasisIndex] : null;

            // 使用區域樣式解析，讓一般 Emphasis 與 Rich Text 模式都套用相同的淡灰色。
            var ghostStyle = new EmphasisSetting(
                UIColorPalette.LightGray,
                originalStyle != null && originalStyle.bold,
                originalStyle != null && originalStyle.italic,
                originalStyle != null && originalStyle.underline);
            string text = UITools.StripEmTags(response.destinationEntry.responseButtonText);
            var formattedText = FormattedText.Parse("[em1]" + text + "[/em1]", new[] { ghostStyle });
            formattedText.forceAuto = false;
            formattedText.forceMenu = false;

            response.formattedText = formattedText;
            response.enabled = false;
        }
    }
}
