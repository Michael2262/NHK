using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMakerEditor;
using MyGame.Actions;
using UnityEditor;
using UnityEngine;

[CustomActionEditor(typeof(CallSceneFSM))]
public sealed class CallSceneFSMEditor : CustomActionEditor
{
    private FsmTemplateControl control;
    private FsmTemplateControlEditor fields;
    private PlayMakerFSM observedComponent;
    private int observedDirtyCount;

    public override void OnEnable()
    {
        control = null;
        fields = null;
        observedComponent = null;
    }

    public override bool OnGUI()
    {
        var action = (CallSceneFSM)target;
        if (action.targetFSM == null)
            action.targetFSM = new FsmTemplateControl(FsmTemplateControl.TargetType.PlayMakerFSM);

        if (control != action.targetFSM || fields == null || NeedsRefresh())
        {
            control = action.targetFSM;
            RefreshFields(control.fsmComponent);
        }

        fields.OnGUI();

        EditorGUILayout.LabelField("EVENTS", EditorStyles.boldLabel);
        EditField(nameof(CallSceneFSM.startEvent));
        EditField(nameof(CallSceneFSM.finishEvent));
        EditField(nameof(CallSceneFSM.failedEvent));
        return GUI.changed;
    }

    private bool NeedsRefresh()
    {
        // 等下一次排版才增減欄位，避免同一輪 Layout 和 Repaint 的控制項數量不同。
        if (EditorApplication.isPlaying || Event.current.type != EventType.Layout) return false;
        var component = control.fsmComponent;
        return component != observedComponent ||
               (component != null && observedDirtyCount != EditorUtility.GetDirtyCount(component));
    }

    private void RefreshFields(PlayMakerFSM component)
    {
        var previousInputs = control.inputVariables;
        var previousOutputs = control.outputVariables;
        // PlayMaker 會先從變數快取建立 Inputs，之後才在讀取 Outputs 時刷新快取。
        if (component != null && !EditorApplication.isPlaying)
            component.FsmVariables.Reinitialize();

        control.targetType = FsmTemplateControl.TargetType.PlayMakerFSM;
        control.SetUpdates(true, true, false);
        control.Reinitialize();
        // 沿用 Run FSM 的 INPUTS／OUTPUTS 欄位與變數選擇器，保留已設定的同名對應。
        fields = new FsmTemplateControlEditor(control);
        if (!EditorApplication.isPlaying && component != null &&
            (previousInputs == null || !previousInputs.SequenceEqual(control.inputVariables) ||
             previousOutputs == null || !previousOutputs.SequenceEqual(control.outputVariables)))
            GUI.changed = true;

        observedComponent = component;
        observedDirtyCount = component != null ? EditorUtility.GetDirtyCount(component) : 0;
    }
}
