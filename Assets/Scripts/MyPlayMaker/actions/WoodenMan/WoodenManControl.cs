using HutongGames.PlayMaker;
using UnityEngine;
using Tooltip = HutongGames.PlayMaker.TooltipAttribute;

namespace MyGame.Actions
{
    /// <summary>沿用 WoodenMan Sequencer 的 ID 查找與控制入口；遊戲規則仍由 Behaviour／Model 負責。</summary>
    [ActionCategory("NHK/Wooden Man")]
    [Tooltip("依角色／Behaviour ID 控制木頭人。進入 State 時執行一次便 Finish，不等待遊戲結束；離開 State 不會自動暫停或停止木頭人。")]
    public sealed class WoodenManControl : FsmStateAction
    {
        public enum ControlOperation
        {
            Start = 0,
            Pause = 1,
            Stop = 2,
            NotifyAction = 3
        }

        [Tooltip("Start：開始或接續暫停。Pause：保留狀態與剩餘倒數。Stop：清除本輪判定。前三者不修改 Awake；NotifyAction：通知一次操作，依既有規則增加 Awake。")]
        public ControlOperation operation = ControlOperation.Start;

        [RequiredField]
        [Tooltip("WoodenManBehaviour 的角色／Behaviour ID，例如 sister。區分大小寫，不可空白或含頭尾空格；已載入場景中必須只有一個同 ID 且物件、元件皆啟用的目標。可使用 FSM String 變數。")]
        public FsmString heroineID;

        private ulong generation;

        public override void Reset()
        {
            operation = ControlOperation.Start;
            heroineID = string.Empty;
        }

        public override void OnEnter()
        {
            ulong version = ++generation;
            try
            {
                // 每次進入重新讀取 ID 與查找，不快取換角或轉場前的元件。
                string id = heroineID == null || heroineID.IsNone ? null : heroineID.Value;
                if (!WoodenManBehaviour.TryFindByID(id, out var target, out var error))
                {
                    Warn(error);
                    return;
                }

                switch (operation)
                {
                    case ControlOperation.Start:
                        target.StartGame();
                        break;
                    case ControlOperation.Pause:
                        target.Pause();
                        break;
                    case ControlOperation.Stop:
                        target.Stop();
                        break;
                    case ControlOperation.NotifyAction:
                        target.NotifyAction();
                        break;
                    default:
                        Warn("未知操作，請選擇 Start、Pause、Stop 或 NotifyAction。");
                        break;
                }
            }
            finally
            {
                // 木頭人的 UnityEvent 可能讓 FSM 離開或重新進入；舊流程不可結束新一輪 Action。
                if (generation == version) Finish();
            }
        }

        public override void OnExit()
        {
            generation++;
        }

        private void Warn(string message)
            => Debug.LogWarning("[WoodenManControl] " + message, Owner);
    }
}
