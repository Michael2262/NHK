using HutongGames.PlayMaker;
using UnityEngine;
using Tooltip = HutongGames.PlayMaker.TooltipAttribute;

namespace MyGame.Actions
{
    [ActionCategory("Scene FSM")]
    [Tooltip("回傳本次呼叫的 Output 和完成事件。放在寫完結果後的最後一個 Action，並用 FINISHED 接回待命狀態。")]
    public sealed class ReturnSceneFSM : FsmStateAction
    {
        public override void OnEnter()
        {
            Finish();
            if (!SceneFsmCall.TryReturn(Fsm))
                Debug.LogWarning($"[Return Scene FSM]「{Fsm.Name}」沒有待回傳的呼叫。", Owner);
        }
    }
}
