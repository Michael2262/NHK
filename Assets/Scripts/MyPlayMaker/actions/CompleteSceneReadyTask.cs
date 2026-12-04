using HutongGames.PlayMaker;
using UnityEngine;
using Tooltip = HutongGames.PlayMaker.TooltipAttribute;

namespace MyGame.Actions
{
    [ActionCategory("NHK/Scene Ready")]
    [Tooltip("通知指定的 Task_RunPlaymakerFSM：揭幕前準備已完成，允許 Coordinator 繼續下一項任務。此 Action 不會停止 FSM 或直接揭幕。")]
    public sealed class CompleteSceneReadyTask : FsmStateAction
    {
        [RequiredField]
        [ObjectType(typeof(Task_RunPlaymakerFSM))]
        [Tooltip("指定正在等待此 FSM 完成的 Task_RunPlaymakerFSM 元件。同一物件有多個 Task 時，請指定正確的元件。")]
        public FsmObject targetTask;

        public override void Reset()
        {
            targetTask = null;
        }

        public override void OnEnter()
        {
            try
            {
                var task = targetTask != null ? targetTask.Value as Task_RunPlaymakerFSM : null;
                if (task == null)
                {
                    Debug.LogWarning("[CompleteSceneReadyTask] 未指定有效的 Task_RunPlaymakerFSM 元件，無法回報完成。", Owner);
                    return;
                }

                task.NotifyCompleted();
            }
            finally
            {
                Finish();
            }
        }
    }
}
