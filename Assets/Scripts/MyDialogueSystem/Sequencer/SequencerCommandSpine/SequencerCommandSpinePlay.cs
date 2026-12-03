using UnityEngine;
using PixelCrushers.DialogueSystem;
using MySpineSystem; // 引用你腳本中的命名空間
using Spine;

namespace PixelCrushers.DialogueSystem.SequencerCommands
{
    /// <summary>
    /// SpinePlay(控制器ID, 軌道, 動畫名稱, 播放策略, 延遲秒數, [shoot/auto/wait])
    /// 策略 0～3 沿用 Controller，Loop 等同 3（跨台詞持續循環）。Line 播一次保留到句末，LineLoop 循環到句末。
    /// 預設 shoot 射後不理；auto 播完後下一句；wait 播完後留在當句等點擊。
    /// Loop / LineLoop 等第一輪完成，之後繼續循環。延遲清軌不計入等待；Line / LineLoop 忽略延遲秒數。
    /// </summary>
    public class SequencerCommandSpinePlay : SequencerCommand
    {
        private SpineAnimationController controller;
        private SpineAnimationCompletion completion;
        private NhkContinueButtonSession session;
        private bool autoAdvance;

        public void Awake()
        {
            bool shoot;
            switch (GetParameter(5, "").Trim().ToLowerInvariant())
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
                    Debug.LogWarning("[SpinePlay] 第六個參數請使用 auto、wait 或 shoot；省略為射後不理。", this);
                    Stop();
                    return;
            }

            // 參數解析
            string controllerID = GetParameter(0);
            string trackInput = GetParameter(1);
            string animationName = GetParameter(2);
            string strategy = (GetParameter(3) ?? string.Empty).Trim();
            bool lineLoop = string.Equals(strategy, "LineLoop", System.StringComparison.OrdinalIgnoreCase);
            bool clearOnLineEnd = lineLoop || string.Equals(strategy, "Line", System.StringComparison.OrdinalIgnoreCase);
            float delaySeconds = GetParameterAsFloat(4, -1f); // 預設 -1 使用腳本內建值

            // 取得控制器
            controller = SpineAnimationController.GetByID(controllerID);
            if (controller == null)
            {
                if (DialogueDebug.logWarnings) Debug.LogWarning($"[Sequencer] SpinePlay: 找不到 ID 為 '{controllerID}' 的控制器。");
                Stop();
                return;
            }

            // 解析軌道 (支援名稱如 "Body" 或數字如 "0")
            AnimationTrack track;
            if (!System.Enum.TryParse(trackInput, out track))
            {
                if (int.TryParse(trackInput, out int trackIndex))
                {
                    track = (AnimationTrack)trackIndex;
                }
                else
                {
                    if (DialogueDebug.logWarnings) Debug.LogWarning($"[Sequencer] SpinePlay: 無法解析軌道 '{trackInput}'。");
                    Stop();
                    return;
                }
            }

            controller.Initialize();
            var state = controller.GetAnimationState();
            if (!controller.isActiveAndEnabled || (int)track < 0 || state == null ||
                string.IsNullOrEmpty(animationName) || state.Data.SkeletonData.FindAnimation(animationName) == null)
            {
                Debug.LogWarning($"[SpinePlay] 無法播放「{animationName}」：控制器未就緒、軌道無效或動畫不存在。", this);
                Stop();
                return;
            }

            ConversationController conversation = null;
            Subtitle subtitle = null;
            if (clearOnLineEnd)
            {
                // 必須使用這個 Sequencer 所屬的對話，避免同時對話時綁到別句。
                conversation = sequencer != null ? sequencer.activeConversationRecord?.conversationController : null;
                // 第一個節點開始播放時，套件可能尚未建立 ActiveConversationRecord。
                // 只接受視圖與本 Sequencer 相符的目前對話作為備援。
                if (conversation == null && sequencer != null && DialogueManager.hasInstance)
                {
                    var current = DialogueManager.conversationController;
                    if (current != null && current.conversationView == sequencer.conversationView)
                        conversation = current;
                }
                subtitle = conversation?.currentState?.subtitle;
                if (conversation == null || !conversation.isActive || subtitle == null ||
                    sequencer.conversationView == null || !DialogueManager.hasInstance)
                {
                    if (DialogueDebug.logWarnings) Debug.LogWarning("[Sequencer] SpinePlay: Line / LineLoop 必須在對話句子的 Sequence 中使用，已略過播放。");
                    Stop();
                    return;
                }

            }

            if (!shoot)
            {
                session = new NhkContinueButtonSession(sequencer, Stop);
                if (!session.IsCurrentLine || (!autoAdvance && !session.CanShowButton))
                {
                    Debug.LogWarning("[SpinePlay] auto / wait 必須用於目前對話的 Sequence；wait 需要支援繼續按鈕的對話 UI。", this);
                    session.Cancel();
                    return;
                }
                session.Lock();
            }

            var mode = clearOnLineEnd ? SpineAnimationController.ClearMode.KeepTrack
                : string.Equals(strategy, "Loop", System.StringComparison.OrdinalIgnoreCase)
                    ? SpineAnimationController.ClearMode.Loop
                    : (SpineAnimationController.ClearMode)GetParameterAsInt(3, 0);
            TrackEntry entry = controller.PlayAnimation(track, animationName, mode, delaySeconds);
            if (entry == null)
            {
                if (session != null) session.Cancel();
                else Stop();
                return;
            }

            if (clearOnLineEnd)
            {
                // 句末清理仍獨立存活；等待完成不改變原本的清軌策略。
                entry.Loop = lineLoop;
                var cleanup = DialogueManager.instance.gameObject.AddComponent<SpineDialogueLineCleanup>();
                cleanup.Initialize(controller, track, entry, conversation, subtitle);
            }

            if (shoot) Stop();
            else completion = new SpineAnimationCompletion(state, entry);
        }

        private void Update()
        {
            if (!isPlaying) { ReleaseCompletion(); return; }
            if (session == null) return;
            if (!session.IsCurrentLine)
            {
                ReleaseCompletion();
                session.Tick();
                return;
            }
            if (completion != null)
            {
                if (controller == null || !controller.isActiveAndEnabled) completion.Dispose();
                else completion.Tick();
                if (completion.IsFinished)
                {
                    bool completed = completion.Completed;
                    ReleaseCompletion();
                    if (completed) session.Complete(autoAdvance);
                    else session.Cancel();
                }
            }
            if (isPlaying) session.Tick();
        }

        private void ReleaseCompletion()
        {
            completion?.Dispose();
            completion = null;
        }

        private void OnConversationLineEnd(Subtitle subtitle)
        {
            session?.OnLineEnd(subtitle);
            if (!isPlaying) ReleaseCompletion();
        }

        private void OnDestroy()
        {
            ReleaseCompletion();
            session?.Dispose();
        }
    }
}
