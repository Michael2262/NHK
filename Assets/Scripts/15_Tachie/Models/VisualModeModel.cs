using System.Collections.Generic;

/// <summary>
/// 視覺 mode 的真相來源（Model，純 C# 類別，由 GameStatusService 持有）。
///
/// 管理三種「呈現變體」狀態：
/// 1. 立繪與 Spine 共用的角色 Body Mode，只記錄明確指定的服裝。
///    沒有紀錄時，立繪和各個 Spine 分別使用自己的預設。
/// 2. 全域 BG mode
/// 3. 全域 CG mode
///
/// 換裝指令寫入本 Model，立繪與 Spine 監聽變更，並在初始化及讀檔時讀回套用。
/// </summary>
public class VisualModeModel
{
    public const string DEFAULT_MODE = "Default";

    // characterID → mode（不分大小寫）
    private readonly Dictionary<string, string> _bodyModes =
        new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

    public string BgMode { get; private set; } = DEFAULT_MODE;
    public string CgMode { get; private set; } = DEFAULT_MODE;

    // ==========================================================
    // 立繪與 Spine 共用的 Body Mode
    // ==========================================================

    // 只通知一般換裝與清除。讀檔及新遊戲由 OnGameStatusLoaded 統一刷新。
    public event System.Action<string> OnBodyModeChanged;

    public void SetBodyMode(string characterID, string mode)
    {
        if (string.IsNullOrWhiteSpace(characterID) || string.IsNullOrWhiteSpace(mode)) return;
        if (_bodyModes.TryGetValue(characterID, out var current) &&
            string.Equals(current, mode, System.StringComparison.OrdinalIgnoreCase)) return;
        _bodyModes[characterID] = mode;
        OnBodyModeChanged?.Invoke(characterID);
    }

    /// <summary>沒有場景角色名單時，套用到所有女主角與已有服裝紀錄的角色。</summary>
    public void SetBodyModeAll(IEnumerable<string> heroineIDs, string mode)
    {
        // 通知期間可能修改字典，先取得這次換裝的角色清單。
        var ids = new HashSet<string>(_bodyModes.Keys, _bodyModes.Comparer);
        ids.UnionWith(heroineIDs);
        foreach (var id in ids) SetBodyMode(id, mode);
    }

    public bool TryGetBodyMode(string characterID, out string mode)
    {
        mode = null;
        if (string.IsNullOrEmpty(characterID)) return false;
        return _bodyModes.TryGetValue(characterID, out mode);
    }

    public void ClearBodyMode(string characterID)
    {
        if (string.IsNullOrEmpty(characterID)) return;
        if (_bodyModes.Remove(characterID)) OnBodyModeChanged?.Invoke(characterID);
    }

    // ==========================================================
    // 全域 BG / CG mode
    // ==========================================================

    public void SetBgMode(string mode)
    {
        if (!string.IsNullOrEmpty(mode)) BgMode = mode;
    }

    public void SetCgMode(string mode)
    {
        if (!string.IsNullOrEmpty(mode)) CgMode = mode;
    }

    // ==========================================================
    // 生命週期
    // ==========================================================

    /// <summary>開新遊戲：全部回歸預設。</summary>
    public void NewGame()
    {
        _bodyModes.Clear();
        BgMode = DEFAULT_MODE;
        CgMode = DEFAULT_MODE;
    }

    // ==========================================================
    // 存檔對接
    // ==========================================================

    public VisualModeSaveData ToSaveData()
    {
        var data = new VisualModeSaveData
        {
            BgMode = BgMode,
            CgMode = CgMode
        };

        foreach (var kvp in _bodyModes)
        {
            data.BodyModeActorIDs.Add(kvp.Key);
            data.BodyModeValues.Add(kvp.Value);
        }

        return data;
    }

    public void LoadFromSaveData(VisualModeSaveData data)
    {
        // null（舊存檔沒有此欄位）→ 視為全部預設
        if (data == null)
        {
            NewGame();
            return;
        }

        _bodyModes.Clear();

        if (data.BodyModeActorIDs != null && data.BodyModeValues != null &&
            data.BodyModeActorIDs.Count == data.BodyModeValues.Count)
        {
            for (int i = 0; i < data.BodyModeActorIDs.Count; i++)
            {
                string id = data.BodyModeActorIDs[i];
                string mode = data.BodyModeValues[i];
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(mode))
                    _bodyModes[id] = mode;
            }
        }
        else
        {
            UnityEngine.Debug.LogError("[VisualModeModel] 存檔損壞：BodyModeActorIDs 與 BodyModeValues 長度不匹配或為 null！");
        }

        BgMode = string.IsNullOrEmpty(data.BgMode) ? DEFAULT_MODE : data.BgMode;
        CgMode = string.IsNullOrEmpty(data.CgMode) ? DEFAULT_MODE : data.CgMode;
    }
}
