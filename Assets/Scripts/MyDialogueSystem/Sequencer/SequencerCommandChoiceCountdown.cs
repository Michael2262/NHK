using System.Globalization;
using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// ChoiceCountdown(Start, 秒數)：獨立開始，不覆蓋既有本輪。
    /// ChoiceCountdown(AttachMenu)：接管目前或本對話下一組 menu。
    /// ChoiceCountdown(Show/Hide/Cancel)：顯示、隱藏或取消。
    /// 所有指令立即完成，不等待倒數；Show/Hide 與接管互相獨立。
    /// </summary>
    public sealed class SequencerCommandChoiceCountdown : SequencerCommand
    {
        private void Awake()
        {
            try { Execute(); }
            finally { Stop(); }
        }

        private void Execute()
        {
            string operation = (GetParameter(0) ?? string.Empty).Trim().ToLowerInvariant();
            int expected = operation == "start" ? 2 : 1;
            if (parameters == null || parameters.Length != expected)
            {
                Warn("參數數量錯誤。Start 需要秒數，其餘操作不接受其他參數。");
                return;
            }
            var model = GameStatusService.Instance != null ? GameStatusService.Instance.ChoiceCountdown : null;
            if (model == null) { Warn("GameStatusService 尚未建立共用倒數。"); return; }
            switch (operation)
            {
                case "start":
                    double seconds;
                    if (!double.TryParse(GetParameter(1), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
                        || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0d)
                    { Warn("倒數秒數必須為有限的正數。"); return; }
                    if (!model.TryStartDialogue(seconds, out _))
                        Warn("無法開始：請使用 NhkDialogueUI 的進行中對話，且轉場已完成。若已有本輪，請先 Cancel 再 Start。");
                    break;
                case "attachmenu":
                    if (!model.RequestMenu())
                    { Warn("沒有可接管的對話倒數。請在 NhkDialogueUI 對話中先 Start；Shoot 本地清單倒數不能由對話接管。"); return; }
                    var ui = DialogueManager.standardDialogueUI as NhkDialogueUI;
                    ui?.AttachChoiceMenu();
                    break;
                case "show": model.Show(); break;
                case "hide": model.Hide(); break;
                case "cancel": model.Cancel(); break;
                default: Warn("未知操作，請使用 Start、AttachMenu、Show、Hide 或 Cancel。"); break;
            }
        }

        private void Warn(string message) => Debug.LogWarning("[ChoiceCountdown Sequence] " + message, this);
    }
}
