using UnityEngine;
using PixelCrushers.DialogueSystem;
using MySpineSystem;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// 語法：SpineListPlay(控制器ID, 組名, [shoot/auto/wait])
    /// 功能：透過 Controller ID 呼叫 SpinePlayByList.PlayGroup()，從指定組開始播放。
    /// 若該組已在播放中（CurrentGroupName 相同）會自動略過不重播（skip 由 SpinePlayByList 內建）。
    /// 預設 shoot 射後不理；auto 整條有限清單播完後下一句；wait 播完後留在當句等點擊。
    /// </summary>
    public class SequencerCommandSpineListPlay : SequencerCommand
    {
        private SpinePlayByList playByList;
        private SpinePlayByList.PlaybackHandle playback;
        private NhkContinueButtonSession session;
        private bool autoAdvance;

        public void Awake()
        {
            bool shoot;
            switch (GetParameter(2, "").Trim().ToLowerInvariant())
            {
                case "":
                case "shoot":
                case "false":
                    shoot = true;
                    break;
                case "auto":
                case "true":
                    shoot = false;
                    autoAdvance = true;
                    break;
                case "wait":
                    shoot = false;
                    break;
                default:
                    Debug.LogWarning("[SpineListPlay] 第三個參數請使用 auto、wait 或 shoot；省略為射後不理。", this);
                    Stop();
                    return;
            }

            string controllerID = GetParameter(0);
            string groupName = GetParameter(1);

            if (string.IsNullOrEmpty(controllerID) || string.IsNullOrEmpty(groupName))
            {
                if (DialogueDebug.logWarnings) Debug.LogWarning("[Sequencer] SpineListPlay: 控制器ID 或 組名 為空。");
                Stop();
                return;
            }

            playByList = SpinePlayByList.GetByControllerID(controllerID);
            if (playByList == null)
            {
                if (DialogueDebug.logWarnings) Debug.LogWarning($"[Sequencer] SpineListPlay: 找不到 ID 為 '{controllerID}' 的 SpinePlayByList。");
                Stop();
                return;
            }

            if (shoot)
            {
                playByList.PlayGroup(groupName);
                Stop();
                return;
            }

            session = new NhkContinueButtonSession(sequencer, Stop);
            if (!session.IsCurrentLine || (!autoAdvance && !session.CanShowButton))
            {
                Debug.LogWarning("[SpineListPlay] auto / wait 必須用於目前對話的 Sequence；wait 需要支援繼續按鈕的對話 UI。", this);
                session.Cancel();
                return;
            }

            session.Lock();
            if (!playByList.TryPlayGroup(groupName, true, out playback)) session.Cancel();
        }

        private void Update()
        {
            if (!isPlaying || session == null) return;
            if (!session.IsCurrentLine)
            {
                playback = null;
                session.Tick();
                return;
            }
            if (playback != null)
            {
                if (playByList == null || !playByList.isActiveAndEnabled)
                {
                    playback = null;
                    session.Cancel();
                    return;
                }
                if (playback.IsFinished)
                {
                    bool completed = playback.Completed;
                    playback = null;
                    if (completed) session.Complete(autoAdvance);
                    else session.Cancel();
                }
            }
            if (isPlaying) session.Tick();
        }

        private void OnConversationLineEnd(Subtitle subtitle)
        {
            session?.OnLineEnd(subtitle);
            if (!isPlaying) playback = null;
        }

        private void OnDestroy()
        {
            // 指令只觀察本次播放；對話結束不停止已交給播放器的清單，也不影響後續新播放。
            playback = null;
            session?.Dispose();
        }
    }
}
