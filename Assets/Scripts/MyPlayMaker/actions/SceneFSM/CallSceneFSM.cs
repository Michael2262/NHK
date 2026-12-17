using System;
using System.Runtime.CompilerServices;
using HutongGames.PlayMaker;
using UnityEngine;
using Tooltip = HutongGames.PlayMaker.TooltipAttribute;

namespace MyGame.Actions
{
    [ActionCategory("Scene FSM")]
    [Tooltip("傳入 Input 並呼叫場上的 FSM。目標能接收事件即可再次呼叫。需要回傳時，在子 FSM 執行 Return Scene FSM，並用自訂 Finish Event 建立轉場。")]
    public sealed class CallSceneFSM : FsmStateAction
    {
        private const string DefaultStartEvent = "TRIGGER";

        [Tooltip("直接拖入目標 PlayMakerFSM 元件。欄位依目標 Variables 的 Input／Output 勾選產生。")]
        public FsmTemplateControl targetFSM = CreateControl();

        [RequiredField]
        [Tooltip("目標目前可接收的事件名稱，例如 Idle 狀態的 TRIGGER。")]
        public FsmString startEvent = DefaultStartEvent;

        [Tooltip("Return Scene FSM 寫回 Output 後送出。父狀態已離開時略過回傳。建議使用自訂事件。")]
        public FsmEvent finishEvent;

        [Tooltip("選填。目標無效、無法接收事件、事件送出或變數傳遞失敗時送出。")]
        public FsmEvent failedEvent;

        private SceneFsmCall pending;

        private static FsmTemplateControl CreateControl()
        {
            var control = new FsmTemplateControl(FsmTemplateControl.TargetType.PlayMakerFSM);
            control.SetUpdates(true, true, false);
            return control;
        }

        public override void Reset()
        {
            targetFSM = CreateControl();
            startEvent = DefaultStartEvent;
            finishEvent = null;
            failedEvent = null;
        }

        public override string ErrorCheck()
        {
            if (targetFSM?.fsmComponent == null) return "請拖入場上的 PlayMakerFSM 元件。";
            if (string.IsNullOrWhiteSpace(startEvent?.Value) && startEvent?.UseVariable != true)
                return "請填寫要送給目標的事件名稱。";
            return null;
        }

        public override void OnEnter()
        {
            var target = targetFSM?.fsmComponent;
            string eventName = startEvent?.Value;
            string error = ValidateTarget(target, eventName);
            if (error != null)
            {
                Finish();
                Fail(error);
                return;
            }

            var callee = target.Fsm;
            SceneFsmCall call = null;
            Finish();
            try
            {
                targetFSM.SetUpdates(true, true, false);
                targetFSM.Init();
                targetFSM.UpdateInputs();

                // Input 成功後才替換回傳對象。目標可能在 SendEvent 內同步 Return。
                call = new SceneFsmCall(this);
                SceneFsmCall.Register(callee, call);
                pending = call;
                target.SendEvent(eventName);
            }
            catch (Exception exception)
            {
                // 同步回傳後可能已經有下一次呼叫，不可移除新紀錄。
                if (call != null && !SceneFsmCall.TryRelease(callee, call)) throw;
                if (pending == call) pending = null;
                Fail($"呼叫「{target.name} / {target.FsmName}」失敗。{exception.Message}");
            }
        }

        private string ValidateTarget(PlayMakerFSM target, string eventName)
        {
            if (target == null) return "尚未指定目標，或目標已被刪除。";
            if (target == Fsm.FsmComponent) return "不可呼叫自己。";
            if (!target.isActiveAndEnabled || !target.Fsm.Active)
                return $"「{target.name} / {target.FsmName}」尚未啟動或已停用。";
            if (string.IsNullOrWhiteSpace(eventName)) return "事件名稱不可空白。";

            // PlayMaker 會忽略沒有可用轉場的事件，事前擋下才不會一直等不到 Return。
            var fsm = target.Fsm;
            if (!Accepts(fsm.GlobalTransitions, eventName) && !Accepts(fsm.ActiveState?.Transitions, eventName))
                return $"「{target.name} / {target.FsmName}」的「{fsm.ActiveStateName}」無法接收「{eventName}」。";
            return null;
        }

        private static bool Accepts(FsmTransition[] transitions, string eventName)
        {
            if (transitions == null) return false;
            foreach (var transition in transitions)
                if (transition != null && transition.EventName == eventName && !string.IsNullOrEmpty(transition.ToState))
                    return true;
            return false;
        }

        public override void OnExit()
        {
            // 子 FSM 繼續執行。父狀態離開後，忽略這次呼叫的回傳。
            pending?.Detach();
            pending = null;
        }

        internal void Receive(SceneFsmCall call, Fsm callee)
        {
            if (pending != call) return;
            pending = null;
            if (!State.Active || Fsm.ActiveState != State || Fsm.FsmComponent == null ||
                !Fsm.FsmComponent.isActiveAndEnabled || targetFSM?.fsmComponent == null ||
                targetFSM.fsmComponent.Fsm != callee) return;

            try
            {
                targetFSM.UpdateOutput(Fsm);
            }
            catch (Exception exception)
            {
                Fail($"回寫「{callee.Name}」的 Output 失敗。{exception.Message}");
                return;
            }
            if (!FsmEvent.IsNullOrEmpty(finishEvent)) Fsm.Event(finishEvent);
        }

        private void Fail(string message)
        {
            Debug.LogWarning("[Call Scene FSM] " + message, Owner);
            if (!FsmEvent.IsNullOrEmpty(failedEvent)) Fsm.Event(failedEvent);
        }

#if UNITY_EDITOR
        public override string AutoName()
        {
            var target = targetFSM?.fsmComponent;
            return target == null ? "Call Scene FSM" : $"呼叫 {target.name} / {target.FsmName} → {startEvent}";
        }
#endif
    }

    // 每個子 FSM 只記錄最近一次呼叫的回傳對象。是否接受新呼叫由子 FSM 的轉場決定。
    internal sealed class SceneFsmCall
    {
        private static readonly ConditionalWeakTable<Fsm, SceneFsmCall> Calls = new();
        private CallSceneFSM caller;

        internal SceneFsmCall(CallSceneFSM caller) => this.caller = caller;
        internal void Detach() => caller = null;

        internal static void Register(Fsm target, SceneFsmCall call)
        {
            Calls.Remove(target);
            Calls.Add(target, call);
        }

        internal static bool TryRelease(Fsm target, SceneFsmCall call)
        {
            return Calls.TryGetValue(target, out var current) && current == call && Calls.Remove(target);
        }

        internal static bool TryReturn(Fsm target)
        {
            if (!Calls.TryGetValue(target, out var call)) return false;
            Calls.Remove(target);
            call.caller?.Receive(call, target);
            return true;
        }
    }
}
