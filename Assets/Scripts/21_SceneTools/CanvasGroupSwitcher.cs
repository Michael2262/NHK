using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 依 ID 立即切換 CanvasGroup，同一控制器最多顯示一組。
/// 保持目標物件啟用，由本元件獨占控制透明度與互動；設定於首次使用時建立快照。
/// 場景內的選擇狀態不寫入存檔，停用再啟用時保留選擇。
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Scene Tools/Canvas Group Switcher")]
public sealed class CanvasGroupSwitcher : MonoBehaviour
{
    [Serializable]
    public sealed class GroupBinding
    {
        [Tooltip("唯一 ID，區分大小寫，不可空白或帶有頭尾空白。")]
        public string id;

        [Tooltip("要控制的 CanvasGroup。各組請使用獨立面板，避免互為父子而受父層透明度影響。")]
        public CanvasGroup canvasGroup;
    }

    [Header("ID 與 CanvasGroup 綁定")]
    [SerializeField] private List<GroupBinding> groups = new List<GroupBinding>();

    [Header("初始顯示")]
    [Tooltip("留空表示全部隱藏；只在首次初始化時套用。")]
    [SerializeField] private string initialID = string.Empty;

    private readonly Dictionary<string, CanvasGroup> bindings =
        new Dictionary<string, CanvasGroup>(StringComparer.Ordinal);
    private readonly HashSet<CanvasGroup> targets = new HashSet<CanvasGroup>();
    private SelectionModel model;

    /// <summary>目前選擇的 ID；尚未初始化或全部隱藏時為空字串。</summary>
    public string CurrentID => model != null ? model.CurrentID : string.Empty;

    private void Awake() => EnsureInitialized();

    private void OnEnable()
    {
        EnsureInitialized();
        ApplyVisibility();
    }

    /// <summary>先隱藏其他組，再顯示指定組；無效 ID 保留原狀，同 ID 不重複切換。</summary>
    public void Show(string id)
    {
        EnsureInitialized();
        if (!TryGetTarget(id, out _)) return;
        if (model.Show(id)) ApplyVisibility();
    }

    /// <summary>只關閉目前符合指定 ID 的組，不影響其他選擇。</summary>
    public void Hide(string id)
    {
        EnsureInitialized();
        if (model.Hide(id)) ApplyVisibility();
    }

    /// <summary>隱藏所有綁定目標並清空目前 ID。</summary>
    public void HideAll()
    {
        EnsureInitialized();
        model.HideAll();
        ApplyVisibility();
    }

    private void EnsureInitialized()
    {
        if (model != null) return;
        model = new SelectionModel();
        var assignedTargets = new HashSet<CanvasGroup>();
        if (groups != null)
        {
            for (int i = 0; i < groups.Count; i++)
            {
                GroupBinding entry = groups[i];
                if (entry == null || entry.canvasGroup == null)
                {
                    Debug.LogWarning($"[CanvasGroupSwitcher] 第 {i + 1} 筆未綁定 CanvasGroup，已略過。", this);
                    continue;
                }

                // 無效 ID 的目標也納入隱藏範圍，避免初始 Alpha 導致多組同時顯示。
                targets.Add(entry.canvasGroup);
                if (string.IsNullOrWhiteSpace(entry.id) || entry.id != entry.id.Trim())
                {
                    Debug.LogWarning($"[CanvasGroupSwitcher] 第 {i + 1} 筆 ID 不可空白或帶有頭尾空白，已略過。", this);
                    continue;
                }
                if (bindings.ContainsKey(entry.id))
                {
                    Debug.LogWarning($"[CanvasGroupSwitcher] ID「{entry.id}」重複，保留第一筆有效綁定。", this);
                    continue;
                }
                if (!assignedTargets.Add(entry.canvasGroup))
                {
                    Debug.LogWarning($"[CanvasGroupSwitcher] ID「{entry.id}」的 CanvasGroup 已綁定其他 ID，已略過。", this);
                    continue;
                }
                bindings.Add(entry.id, entry.canvasGroup);
            }
        }

        if (!string.IsNullOrEmpty(initialID) && TryGetTarget(initialID, out _))
            model.Show(initialID);
        ApplyVisibility();
    }

    private bool TryGetTarget(string id, out CanvasGroup target)
    {
        target = null;
        if (!string.IsNullOrWhiteSpace(id) && bindings.TryGetValue(id, out target) && target != null)
            return true;

        Debug.LogWarning($"[CanvasGroupSwitcher] 找不到有效的 CanvasGroup ID「{id}」，保留目前選擇。", this);
        return false;
    }

    private void ApplyVisibility()
    {
        bindings.TryGetValue(model.CurrentID, out CanvasGroup selected);
        // 完成所有隱藏後才顯示新組，不依賴清單的排列順序。
        foreach (CanvasGroup target in targets)
            if (target != null && target != selected) SetVisible(target, false);
        if (selected != null) SetVisible(selected, true);
    }

    private static void SetVisible(CanvasGroup target, bool visible)
    {
        target.alpha = visible ? 1f : 0f;
        target.interactable = visible;
        target.blocksRaycasts = visible;
    }

    /// <summary>純 C# 選擇狀態；綁定驗證與 CanvasGroup 顯示由外層視圖處理。</summary>
    private sealed class SelectionModel
    {
        public string CurrentID { get; private set; } = string.Empty;

        public bool Show(string id)
        {
            if (string.Equals(CurrentID, id, StringComparison.Ordinal)) return false;
            CurrentID = id;
            return true;
        }

        public bool Hide(string id)
        {
            if (CurrentID.Length == 0 || !string.Equals(CurrentID, id, StringComparison.Ordinal))
                return false;
            HideAll();
            return true;
        }

        public void HideAll() => CurrentID = string.Empty;
    }
}
