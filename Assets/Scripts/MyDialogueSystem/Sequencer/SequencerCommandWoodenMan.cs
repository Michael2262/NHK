using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// WoodenMan(Start, 角色ID)：開始／接續暫停，不修改 Awake。
    /// WoodenMan(Pause, 角色ID)：保留狀態與倒數，不修改 Awake。
    /// WoodenMan(Stop, 角色ID)：清除本輪判定，不修改 Awake。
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
            string operation = (GetParameter(0) ?? string.Empty).Trim().ToLowerInvariant();
            if (operation != "start" && operation != "pause" && operation != "stop" && operation != "notifyaction")
            {
                Warn("未知操作。請使用 Start、Pause、Stop 或 NotifyAction。");
                return;
            }

            int count = parameters == null ? 0 : parameters.Length;
            if (count != 2)
            {
                Warn("參數數量錯誤。用法：WoodenMan(Start／Pause／Stop／NotifyAction, 角色ID)，不接受 Awake 數值。");
                return;
            }

            if (!WoodenManBehaviour.TryFindByID(GetParameter(1), out var target, out var error))
            {
                Warn(error);
                return;
            }
            switch (operation)
            {
                case "start": target.StartGame(); break;
                case "pause": target.Pause(); break;
                case "stop": target.Stop(); break;
                case "notifyaction": target.NotifyAction(); break;
            }
        }

        private void Warn(string message)
            => Debug.LogWarning("[WoodenMan Sequence] " + message, this);
    }
}
