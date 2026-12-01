using System;
using System.Globalization;
using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// WoodenMan(StartOrResume, 角色ID, Awake數值)
    /// WoodenMan(NotifyAction, 角色ID)
    /// 角色 ID 同時是 Behaviour ID；區分大小寫，必須唯一且物件與元件皆啟用。
    /// 操作名稱不分大小寫。執行後立即結束，不等待整局遊戲，也不自動啟用目標物件。
    /// </summary>
    public sealed class SequencerCommandWoodenMan : SequencerCommand
    {
        private void Awake()
        {
            try { ExecuteCommand(); }
            finally { Stop(); }
        }

        private void ExecuteCommand()
        {
            string operation = (GetParameter(0) ?? string.Empty).Trim();
            bool resume = string.Equals(operation, "StartOrResume", StringComparison.OrdinalIgnoreCase);
            bool notify = string.Equals(operation, "NotifyAction", StringComparison.OrdinalIgnoreCase);
            if (!resume && !notify)
            {
                Warn("未知操作。請使用 StartOrResume 或 NotifyAction。");
                return;
            }

            int count = parameters == null ? 0 : parameters.Length;
            if (count != (resume ? 3 : 2))
            {
                Warn("參數數量錯誤。用法：WoodenMan(StartOrResume, 角色ID, Awake數值) 或 WoodenMan(NotifyAction, 角色ID)。");
                return;
            }

            float awareness = 0f;
            if (resume && (!float.TryParse(GetParameter(2), NumberStyles.Float, CultureInfo.InvariantCulture, out awareness)
                || float.IsNaN(awareness) || float.IsInfinity(awareness)
                || awareness < HeroineStatusModel.AwakeMin || awareness >= HeroineStatusModel.AwakeMax))
            {
                Warn($"Awake 必須是 {HeroineStatusModel.AwakeMin}（含）至 {HeroineStatusModel.AwakeMax}（不含）的有限數值，小數請使用小數點。");
                return;
            }

            if (!WoodenManBehaviour.TryFindByID(GetParameter(1), out var target, out var error))
            {
                Warn(error);
                return;
            }
            if (resume) target.StartOrResume(awareness);
            else target.NotifyAction();
        }

        private void Warn(string message)
            => Debug.LogWarning("[WoodenMan Sequence] " + message, this);
    }
}
