using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>沿用多模式長按按鈕的事件選單，預設隱藏 Unity 內建功能，不改動事件資料。</summary>
[CustomEditor(typeof(ButtonHoldTrigger))]
public sealed class ButtonHoldTriggerEditor : Editor
{
    private readonly Dictionary<string, FilteredUnityEventDrawer> drawers =
        new Dictionary<string, FilteredUnityEventDrawer>();
    private bool showUnityFunctions;
    private bool Locked => EditorApplication.isPlayingOrWillChangePlaymode;

    private void OnEnable() => Undo.undoRedoPerformed += ClearDrawers;

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= ClearDrawers;
        drawers.Clear();
    }

    private void ClearDrawers()
    {
        drawers.Clear();
        Repaint();
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

        bool showAll = EditorGUILayout.Toggle(
            new GUIContent("顯示 Unity 內建功能", "預設只列出自訂腳本功能；既有的內建函式綁定仍會顯示並正常執行。"),
            showUnityFunctions);
        if (showAll != showUnityFunctions)
        {
            showUnityFunctions = showAll;
            ClearDrawers();
        }

        using (new EditorGUI.DisabledScope(Locked))
        {
            // 維持原本欄位順序，只替換四個 UnityEvent 的繪製方式。
            SerializedProperty property = serializedObject.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.name == "m_Script") continue;
                switch (property.name)
                {
                    case "onPressed":
                    case "onProgressThresholdReached":
                    case "onHoldCompleted":
                    case "onHoldUncompleted":
                        DrawEvent(property.Copy());
                        break;
                    default:
                        EditorGUILayout.PropertyField(property, true);
                        break;
                }
            }
        }
        if (serializedObject.ApplyModifiedProperties()) ClearDrawers();
    }

    private void DrawEvent(SerializedProperty property)
    {
        string path = property.propertyPath;
        if (!drawers.TryGetValue(path, out var drawer))
        {
            drawer = new FilteredUnityEventDrawer(this, () => target, () => showUnityFunctions,
                () => !Locked, candidate => drawers.TryGetValue(path, out var current)
                    && ReferenceEquals(candidate, current));
            drawers.Add(path, drawer);
        }
        var label = new GUIContent(property.displayName + (showUnityFunctions ? "" : "（簡化）"), property.tooltip);
        Rect rect = EditorGUILayout.GetControlRect(false, drawer.GetPropertyHeight(property, label));
        drawer.OnGUI(rect, property, label);
    }
}
