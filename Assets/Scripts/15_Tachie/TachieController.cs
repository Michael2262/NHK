using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;

/// <summary>
/// 連動群組資料結構：同一群組內的角色，外觀操作會自動同步。
/// </summary>
[System.Serializable]
public class TachieLinkGroup
{
    [Tooltip("群組名稱，方便辨識用")]
    public string groupName;
    [Tooltip("群組內所有角色的 ID")]
    public List<string> memberIDs = new List<string>();
}

public class TachieController : MonoBehaviour
{
    // Singleton Instance單例
    public static TachieController Instance { get; private set; }
    private GameStatusService service;

    [Header("角色清單 (手動拉入場景中的 Actor)")]
    public List<TachieActor> actorList = new List<TachieActor>();

    [Header("連動群組設定")]
    [Tooltip("同一組內的角色，外觀類操作 (Body/Eye/Mouth 等) 會自動同步")]
    public List<TachieLinkGroup> linkGroups = new List<TachieLinkGroup>();

    [Header("全域位置設定")]
    [Tooltip("角色到左側時的 X 座標")]
    public float leftPosX = -500f;
    [Tooltip("角色到右側時的 X 座標")]
    public float rightPosX = 500f;

    [Header("全域時間設定")]
    public float defaultFadeDuration = 0.4f;
    public float defaultMoveDuration = 0.5f;
    [Tooltip("縮放 (正常/縮小) 的預設過渡時間")]
    public float defaultScaleDuration = 0.25f;
    [Tooltip("嚇到晃動的預設持續時間")]
    public float defaultShockDuration = 0.4f;
    [Tooltip("HideAndClear 淡出完成後，額外多等的緩衝秒數（確保沒有殘餘動態被玩家看到）")]
    public float defaultClearBufferDelay = 0.08f;

    // 內部查詢字典：Key = characterID, Value = TachieActor(不分大小寫)
    private Dictionary<string, TachieActor> actorDict = new Dictionary<string, TachieActor>(System.StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyCollection<string> ActorIDs => actorDict.Keys;

    // 連動查詢字典：Key = groupName, Value = 群組內所有角色ID列表
    private Dictionary<string, List<string>> groupDict = new Dictionary<string, List<string>>(System.StringComparer.OrdinalIgnoreCase);

    // HideAndClear 的待執行歸零：Key = 角色, Value = 該角色的等待協程（每個角色各自一條，互不影響）
    private readonly Dictionary<TachieActor, Coroutine> pendingResets = new Dictionary<TachieActor, Coroutine>();



    private void Awake()
    {
        // 單例防呆邏輯
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("發現多個 TachieController，已刪除多餘的實例。");
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // 如果你的立繪系統需要跨場景保留，可以解開下一行代碼
        // DontDestroyOnLoad(gameObject);

        InitActors();
        BindService();
    }

    // 直接試玩時，服務可能比立繪晚載入。換裝前也要能補上訂閱。
    internal void BindService()
    {
        if (service != null) return;
        service = GameStatusService.Instance;
        if (service == null || service.VisualMode == null)
        {
            service = null;
            return;
        }
        service.VisualMode.OnBodyModeChanged += ApplyModeFromModel;
        service.OnGameStatusLoaded += ApplyModesFromModel;
        ApplyModesFromModel();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (ReferenceEquals(service, null)) return;
        service.VisualMode.OnBodyModeChanged -= ApplyModeFromModel;
        service.OnGameStatusLoaded -= ApplyModesFromModel;
    }

    /// <summary>切換場景、讀檔或開新遊戲時，沒有服裝紀錄的角色也要重設。</summary>
    private void ApplyModesFromModel()
    {
        foreach (var id in actorDict.Keys) ApplyModeFromModel(id);
    }

    private void ApplyModeFromModel(string id)
    {
        if (!actorDict.TryGetValue(id, out var actor) || actor == null) return;
        if (service.VisualMode.TryGetBodyMode(id, out string mode)) actor.SetMode(mode);
        else actor.ResetBodyMode();
    }

    private void InitActors()
    {
        actorDict.Clear();
        foreach (var actor in actorList)
        {
            if (actor == null) continue;

            if (!actorDict.ContainsKey(actor.characterID))
            {
                actorDict.Add(actor.characterID, actor);
                actor.canvasGroup.alpha = 0;// 防呆：初始將 Alpha 設為 0
            }
            else
            {
                Debug.LogWarning($"重複的角色 ID: {actor.characterID}，請檢查 Inspector 設定");
            }
        }

        // 建立群組查詢表：Key = groupName, Value = 成員ID列表
        groupDict.Clear();
        foreach (var group in linkGroups)
        {
            if (string.IsNullOrEmpty(group.groupName) || group.memberIDs == null || group.memberIDs.Count < 2) continue;

            if (groupDict.ContainsKey(group.groupName))
            {
                Debug.LogWarning($"[TachieController] 重複的群組名稱: {group.groupName}");
                continue;
            }

            // 確保 groupName 不會與任何角色 ID 衝突
            if (actorDict.ContainsKey(group.groupName))
            {
                Debug.LogError($"[TachieController] 群組名稱 '{group.groupName}' 與角色 ID 衝突，請更換名稱！");
                continue;
            }

            groupDict.Add(group.groupName, new List<string>(group.memberIDs));
        }
    }

    private TachieActor GetActor(string id)
    {
        if (actorDict.TryGetValue(id, out TachieActor actor)) return actor;
        Debug.LogError($"[TachieController] 找不到角色: {id}");
        return null;
    }

    /// <summary>
    /// 解析 ID：如果是群組名稱，回傳群組內所有成員 ID；如果是角色 ID，只回傳該角色自己。
    /// </summary>
    internal IReadOnlyList<string> ResolveIDs(string id)
    {
        // 優先查群組
        if (groupDict.TryGetValue(id, out var members))
            return members;

        // 否則當作單一角色 ID
        return null;
    }

    /// <summary>
    /// 對指定 ID 執行外觀操作。
    /// - 若 ID 是群組名稱 → 對群組內所有成員執行（連動）
    /// - 若 ID 是角色 ID → 只對該角色執行（不連動）
    /// 連動角色若找不到對應素材名稱，TachieActor 內部會 LogWarning 並跳過，不會報錯。
    /// </summary>
    private void ExecuteAppearance(string id, System.Action<string> operation)
    {
        var groupMembers = ResolveIDs(id);
        if (groupMembers != null)
        {
            // 是群組 → 對所有成員執行
            foreach (var memberID in groupMembers)
                operation(memberID);
        }
        else
        {
            // 是單一角色
            operation(id);
        }
    }

    // ========== API 介面 ==========

    // --- 1. 顯示/隱藏 (不連動) ---
    public void SetVisibility(string id, bool isVisible, float duration = -1)
    {
        float dur = duration < 0 ? defaultFadeDuration : duration;
        var actor = GetActor(id);
        if (actor == null) return;

        // 又要顯示了 → 取消還沒跑完的歸零，免得淡入到一半被瞬間拉回原位
        if (isVisible) CancelPendingReset(actor);

        actor.Fade(isVisible ? 1f : 0f, dur);
    }

    // --- 2. 細分面部控制 API (有連動) ---

    // 換眉毛
    public void ChangeEyebrow(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeEyebrow(name));
    }

    // 換眼睛
    public void ChangeEye(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeEye(name));
    }

    // 換嘴巴
    public void ChangeMouth(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeMouth(name));
    }

    // 換腮紅
    public void ChangeBlush(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeBlush(name));
    }

    // 換其他特徵 (如汗水、青筋、眼鏡等)
    public void ChangeOther(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeOther(name));
    }

    // 換最上層特徵 (如眼鏡、帽子等覆蓋在臉部上方的物件)
    public void ChangeAbove(string id, string name)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeAbove(name));
    }

    // 一次性更換表情組合的便捷方法 (有連動)
    public void ChangeFullFace(string id, string eye, string mouth, string eyebrow = "Normal", string blush = "None")
    {
        ExecuteAppearance(id, linkId =>
        {
            var actor = GetActor(linkId);
            if (actor != null)
            {
                actor.ChangeEye(eye);
                actor.ChangeMouth(mouth);
                actor.ChangeEyebrow(eyebrow);
                actor.ChangeBlush(blush);
            }
        });
    }

    // --- 3. 換身體 (有連動) ---
    public void ChangeBody(string id, string bodyName)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ChangeBody(bodyName));
    }

    // --- 3.2 保留舊版換裝入口，統一交給 BodyModeCommands ---
    public void SetMode(string id, string modeName) => BodyModeCommands.Set(id, modeName);
    public void SetModeAll(string modeName) => BodyModeCommands.SetAll(modeName);

    // 僅供沒有 GameStatusService 的立繪測試場景使用。
    internal void SetLocalMode(string id, string modeName)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.SetMode(modeName));
    }

    internal void SetLocalModeAll(string modeName)
    {
        foreach (var actor in actorDict.Values) actor.SetMode(modeName);
    }

    // --- 3.5 套用表情預設 (有連動) ---
    public void ChangeExpression(string id, string presetName)
    {
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ApplyExpression(presetName));
    }

    // --- 4. 移動與位置控制 (不連動) ---

    // 移動 X 值
    public void MoveToX(string id, float xValue, float duration = -1)
    {
        float dur = duration < 0 ? defaultMoveDuration : duration;
        GetActor(id)?.MoveX(xValue, dur);
    }

    // 回原位 (X=0)
    public void MoveToCenter(string id, float duration = -1)
    {
        MoveToX(id, 0, duration);
    }

    // 到右側位
    public void MoveToRight(string id, float duration = -1)
    {
        MoveToX(id, rightPosX, duration);
    }

    // 到左側位
    public void MoveToLeft(string id, float duration = -1)
    {
        MoveToX(id, leftPosX, duration);
    }

    // --- 4.5 縮放控制 (有連動) ---
    // 縮放作用在 bodyImage 那層，臉部圖層是它的子物件，所以會一起縮。

    /// <summary>切成縮小 (smallScale) 或正常 (normalScale)。</summary>
    public void SetSmall(string id, bool isSmall, float duration = -1)
    {
        float dur = duration < 0 ? defaultScaleDuration : duration;
        ExecuteAppearance(id, linkId => GetActor(linkId)?.SetSmall(isSmall, dur));
    }

    /// <summary>縮小。</summary>
    public void ScaleSmall(string id, float duration = -1) => SetSmall(id, true, duration);

    /// <summary>回到正常大小。</summary>
    public void ScaleNormal(string id, float duration = -1) => SetSmall(id, false, duration);

    /// <summary>直接指定倍率（不受 normal/small 兩段限制）。</summary>
    public void ScaleTo(string id, float scale, float duration = -1)
    {
        float dur = duration < 0 ? defaultScaleDuration : duration;
        ExecuteAppearance(id, linkId => GetActor(linkId)?.ScaleTo(scale, dur));
    }

    // --- 4.6 嚇到 (上下晃動一下，有連動) ---
    public void Shock(string id, float duration = -1, float strength = -1, int vibrato = -1)
    {
        float dur = duration < 0 ? defaultShockDuration : duration;
        ExecuteAppearance(id, linkId => GetActor(linkId)?.Shock(dur, strength, vibrato));
    }

    // --- 5. 全部消失並回到原位 (不連動，因為本來就是全部角色) ---
    // 注意：這是「邊淡出邊移動回原位」，玩家看得到位移過程。
    // 不希望被看到變化過程時請改用 HideAndClearAll。
    public void ClearAll(float duration = -1)
    {
        float dur = duration < 0 ? defaultFadeDuration : duration;
        foreach (var actor in actorDict.Values)
        {
            CancelPendingReset(actor);
            actor.Fade(0, dur);
            actor.MoveX(0, dur);
            // 一併還原縮放與晃動位移，避免縮小狀態殘留到下一段劇情
            actor.StopShock();
            actor.SetSmall(false, 0f);
        }
    }

    // --- 5.5 先原地淡出，完全看不見之後才歸零 ---
    // 流程：原地 Fade(0) → 等 fade 時間 + 緩衝秒數 → 瞬間把位置/縮放/晃動歸零。
    // 因為歸零時 alpha 已經是 0，玩家不會看到任何位移或縮放的變化過程。

    /// <summary>全部角色：先原地淡出，看不見之後才歸零。</summary>
    public void HideAndClearAll(float duration = -1, float extraDelay = -1)
    {
        StartHideAndClear(new List<TachieActor>(actorDict.Values), duration, extraDelay);
    }

    /// <summary>指定角色或群組：先原地淡出，看不見之後才歸零。</summary>
    public void HideAndClear(string id, float duration = -1, float extraDelay = -1)
    {
        var targets = new List<TachieActor>();
        var members = ResolveIDs(id);

        if (members != null)
        {
            foreach (var memberID in members)
            {
                var member = GetActor(memberID);
                if (member != null) targets.Add(member);
            }
        }
        else
        {
            var actor = GetActor(id);
            if (actor != null) targets.Add(actor);
        }

        StartHideAndClear(targets, duration, extraDelay);
    }

    private void StartHideAndClear(List<TachieActor> targets, float duration, float extraDelay)
    {
        if (targets == null || targets.Count == 0) return;

        float dur = duration < 0 ? defaultFadeDuration : duration;
        float delay = extraDelay < 0 ? defaultClearBufferDelay : extraDelay;

        foreach (var actor in targets)
        {
            if (actor == null) continue;

            CancelPendingReset(actor);          // 蓋掉上一次還沒完成的排程
            actor.Fade(0f, dur);                // 原地淡出，不移動、不縮放
            pendingResets[actor] = StartCoroutine(HideThenResetRoutine(actor, dur + delay));
        }
    }

    private IEnumerator HideThenResetRoutine(TachieActor actor, float waitSeconds)
    {
        // 用縮放時間 (WaitForSeconds) 與 DOTween 的預設一致：暫停遊戲時兩邊會一起停
        yield return new WaitForSeconds(waitSeconds);

        pendingResets.Remove(actor);
        if (actor == null) yield break;

        // 等待期間又被叫出來顯示 → 放棄歸零，避免玩家看到瞬移
        if (actor.canvasGroup != null && actor.canvasGroup.alpha > 0.01f) yield break;

        ResetActorInstant(actor);
    }

    /// <summary>瞬間把位置、縮放、晃動全部歸零（假設此時角色是看不見的）。</summary>
    private void ResetActorInstant(TachieActor actor)
    {
        actor.StopShock();
        actor.SetSmall(false, 0f);
        actor.MoveX(0f, 0f);
    }

    private void CancelPendingReset(TachieActor actor)
    {
        if (actor == null) return;
        if (!pendingResets.TryGetValue(actor, out var routine)) return;

        if (routine != null) StopCoroutine(routine);
        pendingResets.Remove(actor);
    }
}