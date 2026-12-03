using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>以 ID、選項與設定三欄編輯本地清單及未開清單逾時事件。</summary>
public sealed class ShootButtonGroupEditorWindow : EditorWindow
{
    [SerializeField] private ShootButtonGroup controller;
    [SerializeField] private ShootButtonGroup editController;
    [SerializeField] private string editControllerId;
    private bool changingPlayMode;
    [SerializeField] private int selectedGroup = -1;
    [SerializeField] private int selectedOption = -1;
    private readonly HashSet<int> collapsed = new HashSet<int>();
    [SerializeField] private Vector2 groupScroll, optionScroll, detailScroll;
    [SerializeField] private bool showUnityFunctions;
    private SerializedObject data;
    private bool refreshAfterUndo;
    private readonly Dictionary<string, FilteredUnityEventDrawer> drawers = new Dictionary<string, FilteredUnityEventDrawer>();
    private static readonly Color ActiveColor = new Color(0.18f, 0.65f, 0.34f, 0.6f);
    private static readonly Color SelectedColor = new Color(0.25f, 0.65f, 1f);
    private static Snapshot eventClipboard, singleClipboard;
    private static FlagConditionalEventEditor.ConditionSnapshot singleCondition;
    private bool Locked => EditorApplication.isPlayingOrWillChangePlaymode;

    private sealed class Value
    {
        public string Path;
        public SerializedPropertyType Type;
        public object Data;
        public bool IsArray;
    }

    private sealed class Snapshot
    {
        public readonly List<Value> Values = new List<Value>();
        public string Label;
        public bool FromPlay;
    }

    [MenuItem("Tools/NHK/ShootButtonGroup編輯器")]
    public static void Open()
    {
        var window = GetWindow<ShootButtonGroupEditorWindow>("ShootButtonGroup編輯器");
        var selected = SelectedController();
        if (selected != null) window.SetController(selected);
        window.Show();
    }

    [MenuItem("CONTEXT/ShootButtonGroup/開啟 ShootButtonGroup編輯器")]
    private static void OpenFromComponent(MenuCommand command)
    {
        var window = GetWindow<ShootButtonGroupEditorWindow>("ShootButtonGroup編輯器");
        window.SetController(command.context as ShootButtonGroup);
        window.Show();
    }

    private void OnEnable()
    {
        minSize = new Vector2(1100, 540);
        ReleaseData();
        Undo.undoRedoPerformed += OnUndo;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        changingPlayMode = EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying;
        if (!Locked && editController == null && string.IsNullOrEmpty(editControllerId) && controller != null)
            RememberEditController(controller);
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndo;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        ReleaseData();
    }

    private void ReleaseData() { drawers.Clear(); data?.Dispose(); data = null; }
    private void OnUndo()
    {
        // 物件欄位操作也可能伴隨 Undo 通知；不可因此取消使用者選取的 ID。
        // 延後至 Layout 重建，避免拖放回呼尚在使用 SerializedProperty 時將它釋放。
        refreshAfterUndo = true;
        Repaint();
    }
    private void OnInspectorUpdate()
    {
        ResolveController();
        Repaint();
    }
    private void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            data?.ApplyModifiedProperties();
            if (controller != null) RememberEditController(controller);
        }
        changingPlayMode = state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode;
        ReleaseData();
        if (state == PlayModeStateChange.EnteredEditMode) controller = null;
        ResolveController();
        Repaint();
    }

    private void RememberEditController(ShootButtonGroup target)
    {
        editController = target;
        editControllerId = target != null ? GlobalObjectId.GetGlobalObjectIdSlow(target).ToString() : string.Empty;
    }

    private void ResolveController()
    {
        if (changingPlayMode) return;
        if (Application.isPlaying)
        {
            // 跟隨場景中的執行期單例，保留試玩前的編輯目標。
            BindController(ShootButtonGroup.Instance);
            return;
        }
        if (Locked) return;
        if (editController == null && !string.IsNullOrEmpty(editControllerId)
            && GlobalObjectId.TryParse(editControllerId, out var id))
            editController = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as ShootButtonGroup;
        // 已指定的目標暫時不存在時等待它恢復，不改接其他控制器。
        if (editController == null && string.IsNullOrEmpty(editControllerId))
        {
            ShootButtonGroup candidate = null;
            foreach (var item in Resources.FindObjectsOfTypeAll<ShootButtonGroup>())
            {
                if (EditorUtility.IsPersistent(item) || !item.gameObject.scene.IsValid() || !item.gameObject.scene.isLoaded
                    || UnityEditor.SceneManagement.EditorSceneManager.IsPreviewSceneObject(item.gameObject)) continue;
                if (candidate != null) { candidate = null; break; }
                candidate = item;
            }
            if (candidate != null) RememberEditController(candidate);
        }
        BindController(editController);
    }

    private void BindController(ShootButtonGroup target)
    {
        if (ReferenceEquals(controller, target)) return;
        ReleaseData();
        controller = target;
    }

    private static ShootButtonGroup SelectedController() => Selection.activeGameObject == null
        ? null : Selection.activeGameObject.GetComponent<ShootButtonGroup>();

    private void OnSelectionChange()
    {
        // 編輯目標保持固定，拖入事件物件時不會跟著跳走。
        if (!Locked && !changingPlayMode && controller == null && string.IsNullOrEmpty(editControllerId))
            SetController(SelectedController());
        Repaint();
    }

    private void SetController(ShootButtonGroup next)
    {
        if (Locked || changingPlayMode) { ResolveController(); return; }
        if (controller == next) { Repaint(); return; }
        if (controller != null) data?.ApplyModifiedProperties();
        RememberEditController(next);
        ReleaseData();
        controller = next;
        selectedGroup = selectedOption = -1;
        collapsed.Clear();
        groupScroll = optionScroll = detailScroll = Vector2.zero;
        Repaint();
    }

    [SerializeField] private int detailTab;
    [SerializeField] private bool showConditions;
    [SerializeField] private bool showNg;

    private void OnGUI()
    {
        if (refreshAfterUndo)
        {
            if (Event.current.type != EventType.Layout) { Repaint(); return; }
            ReleaseData();
            refreshAfterUndo = false;
        }
        if (changingPlayMode)
        {
            EditorGUILayout.HelpBox("正在切換試玩模式，完成後會自動連接控制器。", MessageType.Info);
            return;
        }
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            using (new EditorGUI.DisabledScope(Locked))
            {
                var next = (ShootButtonGroup)EditorGUILayout.ObjectField(controller, typeof(ShootButtonGroup), true);
                if (next != controller) { SetController(next); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("使用選取物件", EditorStyles.toolbarButton))
                { SetController(SelectedController()); GUIUtility.ExitGUI(); }
            }
            showUnityFunctions = GUILayout.Toggle(showUnityFunctions, "顯示 Unity 內建功能", EditorStyles.toolbarButton);
        }
        if (controller == null)
        {
            EditorGUILayout.HelpBox("請指定場景中的 ShootButtonGroup。試玩時會自動跟隨執行中實例。", MessageType.Info);
            return;
        }
        if (data == null) data = new SerializedObject(controller);
        data.Update();
        detailTab = Mathf.Clamp(detailTab, 0, 1);
        if (Locked) EditorGUILayout.LabelField("目前 ID：" + (controller.CurrentID ?? "無") + "（試玩期間設定唯讀）");
        var groups = data.FindProperty("groups");
        // Undo 刪除 ID／選項後才修正失效索引，既有有效選取保持不變。
        if (selectedGroup >= groups.arraySize)
            selectedGroup = selectedOption = -1;
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(180)))
            {
                EditorGUILayout.LabelField("ID 清單", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(Locked))
                {
                    EditorGUILayout.LabelField("預設 ID", EditorStyles.miniLabel);
                    EditorGUILayout.PropertyField(data.FindProperty("defaultID"), GUIContent.none);
                }
                using (new EditorGUI.DisabledScope(Locked))
                    if (GUILayout.Button("新增 ID")) AddGroup(groups);
                using (var scroll = new EditorGUILayout.ScrollViewScope(groupScroll))
                {
                    groupScroll = scroll.scrollPosition;
                    for (int i = 0; i < groups.arraySize; i++)
                    {
                        string id = groups.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue;
                        string suffix = Application.isPlaying && id == controller.CurrentID ? " [目前]" : "";
                        if (GUILayout.Toggle(selectedGroup == i, (string.IsNullOrWhiteSpace(id) ? "未命名 ID" : id) + suffix, "Button") && selectedGroup != i)
                        {
                            // 切組會改變右側控制項數量，結束本次事件後重新 Layout。
                            Select(i, -1);
                        }
                    }
                }
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(220)))
            {
                if (selectedGroup >= 0 && selectedGroup < groups.arraySize)
                    DrawOptionNavigation(groups.GetArrayElementAtIndex(selectedGroup));
                else EditorGUILayout.LabelField("選擇 ID 後顯示選項", EditorStyles.wordWrappedMiniLabel);
            }
            using (new EditorGUILayout.VerticalScope())
            {
                using (var scroll = new EditorGUILayout.ScrollViewScope(detailScroll))
                {
                    detailScroll = scroll.scrollPosition;
                    if (selectedGroup >= 0 && selectedGroup < groups.arraySize)
                    {
                        var group = groups.GetArrayElementAtIndex(selectedGroup);
                        string id = group.FindPropertyRelative("id").stringValue;
                        using (new EditorGUI.DisabledScope(Locked))
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                EditorGUILayout.PropertyField(group.FindPropertyRelative("id"), new GUIContent("編輯 ID"));
                                if (GUILayout.Button("複製 ID", GUILayout.Width(76))) DuplicateGroup(groups, group);
                                if (GUILayout.Button("刪除 ID", GUILayout.Width(76)))
                                { groups.DeleteArrayElementAtIndex(selectedGroup); selectedGroup = -1; Commit(); }
                            }
                        }
                        if (string.IsNullOrWhiteSpace(id)) EditorGUILayout.HelpBox("ID 不可空白。", MessageType.Warning);
                        for (int i = 0; i < groups.arraySize; i++)
                            if (i != selectedGroup && groups.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id)
                            { EditorGUILayout.HelpBox("ID 重複，執行時使用第一筆。", MessageType.Warning); break; }
                        EditorGUILayout.Space(6);
                        if (detailTab == 0) DrawOptions(group, id);
                        else
                        {
                            EditorGUILayout.HelpBox("尚未開啟清單就到期時執行，包含等待清單開啟的延遲期間。", MessageType.Info);
                            DrawAction(group, id, "onTimeout", "逾時事件");
                        }
                    }
                    else EditorGUILayout.HelpBox("從左側選擇 ID，或新增一個 ID 開始設定。", MessageType.Info);
                }
            }
        }
        data.ApplyModifiedProperties();
    }

    private void DrawOptionNavigation(SerializedProperty group)
    {
        var options = group.FindPropertyRelative("options");
        selectedOption = Mathf.Clamp(selectedOption, -1, options.arraySize - 1);
        EditorGUILayout.LabelField("本地選項（" + (options.arraySize + 1) + "）", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(Locked))
        {
            if (GUILayout.Button("新增選項"))
            {
                int index = options.arraySize++;
                ResetOption(options.GetArrayElementAtIndex(index));
                Select(selectedGroup, index);
            }
        }
        using (var scroll = new EditorGUILayout.ScrollViewScope(optionScroll))
        {
            optionScroll = scroll.scrollPosition;
            var rowStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            for (int i = -1; i < options.arraySize; i++)
            {
                var item = i < 0 ? group : options.GetArrayElementAtIndex(i);
                string caption = item.FindPropertyRelative("label").stringValue;
                if (string.IsNullOrEmpty(caption)) caption = item.FindPropertyRelative("textKey").stringValue;
                caption = (i + 2) + ". " + (string.IsNullOrEmpty(caption) ? "未命名選項" : caption);
                bool selected = detailTab == 0 && selectedOption == i;
                if (GUILayout.Toggle(selected, new GUIContent(caption, caption), rowStyle, GUILayout.MinHeight(28)) && !selected)
                    Select(selectedGroup, i);
            }
        }
        using (new EditorGUI.DisabledScope(Locked || detailTab != 0))
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(selectedOption < 0))
                if (GUILayout.Button("上移")) SwapOptions(group, selectedOption, selectedOption - 1);
            using (new EditorGUI.DisabledScope(selectedOption >= options.arraySize - 1))
                if (GUILayout.Button("下移")) SwapOptions(group, selectedOption, selectedOption + 1);
            using (new EditorGUI.DisabledScope(options.arraySize == 0))
                if (GUILayout.Button("刪除選項"))
                {
                    if (selectedOption < 0)
                    {
                        Apply(group, Capture(options.GetArrayElementAtIndex(0), "選項", true));
                        options.DeleteArrayElementAtIndex(0);
                    }
                    else options.DeleteArrayElementAtIndex(selectedOption);
                    selectedOption = Mathf.Clamp(selectedOption, -1, options.arraySize - 1);
                    Commit();
                }
        }
        EditorGUILayout.LabelField("清單到期時，依順位選擇第一個可見且可點的選項。", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(6);
        if (GUILayout.Toggle(detailTab == 1, "未開清單逾時事件", "Button", GUILayout.Height(28)) && detailTab != 1)
        {
            detailTab = 1;
            detailScroll = Vector2.zero;
            Commit();
        }
    }

    private void DrawOptions(SerializedProperty group, string id)
    {
        var options = group.FindPropertyRelative("options");
        selectedOption = Mathf.Clamp(selectedOption, -1, options.arraySize - 1);
        EditorGUILayout.LabelField("選項 " + (selectedOption + 2) + " 設定", EditorStyles.boldLabel);
        EditorGUILayout.Space(4);
        var option = selectedOption < 0 ? group : options.GetArrayElementAtIndex(selectedOption);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        using (new EditorGUI.DisabledScope(Locked))
        {
            EditorGUILayout.LabelField("基本顯示", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            DrawField(option, "label", "選項備註");
            DrawField(option, "textKey", "文字 Key");
            DrawField(option, "iconName", "圖示");
            if (EditorGUI.EndChangeCheck()) Commit(false);
        }
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            bool hasConditions = option.FindPropertyRelative("visibilityFlag").objectReferenceValue != null
                || option.FindPropertyRelative("additionalVisibilityConditions").arraySize > 0
                || option.FindPropertyRelative("interactableFlag").objectReferenceValue != null;
            DrawSectionToggle(ref showConditions, "顯示與可點條件" + (hasConditions ? "（已設定）" : "（未設定）"));
            if (showConditions)
            using (new EditorGUI.DisabledScope(Locked))
            {
                EditorGUI.BeginChangeCheck();
                DrawField(option, "visibilityFlag", "顯示 Flag");
                DrawField(option, "invertVisibility", "反轉顯示 Flag");
                DrawField(option, "visibilityMatchMode", "顯示條件組合");
                DrawField(option, "additionalVisibilityConditions", "其他顯示條件");
                EditorGUILayout.Space(4);
                DrawField(option, "interactableFlag", "可點 Flag");
                DrawField(option, "invertInteractable", "反轉可點 Flag");
                if (EditorGUI.EndChangeCheck()) Commit(false);
            }
        }
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            bool hasNg = option.FindPropertyRelative("useNgClickEvent").boolValue
                || option.FindPropertyRelative("ngFlag").objectReferenceValue != null
                || option.FindPropertyRelative("iconName").stringValue == "Ng";
            DrawSectionToggle(ref showNg, "NG 狀態與分支" + (hasNg ? "（已設定）" : "（未設定）"));
            if (showNg)
            using (new EditorGUI.DisabledScope(Locked))
            {
                EditorGUI.BeginChangeCheck();
                DrawField(option, "ngFlag", "NG Flag");
                DrawField(option, "invertNgFlag", "反轉 NG Flag");
                DrawField(option, "useNgClickEvent", "NG 時改用獨立事件");
                if (EditorGUI.EndChangeCheck()) Commit(false);
            }
        }
        EditorGUILayout.Space(6);
        DrawAction(option, id + " / 選項 " + (selectedOption + 2), "onClick", "選項點擊事件");
        if (option.FindPropertyRelative("useNgClickEvent").boolValue)
            DrawAction(option, id + " / 選項 " + (selectedOption + 2), "onNgClick", "NG 選項點擊事件");
    }

    private static void DrawField(SerializedProperty option, string field, string label)
    {
        var property = option.FindPropertyRelative(field);
        EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), true);
    }

    private void DrawSectionToggle(ref bool expanded, string title)
    {
        bool next = EditorGUILayout.Foldout(expanded, title, true, EditorStyles.foldoutHeader);
        if (next == expanded) return;
        expanded = next;
        Commit();
    }

    private void SwapOptions(SerializedProperty group, int from, int to)
    {
        var options = group.FindPropertyRelative("options");
        var a = from < 0 ? group : options.GetArrayElementAtIndex(from);
        var b = to < 0 ? group : options.GetArrayElementAtIndex(to);
        var savedA = Capture(a, "選項", true);
        var savedB = Capture(b, "選項", true);
        Apply(a, savedB);
        Apply(b, savedA);
        Select(selectedGroup, to);
    }

    private void Select(int group, int option)
    {
        if (selectedGroup != group) optionScroll = Vector2.zero;
        detailTab = 0;
        detailScroll = Vector2.zero;
        selectedGroup = group;
        selectedOption = option;
        Commit();
    }

    private static void ResetOption(SerializedProperty option)
    {
        option.FindPropertyRelative("label").stringValue = string.Empty;
        option.FindPropertyRelative("textKey").stringValue = string.Empty;
        option.FindPropertyRelative("iconName").stringValue = "Heart";
        foreach (string name in new[] { "visibilityFlag", "interactableFlag", "ngFlag" })
            option.FindPropertyRelative(name).objectReferenceValue = null;
        foreach (string name in new[] { "invertVisibility", "invertInteractable", "useNgClickEvent" })
            option.FindPropertyRelative(name).boolValue = false;
        option.FindPropertyRelative("invertNgFlag").boolValue = true;
        option.FindPropertyRelative("visibilityMatchMode").intValue = 0;
        option.FindPropertyRelative("additionalVisibilityConditions").ClearArray();
        FlagConditionalEventEditor.ClearEvent(option.FindPropertyRelative("onClick"));
        FlagConditionalEventEditor.ClearEvent(option.FindPropertyRelative("onNgClick"));
    }

    private void DrawAction(SerializedProperty action, string id, string field, string title)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            var property = action.FindPropertyRelative(field);
            string source = controller.name + " / " + id;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                if (GUILayout.Button("複製全部", GUILayout.Width(80)))
                {
                    eventClipboard = Capture(property, source);
                    Commit();
                }
                using (new EditorGUI.DisabledScope(!CanPaste(eventClipboard)))
                    if (GUILayout.Button(new GUIContent("貼上覆蓋", eventClipboard == null ? "尚未複製事件" : "來源：" + eventClipboard.Label), GUILayout.Width(80)))
                        Paste(property, eventClipboard, false);
            }
            if (!drawers.TryGetValue(property.propertyPath, out FilteredUnityEventDrawer drawer))
            {
                drawer = new FilteredUnityEventDrawer(this, () => controller, () => showUnityFunctions, () => !Locked && !changingPlayMode, item => drawers.ContainsValue(item), Commit);
                drawers.Add(property.propertyPath, drawer);
            }
            var label = new GUIContent("事件清單");
            Rect eventRect = EditorGUILayout.GetControlRect(false, drawer.GetPropertyHeight(property, label));
            using (new EditorGUI.DisabledScope(Locked)) drawer.OnGUI(eventRect, property, label);
            var calls = property.FindPropertyRelative("m_PersistentCalls.m_Calls");
            int selected = drawer.SelectedIndex;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(selected < 0 || selected >= calls.arraySize))
                    if (GUILayout.Button("複製所選", GUILayout.Width(90)))
                    {
                        singleClipboard = Capture(calls.GetArrayElementAtIndex(selected), source + " / 第 " + (selected + 1) + " 項");
                        singleCondition = FlagConditionalEventEditor.CaptureCondition(calls, selected);
                        Commit();
                    }
                using (new EditorGUI.DisabledScope(!CanPaste(singleClipboard)))
                    if (GUILayout.Button(new GUIContent("貼上新增", singleClipboard == null ? "尚未複製單項事件" : "來源：" + singleClipboard.Label), GUILayout.Width(90)))
                        Paste(calls, singleClipboard, true);
                using (new EditorGUI.DisabledScope(Locked || selected < 0 || selected >= calls.arraySize))
                    if (GUILayout.Button("刪除所選", GUILayout.Width(90)))
                    {
                        FlagConditionalEventEditor.DeleteCall(calls, selected);
                        Commit();
                    }
            }
        }
    }

    private void AddGroup(SerializedProperty groups)
    {
        if (Locked) return;
        string id = UniqueName(groups, "新分組");
        int index = groups.arraySize++;
        var group = groups.GetArrayElementAtIndex(index);
        group.FindPropertyRelative("id").stringValue = id;
        // Unity 擴充清單可能複製上一組，新增 ID 時明確清空事件。
        ResetOption(group);
        FlagConditionalEventEditor.ClearEvent(group.FindPropertyRelative("onTimeout"));
        group.FindPropertyRelative("options").ClearArray();
        collapsed.Remove(index);
        Select(index, -1);
    }

    private void DuplicateGroup(SerializedProperty groups, SerializedProperty source)
    {
        if (Locked) return;
        string id = UniqueName(groups, source.FindPropertyRelative("id").stringValue + "_副本");
        var snapshot = Capture(source, id);
        int index = groups.arraySize++;
        var copy = groups.GetArrayElementAtIndex(index);
        Apply(copy, snapshot);
        copy.FindPropertyRelative("id").stringValue = id;
        collapsed.Remove(index);
        Select(index, -1);
    }

    private static string UniqueName(SerializedProperty groups, string prefix)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < groups.arraySize; i++) names.Add(groups.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue);
        string name = prefix;
        int suffix = 2;
        while (names.Contains(name)) name = prefix + suffix++;
        return name;
    }

    private bool CanPaste(Snapshot snapshot) => !Locked && snapshot != null && !snapshot.FromPlay;

    private void Paste(SerializedProperty destination, Snapshot snapshot, bool append)
    {
        if (!CanPaste(snapshot)) return;
        // 貼上前完整檢查物件參照，避免跨場景或已卸載的物件留下無效事件。
        foreach (var value in snapshot.Values)
        {
            if (value.Type != SerializedPropertyType.ObjectReference || ReferenceEquals(value.Data, null)) continue;
            var reference = (UnityEngine.Object)value.Data;
            if (reference == null) { ShowNotification(new GUIContent("來源物件已失效，請重新複製事件。")); return; }
            if (EditorUtility.IsPersistent(reference)) continue;
            var referencedObject = reference as GameObject;
            if (reference is Component component) referencedObject = component.gameObject;
            if (EditorUtility.IsPersistent(controller) || referencedObject == null || referencedObject.scene != controller.gameObject.scene)
            { ShowNotification(new GUIContent("事件含其他場景或 Prefab Stage 參照，無法貼入目前目標。")); return; }
        }
        if (append)
        {
            int index = destination.arraySize++;
            FlagConditionalEventEditor.PasteCondition(destination, index, singleCondition);
            destination = destination.GetArrayElementAtIndex(index);
        }
        Apply(destination, snapshot);
        Commit();
    }

    // 擷取值與 Unity 物件參照，避免來源變動或陣列擴充使剪貼簿失效。
    private static Snapshot Capture(SerializedProperty property, string label, bool optionOnly = false)
    {
        var result = new Snapshot { Label = label, FromPlay = EditorApplication.isPlayingOrWillChangePlaymode };
        string childPrefix = property.propertyPath + ".";
        int rootDepth = property.depth;
        var iterator = property.Copy();
        bool children = true;
        // 複製整組或單一事件時，都只能讀取指定根節點的子欄位。
        while (iterator.Next(children) && iterator.depth > rootDepth)
        {
            string path = iterator.propertyPath;
            if (!path.StartsWith(childPrefix, StringComparison.Ordinal)) break;
            if (optionOnly && iterator.depth == rootDepth + 1
                && (iterator.name == "id" || iterator.name == "options"
                    || iterator.name == "onTimeout"))
            {
                children = false;
                continue;
            }
            children = iterator.propertyType == SerializedPropertyType.Generic;
            var value = new Value { Path = path.Substring(childPrefix.Length),
                Type = iterator.propertyType, IsArray = iterator.isArray && iterator.propertyType != SerializedPropertyType.String };
            if (value.IsArray) value.Data = iterator.arraySize;
            else switch (value.Type)
            {
                case SerializedPropertyType.Generic:
                case SerializedPropertyType.ArraySize: continue;
                case SerializedPropertyType.Integer: value.Data = iterator.longValue; break;
                case SerializedPropertyType.Boolean: value.Data = iterator.boolValue; break;
                case SerializedPropertyType.Float: value.Data = iterator.doubleValue; break;
                case SerializedPropertyType.String: value.Data = iterator.stringValue; break;
                case SerializedPropertyType.Enum: value.Data = iterator.intValue; break;
                case SerializedPropertyType.ObjectReference: value.Data = iterator.objectReferenceValue; break;
                default: throw new NotSupportedException("不支援的事件欄位：" + value.Type);
            }
            result.Values.Add(value);
        }
        return result;
    }

    private static void Apply(SerializedProperty property, Snapshot snapshot)
    {
        foreach (var value in snapshot.Values)
        {
            var destination = property.FindPropertyRelative(value.Path);
            if (value.IsArray) destination.arraySize = (int)value.Data;
            else switch (value.Type)
            {
                case SerializedPropertyType.Integer: destination.longValue = (long)value.Data; break;
                case SerializedPropertyType.Boolean: destination.boolValue = (bool)value.Data; break;
                case SerializedPropertyType.Float: destination.doubleValue = (double)value.Data; break;
                case SerializedPropertyType.String: destination.stringValue = (string)value.Data; break;
                case SerializedPropertyType.Enum: destination.intValue = (int)value.Data; break;
                case SerializedPropertyType.ObjectReference: destination.objectReferenceValue = (UnityEngine.Object)value.Data; break;
            }
        }
    }

    private void Commit() => Commit(true);

    private void Commit(bool clearFocus)
    {
        // SerializedObject 負責 Undo、場景 dirty 與 Prefab override。
        data.ApplyModifiedProperties();
        drawers.Clear();
        // 文字編輯時保留焦點；切換選項或增刪事件才清除，避免每打一字就失焦。
        if (clearFocus) GUI.FocusControl(null);
        Repaint();
        GUIUtility.ExitGUI();
    }
}
