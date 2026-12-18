using UnityEditor;
using UnityEngine;

/// <summary>以中文整理木頭人設定與演出事件，執行資訊只讀取 Model。</summary>
[CustomEditor(typeof(WoodenManBehaviour))]
public sealed class WoodenManBehaviourEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true)) Draw("m_Script", "腳本");
        EditorGUILayout.HelpBox("場景以 StartGame() 開始／接續，以 Pause() 暫停，以 Stop() 結束本輪。\n" +
            "NotifyAction() 通知操作，NotifyIdle() 立即停手。預告時停手會保留到注視開始。\n" +
            "注視中由固定脈衝增加 Awake，停手時略過。操作會重設解除倒數，所有倒數跟隨 Time.timeScale。\n" +
            "Pause 保留狀態與剩餘時間，接續不重播演出；外部 Awake 變更延至接續時判定。\n" +
            "Stop、停用、換角或讀檔會清除本輪，之後需重新呼叫 StartGame。", MessageType.Info);

        Heading("① 基本規則");
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            Draw("heroineID", "角色／Behaviour ID");
            EditorGUILayout.HelpBox("Sequencer 以此 ID 尋找本元件，Awake 也使用同一角色。\n" +
                "ID 區分大小寫；已載入場景中同一 ID 只能有一個啟用中的 WoodenManBehaviour。", MessageType.None);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.FloatField("警覺上限（角色 Awake）", HeroineStatusModel.AwakeMax);
            Draw("lookingIncrease", "注視時 Awake 增加量");
            Draw("warningSeconds", "預告時間（秒）");
            Draw("idleSeconds", "停手解除時間（秒）");
            Draw("lookingGraceSeconds", "注視時寬限時間（秒）");
            Draw("lookingPulseInterval", "注視脈衝間隔（秒）");
            Draw("warningCooldownSeconds", "預告冷卻時間（秒）");
            Draw("forcedLookingCountdown", "強制注視倒數（次）");

            Heading("② 警覺階段清單");
            SerializedProperty mode = serializedObject.FindProperty("stageMode");
            mode.enumValueIndex = EditorGUILayout.Popup("階段設定模式", mode.enumValueIndex,
                new[] { "手動階段", "Awake 預設六階段" });
            EditorGUILayout.HelpBox("機率使用 0～1。手動門檻從 0 開始，依序提高且小於 Awake 上限。\n" +
                "安全／預告共用平常增加設定；預告期間不更新已選定的回頭機率。\n" +
                "兩種模式分開保存。預設六階段沿用角色門檻，可修改各階段機率、增加量與事件。", MessageType.None);
            if (mode.enumValueIndex == (int)WoodenManBehaviour.StageMode.Manual) DrawStages();
            else DrawAwakeStages();

            Heading("③ 狀態演出事件");
            Draw("onSafe", "恢復安全時 — OnSafe");
            Draw("onWarningStarted", "預告開始時 — OnWarningStarted");
            Draw("onLookingStarted", "注視開始時 — OnLookingStarted");
            Draw("onAwarenessFull", "Awake 滿值停止時 — OnAwarenessFull");

            Heading("④ 警覺數值事件");
            Draw("onAwarenessChanged", "警覺值變更時（實際數值）");
            Draw("onAwarenessRatioChanged", "警覺比例變更時（0～1）");
            EditorGUILayout.HelpBox("數值事件請選 Dynamic float。通知順序：數值 → 階段 → 狀態。\n" +
                "建議狀態事件控制主要表情、階段事件控制輔助圖示，滿值後的警告顯示由場景接手。", MessageType.None);
        }
        serializedObject.ApplyModifiedProperties();

        var behaviour = (WoodenManBehaviour)target;
        string error = behaviour.GetConfigurationError();
        if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);

        Heading("⑤ 執行狀態資訊（唯讀）");
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.Toggle(new GUIContent("是否接受判定", "寬限內暫不判定 Awake，仍會記錄操作和停手。"), behaviour.IsAcceptingAction);
            EditorGUILayout.Toggle(new GUIContent("是否停手", "停手時略過注視脈衝，下一次 NotifyAction 會恢復操作。"), behaviour.IsIdle);
            EditorGUILayout.Toggle("是否暫停", behaviour.IsPaused);
            EditorGUILayout.Toggle(new GUIContent("是否能觸發注視",
                "目前的注視觸發權限，與是否接受判定不同。關閉時預告仍會發生，但結束後不會進入注視；已開始的注視不受影響。"),
                behaviour.CanTriggerLooking);
            EditorGUILayout.TextField("目前狀態", StateLabel(behaviour.CurrentState));
            EditorGUILayout.FloatField("角色 Awake／警覺值", behaviour.Awareness);
            EditorGUILayout.TextField("目前警覺階段", behaviour.CurrentStageIndex < 0
                ? "尚未啟動" : $"{behaviour.CurrentStageIndex + 1}：{behaviour.CurrentStageName}");
            EditorGUILayout.DoubleField("預告剩餘時間", behaviour.WarningRemaining);
            EditorGUILayout.DoubleField("停手解除剩餘時間", behaviour.IdleRemaining);
            EditorGUILayout.DoubleField("注視寬限剩餘時間", behaviour.LookingGraceRemaining);
            EditorGUILayout.IntField(new GUIContent("強制注視剩餘次數",
                "0 表示下次預告結束必定注視，仍須開啟注視權限。實際注視後回到基本規則的設定值。"),
                behaviour.ForcedLookingRemaining);
        }
    }

    private void DrawStages()
    {
        SerializedProperty list = serializedObject.FindProperty("stages");
        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty stage = list.GetArrayElementAtIndex(i);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            stage.isExpanded = EditorGUILayout.Foldout(stage.isExpanded,
                $"階段 {i + 1}：{stage.FindPropertyRelative("stageName").stringValue}", true);
            bool remove = GUILayout.Button("移除", GUILayout.Width(48));
            EditorGUILayout.EndHorizontal();
            if (!remove && stage.isExpanded)
            {
                DrawRelative(stage, "stageName", "階段名稱");
                DrawRelative(stage, "threshold", "起始警覺值");
                DrawStageRules(stage);
            }
            EditorGUILayout.EndVertical();
            if (remove)
            {
                list.DeleteArrayElementAtIndex(i);
                break;
            }
        }
        if (!GUILayout.Button("＋ 新增階段")) return;
        int index = list.arraySize++;
        SerializedProperty added = list.GetArrayElementAtIndex(index);
        added.FindPropertyRelative("stageName").stringValue = "新階段";
        float max = HeroineStatusModel.AwakeMax;
        float last = index == 0 ? 0f : list.GetArrayElementAtIndex(index - 1).FindPropertyRelative("threshold").floatValue;
        added.FindPropertyRelative("threshold").floatValue = index == 0 ? 0f : last + (max - last) * 0.5f;
        added.FindPropertyRelative("normalIncreaseChance").floatValue = 0.2f;
        added.FindPropertyRelative("normalIncrease").floatValue = 1f;
        added.FindPropertyRelative("warningChance").floatValue = 0.05f;
        added.FindPropertyRelative("lookingChance").floatValue = 0.3f;
        // Unity 插入陣列元素可能複製前一列，不沿用它的演出接線。
        added.FindPropertyRelative("onEntered.m_PersistentCalls.m_Calls").ClearArray();
        added.isExpanded = true;
    }

    private void DrawAwakeStages()
    {
        SerializedProperty settings = serializedObject.FindProperty("awakeStages");
        string[] fields = { "deepSleep", "soundSleep", "sleep", "halfAwake", "dazed", "wake" };
        for (int i = 0; i < fields.Length; i++)
        {
            var state = (HeroineSleepState)i;
            SerializedProperty stage = settings.FindPropertyRelative(fields[i]);
            float lower = WoodenManBehaviour.GetAwakeStageThreshold(state);
            float upper = i == fields.Length - 1 ? HeroineStatusModel.AwakeMax
                : WoodenManBehaviour.GetAwakeStageThreshold((HeroineSleepState)(i + 1));
            string range = i == fields.Length - 1 ? $"{lower}～{upper}（含上限）" : $"{lower}～未滿 {upper}";
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            stage.isExpanded = EditorGUILayout.Foldout(stage.isExpanded, $"{state}：{range}", true);
            if (stage.isExpanded) DrawStageRules(stage);
            EditorGUILayout.EndVertical();
        }
    }

    private static void DrawStageRules(SerializedProperty stage)
    {
        DrawRelative(stage, "normalIncreaseChance", "平常增加 Awake 機率");
        DrawRelative(stage, "normalIncrease", "平常 Awake 增加量");
        DrawRelative(stage, "warningChance", "觸發預告機率");
        DrawRelative(stage, "lookingChance", "真正回頭機率");
        DrawRelative(stage, "onEntered", "進入此階段時");
    }

    private void Draw(string property, string label)
    {
        SerializedProperty field = serializedObject.FindProperty(property);
        // 自訂中文標籤時保留欄位的 Tooltip，讓說明只在滑鼠懸浮時顯示。
        EditorGUILayout.PropertyField(field, new GUIContent(label, field.tooltip), true);
    }
    private static void DrawRelative(SerializedProperty parent, string property, string label)
    {
        SerializedProperty field = parent.FindPropertyRelative(property);
        EditorGUILayout.PropertyField(field, new GUIContent(label, field.tooltip), true);
    }
    private static void Heading(string label)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
    }
    private static string StateLabel(WoodenManModel.PlayState state)
    {
        switch (state)
        {
            case WoodenManModel.PlayState.Safe: return "安全";
            case WoodenManModel.PlayState.Warning: return "預告";
            case WoodenManModel.PlayState.Looking: return "注視";
            case WoodenManModel.PlayState.Full: return "滿值停止";
            default: return "未啟動／已停止";
        }
    }
}
