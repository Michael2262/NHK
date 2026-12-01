using System;
using HutongGames.PlayMaker;

namespace MyGame.Actions
{
    [ActionCategory("CG")]
    [Tooltip("依 Actor ID 播放或暫停 InsertCG。Play 遇到暫停中的相同 Image ID 會續播，換圖則重跑；Image ID 填 None 可清圖並停止。離開 State 不會停止插圖，但會忽略本輪後續回呼。")]
    public sealed class InsertCGControl : FsmStateAction
    {
        public enum ControlOperation { Play = 0, Pause = 1 }

        [Tooltip("Play：開始或同圖續播。Pause：保留圖片與進度並凍結計時，只需要 Actor ID；立即 Finish，不發送完成／中斷事件。")]
        public ControlOperation operation = ControlOperation.Play;

        [RequiredField]
        [Tooltip("已啟用的 InsertCGActor 的 Actor ID。不分大小寫，忽略頭尾空白。")]
        public FsmString actorID;

        [Tooltip("Play 時必填。Actor 圖片清單中的 Image ID；填 None 表示清除。Pause 時忽略。")]
        public FsmString imageID;

        [Tooltip("勾選時使用 InsertCGActor 的 Default Duration。")]
        public FsmBool useDefaultDuration;

        [Tooltip("取消使用預設時間後，指定非負的跑條秒數。0 表示立即滿格，仍保留原有的 0.8 秒停留。清圖、Pause 與同圖續播時忽略；續播沿用原時長。")]
        public FsmFloat duration;

        [Tooltip("Play 時勾選後等待演出完成或中斷才 Finish；暫停期間繼續等待。取消後啟動播放便 Finish，不發送完成／中斷事件。Pause 操作忽略此欄位。")]
        public FsmBool waitForCompletion;

        [Tooltip("等待模式下，跑條滿格、停留並清圖後送出。None 清圖成功時立即送出。")]
        public FsmEvent completedEvent;

        [Tooltip("等待模式下，本輪播放被其他播放取代、清除或 Actor 停用時送出。")]
        public FsmEvent interruptedEvent;

        [Tooltip("找不到 Actor、圖片或播放設定無效，無法開始操作時送出。")]
        public FsmEvent failedEvent;

        private ulong generation;
        private bool active;
        private bool? playbackResult;

        public override void Reset()
        {
            operation = ControlOperation.Play;
            actorID = string.Empty;
            imageID = string.Empty;
            useDefaultDuration = true;
            duration = 3f;
            waitForCompletion = true;
            completedEvent = null;
            interruptedEvent = null;
            failedEvent = null;
        }

        public override void OnEnter()
        {
            ulong version = ++generation;
            active = true;
            playbackResult = null;

            if (actorID == null || actorID.IsNone || string.IsNullOrWhiteSpace(actorID.Value))
            {
                Fail("請設定有效的 Actor ID。", version);
                return;
            }

            var actor = InsertCGActor.Find(actorID.Value);
            if (actor == null)
            {
                Fail($"找不到已啟用的 Actor「{actorID.Value}」。", version);
                return;
            }

            if (operation == ControlOperation.Pause)
            {
                actor.Pause();
                Resolve(null, version);
                return;
            }
            if (operation != ControlOperation.Play)
            {
                Fail("未知的 InsertCG 操作。", version);
                return;
            }
            if (imageID == null || imageID.IsNone || string.IsNullOrWhiteSpace(imageID.Value))
            {
                Fail("播放時請設定有效的 Image ID。", version);
                return;
            }

            string image = imageID.Value.Trim();
            bool clearing = string.Equals(image, "None", StringComparison.OrdinalIgnoreCase);
            bool useDefault = useDefaultDuration == null || useDefaultDuration.IsNone || useDefaultDuration.Value;
            float? seconds = null;
            if (!clearing && !actor.CanResume(image) && !useDefault)
            {
                if (duration == null || duration.IsNone || float.IsNaN(duration.Value) ||
                    float.IsInfinity(duration.Value) || duration.Value < 0f)
                {
                    Fail("跑條秒數必須是有效的非負數。", version);
                    return;
                }
                seconds = duration.Value;
            }

            bool wait = waitForCompletion == null || waitForCompletion.IsNone || waitForCompletion.Value;
            Action<bool> callback = null;
            if (wait)
            {
                callback = completed =>
                {
                    // 只記錄結果，避免在 Actor 的播放／清圖流程中直接觸發 FSM 轉場。
                    if (active && generation == version) playbackResult = completed;
                };
            }

            bool accepted = actor.TryPlay(image, seconds, callback);
            // TryPlay 可能中斷舊播放，其回呼也可能讓 FSM 離開或重新進入本 State。
            if (!active || generation != version) return;
            if (!accepted)
            {
                Fail($"Actor「{actorID.Value}」無法播放圖片「{image}」，請檢查圖片、Image 與 Slider 設定。", version);
                return;
            }
            if (!wait) Resolve(null, version);
            else CompleteIfReady();
        }

        public override void OnUpdate() => CompleteIfReady();

        public override void OnExit()
        {
            generation++;
            active = false;
            playbackResult = null;
        }

        private void CompleteIfReady()
        {
            if (!active || !playbackResult.HasValue) return;
            Resolve(playbackResult.Value ? completedEvent : interruptedEvent, generation);
        }

        private void Fail(string message, ulong version)
        {
            LogError("[InsertCGControl] " + message);
            Resolve(failedEvent, version);
        }

        private void Resolve(FsmEvent resultEvent, ulong version)
        {
            if (!active || generation != version) return;
            active = false;
            playbackResult = null;
            if (resultEvent != null) Fsm.Event(resultEvent);
            // 事件可能已切換 State，不能讓舊流程 Finish 新一輪 Action。
            if (generation == version) Finish();
        }
    }
}
