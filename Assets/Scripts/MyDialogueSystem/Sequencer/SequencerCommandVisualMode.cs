using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// VisualMode(Body, Sister, Uniform) 切換角色或立繪連動群組的服裝。
    /// VisualMode(BodyAll, Uniform) 切換全部角色的服裝。
    /// </summary>
    public class SequencerCommandVisualMode : SequencerCommand
    {
        public void Awake()
        {
            string action = GetParameter(0);
            if (string.Equals(action, "Body", System.StringComparison.OrdinalIgnoreCase))
                BodyModeCommands.Set(GetParameter(1), GetParameter(2));
            else if (string.Equals(action, "BodyAll", System.StringComparison.OrdinalIgnoreCase))
                BodyModeCommands.SetAll(GetParameter(1));
            else
                Debug.LogWarning($"[VisualMode] 未知動作「{action}」，請使用 Body 或 BodyAll。");

            Stop();
        }
    }
}
