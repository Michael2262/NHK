using HutongGames.PlayMaker;

namespace MyGame.Actions
{
    [ActionCategory("Visual Mode")]
    [Tooltip("切換角色服裝，立繪與 Spine 共用。沒有立繪時可直接指定角色 ID。")]
    public class SetBodyMode : FsmStateAction
    {
        [RequiredField]
        [Tooltip("角色 ID（例如 Sister）或目前立繪場景定義的連動群組名")]
        public FsmString idOrGroup;

        [RequiredField]
        [Tooltip("要切換到的 mode 名稱")]
        public FsmString modeName;

        public override void Reset()
        {
            idOrGroup = null;
            modeName = null;
        }

        public override void OnEnter()
        {
            BodyModeCommands.Set(idOrGroup?.Value, modeName?.Value);
            Finish();
        }
    }

    [ActionCategory("Visual Mode")]
    [Tooltip("切換所有立繪角色的服裝。無立繪名單時套用到所有女主角及已有服裝紀錄的角色。")]
    public class SetBodyModeAll : FsmStateAction
    {
        [RequiredField]
        [Tooltip("要切換到的 mode 名稱")]
        public FsmString modeName;

        public override void Reset()
        {
            modeName = null;
        }

        public override void OnEnter()
        {
            BodyModeCommands.SetAll(modeName?.Value);
            Finish();
        }
    }

    // 保留既有 FSM 序列化的型別名稱與公開參數。
    [ActionCategory("Tachie")]
    [Tooltip("相容舊 FSM。新流程請使用 Visual Mode 分類的 Set Body Mode。")]
    public class TachieSetBodyMode : SetBodyMode { }

    [ActionCategory("Tachie")]
    [Tooltip("相容舊 FSM。新流程請使用 Visual Mode 分類的 Set Body Mode All。")]
    public class TachieSetBodyModeAll : SetBodyModeAll { }
}
