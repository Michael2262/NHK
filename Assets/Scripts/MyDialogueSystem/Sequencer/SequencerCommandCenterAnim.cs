using UnityEngine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// CenterAnim(動畫ID, [auto/true、wait 或 shoot/false])。
    /// 預設播完自動下一句；wait 播完等點擊；shoot 發起播放後立即結束指令。
    /// </summary>
    public sealed class SequencerCommandCenterAnim : SequencerCommand
    {
        private CenterAnimationPlayer player;
        private NhkContinueButtonSession session;
        private long requestID;
        private bool autoAdvance;
        private bool ownsPlayback;
        private bool boundToLine;
        private Subtitle ownerSubtitle;

        public void Awake()
        {
            bool shoot = false;
            switch (GetParameter(1, "").Trim().ToLowerInvariant())
            {
                case "":
                case "auto":
                case "true":
                    autoAdvance = true;
                    break;
                case "wait":
                    autoAdvance = false;
                    break;
                case "shoot":
                case "false":
                    shoot = true;
                    break;
                default:
                    Debug.LogWarning("[CenterAnim] 未知播放模式，請使用 auto、true、wait、shoot 或 false。", this);
                    Stop();
                    return;
            }

            player = CenterAnimationPlayer.Find();
            if (player == null)
            {
                Debug.LogWarning("[CenterAnim] 找不到唯一且啟用的中央動畫播放器，請檢查共用場景。", this);
                Stop();
                return;
            }
            if (shoot)
            {
                player.TryPlay(GetParameter(0), null, out _);
                Stop();
                return;
            }

            session = new NhkContinueButtonSession(sequencer, Stop);
            boundToLine = session.IsCurrentLine;
            if (boundToLine)
            {
                ownerSubtitle = DialogueManager.currentConversationState?.subtitle;
                session.Lock();
            }
            ownsPlayback = player.TryPlay(GetParameter(0), OnFinished, out requestID);
            if (!ownsPlayback) session.Cancel();
        }

        private void OnFinished(bool completed)
        {
            ownsPlayback = false;
            if (this == null || !isPlaying) return;
            if (completed) session.Complete(autoAdvance);
            else session.Cancel();
        }

        private void Update()
        {
            if (!isPlaying || (boundToLine && !session.IsCurrentLine)) ReleasePlayback();
            if (isPlaying) session?.Tick();
        }

        private void OnConversationLineEnd(Subtitle subtitle)
        {
            if (!boundToLine || !ReferenceEquals(ownerSubtitle, subtitle)) return;
            session.OnLineEnd(subtitle);
            ReleasePlayback();
        }

        private void ReleasePlayback()
        {
            if (!ownsPlayback) return;
            ownsPlayback = false;
            if (player != null) player.CancelPlayback(requestID);
        }

        private void OnDestroy()
        {
            session?.Dispose();
            ReleasePlayback();
        }
    }
}
