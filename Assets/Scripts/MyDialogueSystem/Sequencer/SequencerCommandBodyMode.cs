using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// BodyMode(Sister, Weekend) 切換角色或立繪連動群組的服裝。
    /// BodyMode(All, Weekend) 切換全部角色的服裝，All 為保留字，不分大小寫。
    /// </summary>
    public class SequencerCommandBodyMode : SequencerCommand
    {
        public void Awake()
        {
            string target = GetParameter(0);
            string mode = GetParameter(1);
            if (parameters == null || parameters.Length != 2 ||
                string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(mode))
                Debug.LogWarning("[BodyMode] 請指定角色 ID、群組或 All 及服裝名稱，例如 BodyMode(Sister, Weekend) 或 BodyMode(All, Weekend)。");
            else if (string.Equals(target, "All", System.StringComparison.OrdinalIgnoreCase))
                BodyModeCommands.SetAll(mode);
            else
                BodyModeCommands.Set(target, mode);

            Stop();
        }
    }
}
