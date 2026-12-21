using UnityEngine;

/// <summary>FSM、對話與舊版 C# 入口共用的換裝操作。角色 ID 可在沒有立繪的場景使用。</summary>
public static class BodyModeCommands
{
    public static void Set(string idOrGroup, string mode)
    {
        if (string.IsNullOrWhiteSpace(idOrGroup) || string.IsNullOrWhiteSpace(mode))
        {
            Debug.LogWarning("[VisualMode] 請指定角色 ID 或群組，以及 Body Mode。");
            return;
        }

        var service = GameStatusService.Instance;
        var tachie = TachieController.Instance;
        if (service == null || service.VisualMode == null)
        {
            // 保留獨立試玩立繪場景的行為，此時沒有可寫入的存檔狀態。
            if (tachie != null) tachie.SetLocalMode(idOrGroup, mode);
            else Debug.LogWarning("[VisualMode] GameStatusService 尚未初始化，無法設定服裝。");
            return;
        }

        // 群組由現有場景定義，存檔仍逐角色記錄。
        if (tachie != null) tachie.BindService();
        var members = tachie != null ? tachie.ResolveIDs(idOrGroup) : null;
        if (members == null)
        {
            service.VisualMode.SetBodyMode(idOrGroup, mode);
            return;
        }
        foreach (var id in members) service.VisualMode.SetBodyMode(id, mode);
    }

    public static void SetAll(string mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            Debug.LogWarning("[VisualMode] 請指定 Body Mode。");
            return;
        }

        var service = GameStatusService.Instance;
        var tachie = TachieController.Instance;
        if (service == null || service.VisualMode == null)
        {
            if (tachie == null) Debug.LogWarning("[VisualMode] GameStatusService 尚未初始化，無法設定所有角色的服裝。");
            else tachie.SetLocalModeAll(mode);
            return;
        }
        // 有立繪名單時維持原 ModeAll 的範圍，避免替其他角色寫入不適用的服裝。
        if (tachie != null && tachie.ActorIDs.Count > 0)
        {
            tachie.BindService();
            foreach (var id in tachie.ActorIDs) service.VisualMode.SetBodyMode(id, mode);
            return;
        }
        service.VisualMode.SetBodyModeAll(service.Heroines.Keys, mode);
    }
}
