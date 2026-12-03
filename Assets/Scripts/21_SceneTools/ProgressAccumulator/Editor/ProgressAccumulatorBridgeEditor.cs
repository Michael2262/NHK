using UnityEditor;
using UnityEngine;

/// <summary>顯示中文設定、輸入範例與唯讀進度。</summary>
[CustomEditor(typeof(ProgressAccumulatorBridge))]
public sealed class ProgressAccumulatorBridgeEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true)) Draw("m_Script", "腳本");
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            Draw("threshold", "達標門檻");
            Draw("keepRemainder", "保留餘額");
            Draw("onThresholdReached", "達標時 — OnThresholdReached");
        }
        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.HelpBox("AddProgress：傳入固定數值。\n" +
            "AddProgressFromString：3（固定）、3,5（二選一）、3~5（範圍）、2,3~5,10（混合）。\n" +
            "逗號分隔項目各自等機率，抽到範圍再取隨機小數；只接受有限非負數，0 不觸發。\n" +
            "格式錯誤整次不累積，詳見 Console。ResetProgress 可清零。", MessageType.Info);
        EditorGUILayout.HelpBox("停用時忽略輸入，重新啟用保留進度；場景卸載後不保留。\n" +
            "本工具沒有計時，Time.timeScale = 0 時仍接受明確呼叫。", MessageType.None);
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.DoubleField("目前累積進度", ((ProgressAccumulatorBridge)target).CurrentProgress);
    }

    private void Draw(string name, string label)
    {
        SerializedProperty property = serializedObject.FindProperty(name);
        EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
    }
}
