// 獨立測試替身：只模擬此回歸測試需要的元件查找、Coroutine 與對話控制。
// Spine 的 AnimationState / TrackEntry / 完成與回收事件均使用專案真正的 runtime。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MySpineSystem;
using PixelCrushers.DialogueSystem;
using PixelCrushers.DialogueSystem.SequencerCommands;

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object value) { if (value != null) TestLoop.Call(value, "OnDestroy"); }
    }
    public class GameObject : Object
    {
        public readonly List<MonoBehaviour> Components = new List<MonoBehaviour>();
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var item = new T { gameObject = this };
            Components.Add(item);
            TestLoop.Objects.Add(item);
            return item;
        }
    }
    public class Transform : Object { }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject;
        public bool isActiveAndEnabled = true;
        public T GetComponent<T>() where T : class => gameObject.Components.Find(x => x is T) as T;
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            var coroutine = new Coroutine(routine);
            TestLoop.Routines.Add(coroutine);
            coroutine.Step();
            return coroutine;
        }
        public void StopCoroutine(Coroutine routine) { routine.Stopped = true; }
    }
    public class Coroutine
    {
        readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        float delay;
        public bool Stopped;
        public Coroutine(IEnumerator routine) { stack.Push(routine); }
        public void Step()
        {
            if (Stopped) return;
            if (delay > 0) { delay -= TestLoop.Delta; return; }
            int budget = 10000;
            while (stack.Count > 0 && !Stopped)
            {
                if (--budget == 0) throw new Exception("測試偵測到未讓出影格的 Coroutine 循環。");
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator child) { stack.Push(child); continue; }
                if (top.Current is WaitForSeconds wait) delay = wait.Seconds;
                return;
            }
            Stopped = true;
        }
    }
    public class WaitForSeconds { public float Seconds; public WaitForSeconds(float value) { Seconds = value; } }
    public static class Debug
    {
        public static readonly List<string> Warnings = new List<string>();
        public static void Log(object text, Object context = null) { }
        public static void LogWarning(object text, Object context = null) { Warnings.Add(text.ToString()); }
        public static void LogError(object text, Object context = null) { Warnings.Add(text.ToString()); }
    }
    public static class Mathf { public static int Max(int a, int b) => Math.Max(a, b); }
    public static class Random { static readonly System.Random source = new System.Random(1); public static int Range(int a, int b) => source.Next(a, b); }
    public class SerializeField : Attribute { }
    public class DisallowMultipleComponent : Attribute { }
    public class Header : Attribute { public Header(string text) { } }
    public class Tooltip : Attribute { public Tooltip(string text) { } }
    public class Min : Attribute { public Min(float value) { } }
    public class AddComponentMenu : Attribute { public AddComponentMenu(string text) { } }
}

namespace Spine.Unity
{
    public class SpineAnimation : Attribute { }
    public interface IAnimationStateComponent { Spine.AnimationState AnimationState { get; } }
    public class SkeletonAnimation : UnityEngine.MonoBehaviour, IAnimationStateComponent
    {
        public Spine.AnimationState AnimationState { get; set; }
        public Spine.Skeleton Skeleton;
    }
    public class SkeletonGraphic : UnityEngine.MonoBehaviour
    {
        public object Animation;
        public Spine.Skeleton Skeleton;
    }
}

namespace PixelCrushers.DialogueSystem
{
    public class Subtitle { }
    public class ConversationState { public Subtitle subtitle = new Subtitle(); }
    public class ConversationController
    {
        public bool isActive = true;
        public ConversationView conversationView;
        public ConversationState currentState;
    }
    public class ActiveConversationRecord { public ConversationController conversationController; }
    public class Sequencer
    {
        public ActiveConversationRecord activeConversationRecord;
        public ConversationView conversationView;
    }
    public class AbstractDialogueUI
    {
        public bool ButtonVisible;
        public void ShowContinueButton(Subtitle subtitle) { ButtonVisible = true; }
    }
    public class ConversationView
    {
        public Sequencer sequencer;
        public object dialogueUI = new AbstractDialogueUI();
        public int Clicks;
        public void SetupContinueButton() { }
        public void HandleContinueButtonClick()
        {
            Clicks++;
            var subtitle = DialogueManager.currentConversationState.subtitle;
            foreach (var item in TestLoop.Objects.ToArray()) TestLoop.Call(item, "OnConversationLineEnd", subtitle);
            DialogueManager.currentConversationState.subtitle = new Subtitle();
        }
    }
    public class DialogueManager : UnityEngine.MonoBehaviour
    {
        public static DialogueManager instance;
        public static bool hasInstance => instance != null;
        public static bool isConversationActive = true;
        public static ConversationController conversationController;
        public static ConversationView conversationView;
        public static ConversationState currentConversationState;
    }
    public static class DialogueDebug { public static bool logWarnings = true; }
    public static class NhkUISubtitlePanel
    {
        public static int Locks;
        public static bool IsContinueButtonLocked => Locks > 0;
        public static void PushContinueButtonLock()
        {
            Locks++;
            ((AbstractDialogueUI)DialogueManager.conversationView.dialogueUI).ButtonVisible = false;
        }
        public static void PopContinueButtonLock() { if (Locks > 0) Locks--; }
    }
    public class NhkAutoDialogueBridge
    {
        public bool IsActive;
        public int Generation;
        public static NhkAutoDialogueBridge Find() => null;
        public void DisableAutoDialogue() { IsActive = false; Generation++; }
        public void EnableAutoDialogue() { IsActive = true; Generation++; }
    }
    public class SequencerCommand : UnityEngine.MonoBehaviour
    {
        public string[] Args;
        public Sequencer sequencer;
        public bool isPlaying = true;
        protected string GetParameter(int index, string fallback = "") => index < Args.Length ? Args[index] : fallback;
        protected int GetParameterAsInt(int index, int fallback = 0) => int.TryParse(GetParameter(index), out int value) ? value : fallback;
        protected float GetParameterAsFloat(int index, float fallback = 0) => float.TryParse(GetParameter(index), out float value) ? value : fallback;
        protected void Stop() { isPlaying = false; }
    }
}

internal static class TestLoop
{
    public static readonly List<UnityEngine.MonoBehaviour> Objects = new List<UnityEngine.MonoBehaviour>();
    public static readonly List<UnityEngine.Coroutine> Routines = new List<UnityEngine.Coroutine>();
    public const float Delta = 0.1f;
    public static void Call(object target, string method, params object[] args)
    {
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(target, args);
    }
    public static void Reset()
    {
        foreach (var item in Objects.ToArray()) Call(item, "OnDestroy");
        Objects.Clear();
        Routines.Clear();
        UnityEngine.Debug.Warnings.Clear();
        NhkUISubtitlePanel.Locks = 0;
    }
}

public static class SpinePlaybackWaitHarness
{
    sealed class World
    {
        public readonly Spine.Skeleton Skeleton;
        public readonly Spine.AnimationState State;
        public readonly SpineAnimationController Controller;
        public readonly SpinePlayByList List;
        public readonly ConversationView View;
        public AbstractDialogueUI UI => (AbstractDialogueUI)View.dialogueUI;

        public World()
        {
            TestLoop.Reset();
            var data = new Spine.SkeletonData();
            data.Bones.Add(new Spine.BoneData(0, "root", null));
            foreach (string name in new[] { "A", "B", "Zero" })
            {
                var animation = new Spine.Animation(name) { Duration = name == "Zero" ? 0 : 0.4f };
                animation.SetTimelines(new Spine.ExposedList<Spine.Timeline>(), new Spine.ExposedList<int>());
                data.Animations.Add(animation);
            }
            Skeleton = new Spine.Skeleton(data);
            State = new Spine.AnimationState(new Spine.AnimationStateData(data));
            var go = new UnityEngine.GameObject();
            var skeleton = go.AddComponent<Spine.Unity.SkeletonAnimation>();
            skeleton.AnimationState = State;
            skeleton.Skeleton = Skeleton;
            Controller = go.AddComponent<SpineAnimationController>();
            typeof(SpineAnimationController).GetField("controllerID", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Controller, "actor");
            TestLoop.Call(Controller, "OnEnable");
            Controller.Initialize();
            List = go.AddComponent<SpinePlayByList>();
            TestLoop.Call(List, "Awake");
            DialogueManager.instance = new UnityEngine.GameObject().AddComponent<DialogueManager>();
            View = new ConversationView();
            View.sequencer = new Sequencer { conversationView = View };
            DialogueManager.conversationView = View;
            DialogueManager.currentConversationState = new ConversationState();
            DialogueManager.conversationController = new ConversationController
            {
                conversationView = View, currentState = DialogueManager.currentConversationState
            };
            View.sequencer.activeConversationRecord = new ActiveConversationRecord { conversationController = DialogueManager.conversationController };
        }

        public void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                State.Update(TestLoop.Delta);
                State.Apply(Skeleton);
                foreach (var coroutine in TestLoop.Routines.ToArray()) coroutine.Step();
                foreach (var item in TestLoop.Objects.ToArray()) if (item.isActiveAndEnabled) TestLoop.Call(item, "Update");
            }
        }

        public T Command<T>(params string[] args) where T : SequencerCommand, new()
        {
            var command = new UnityEngine.GameObject().AddComponent<T>();
            command.Args = args;
            command.sequencer = View.sequencer;
            TestLoop.Call(command, "Awake");
            return command;
        }

        public SpinePlayByList.SpinePlayGroup Group(string name, string animation = "A", string next = null, bool loop = false)
        {
            var group = new SpinePlayByList.SpinePlayGroup
            {
                groupName = name, track = AnimationTrack.Body, nextGroupName = next,
                clips = new List<SpinePlayByList.SpineClip> { new SpinePlayByList.SpineClip { animationName = animation, isLoop = loop } }
            };
            List.groups.Add(group);
            return group;
        }
    }

    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Case(string name, Action test) { test(); Console.WriteLine("通過：" + name); }

    public static void Run()
    {
        Case("單段預設射後不理", () =>
        {
            var w = new World();
            var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "A");
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 0, "預設模式不應控制換句。");
        });
        Case("單段 auto 播完自動換句、清軌不誤判取消", () =>
        {
            var w = new World();
            var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "0", "-1", "auto");
            w.Frames(1);
            Check(cmd.isPlaying && NhkUISubtitlePanel.Locks == 1 && w.View.Clicks == 0, "尚未播完不能換句。");
            w.Frames(8);
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 1, "完成應只換句一次。");
        });
        Case("單段 wait 播完仍等玩家點擊", () =>
        {
            var w = new World();
            var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "1", "-1", "wait");
            w.Frames(8);
            Check(cmd.isPlaying && w.UI.ButtonVisible && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 0, "wait 不可自動前進。");
            w.View.HandleContinueButtonClick();
            Check(!cmd.isPlaying, "點擊換句應結束等待。");
        });
        Case("Loop 第一輪完成後放行，後續持續循環", () =>
        {
            var w = new World();
            w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "Loop", "-1", "auto");
            w.Frames(20);
            Check(w.View.Clicks == 1 && w.State.GetTrack(1) != null && NhkUISubtitlePanel.Locks == 0, "循環應持續且只放行一次。");
        });
        Case("重複呼叫同名 Loop 等目前輪次，不重播", () =>
        {
            var w = new World();
            w.Controller.PlayAnimation(AnimationTrack.Body, "A", SpineAnimationController.ClearMode.Loop);
            w.Frames(2);
            var entry = w.State.GetTrack(1);
            w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "Loop", "-1", "wait");
            Check(ReferenceEquals(entry, w.State.GetTrack(1)), "同名 Loop 不應重啟。");
            w.Frames(4);
            Check(w.UI.ButtonVisible && w.View.Clicks == 0, "目前輪次結束應顯示按鈕。");
        });
        foreach (string strategy in new[] { "Line", "LineLoop" })
        {
            Case(strategy + " 播完等點擊，句末才清軌", () =>
            {
                var w = new World();
                var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", strategy, "-1", "wait");
                w.Frames(10);
                Check(cmd.isPlaying && w.UI.ButtonVisible && w.State.GetTrack(1) != null, "句末前須保留動畫。");
                w.View.HandleContinueButtonClick();
                Check(!cmd.isPlaying && w.State.GetTrack(1) == null, "句末應清除本次軌道。");
            });
        }
        Case("ClearAfterDelay 不把清軌延遲加入等待", () =>
        {
            var w = new World();
            w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "2", "5", "auto");
            w.Frames(8);
            Check(w.View.Clicks == 1 && w.State.GetTrack(1) != null, "動畫完成就放行，清軌繼續依原延遲。");
        });
        Case("單段被替換／清除時取消，其他動畫完成不誤放行", () =>
        {
            var w = new World();
            var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "A", "1", "-1", "auto");
            w.Controller.PlayAnimation(AnimationTrack.Body, "B");
            w.Frames(8);
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 0, "被替換不能視為成功。");
        });
        Case("零秒動畫也能完成 auto", () =>
        {
            var w = new World();
            w.Command<SequencerCommandSpinePlay>("actor", "Body", "Zero", "0", "-1", "auto");
            w.Frames(2);
            Check(w.View.Clicks == 1 && NhkUISubtitlePanel.Locks == 0, "零秒動畫不能卡住。");
        });
        Case("無效單段動畫不上鎖、不換句", () =>
        {
            var w = new World();
            var cmd = w.Command<SequencerCommandSpinePlay>("actor", "Body", "Missing", "0", "-1", "wait");
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0 && UnityEngine.Debug.Warnings.Count > 0, "無效動畫應提示並放棄。");
        });
        Case("清單預設射後不理", () =>
        {
            var w = new World(); w.Group("One");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One");
            Check(!cmd.isPlaying && w.List.IsPlaying && NhkUISubtitlePanel.Locks == 0, "清單預設不應等待。");
        });
        Case("清單 auto 等完整串接與重複次數", () =>
        {
            var w = new World(); w.Group("One", "A", "Two").clips[0].repeatCount = 2; w.Group("Two", "B");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "auto");
            w.Frames(5);
            Check(cmd.isPlaying && w.View.Clicks == 0, "第一段完成不能提早換句。");
            w.Frames(25);
            Check(!cmd.isPlaying && !w.List.IsPlaying && w.View.Clicks == 1 && NhkUISubtitlePanel.Locks == 0, "整條鏈完成才換句。");
        });
        Case("清單 wait 播完等點擊", () =>
        {
            var w = new World(); w.Group("One");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "wait");
            w.Frames(10);
            Check(cmd.isPlaying && w.UI.ButtonVisible && w.View.Clicks == 0, "清單 wait 應停留當句。");
            w.View.HandleContinueButtonClick();
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0, "點擊後收尾。");
        });
        Case("同組等待接續原流程，暫停時不完成", () =>
        {
            var w = new World(); w.Group("One");
            w.List.TryPlayGroup("One", false, out var original);
            w.Frames(1); w.List.PausePlaying();
            w.List.TryPlayGroup("One", true, out var observed);
            Check(ReferenceEquals(original, observed) && !w.List.IsPaused, "同組應恢復並觀察原流程。");
            w.List.PausePlaying(); w.Frames(10);
            Check(!observed.IsFinished, "暫停不等於完成。");
            w.List.ResumePlaying(); w.Frames(10);
            Check(observed.IsFinished && observed.Completed, "續播後應完成。");
        });
        Case("無限清單、串接到循環與條件循環均拒絕等待", () =>
        {
            var w = new World(); w.Group("Loop", loop: true); w.Group("Chain", next: "Loop");
            w.Group("Conditional").checkGroupName = "Loop";
            foreach (string name in new[] { "Loop", "Chain", "Conditional" })
                Check(!w.List.TryPlayGroup(name, true, out _) && !w.List.IsPlaying, "不可接受無限路徑：" + name);
            w.Group("CycleA", next: "CycleB"); w.Group("CycleB", next: "CycleA");
            Check(!w.List.TryPlayGroup("CycleA", true, out _), "循環串接必須拒絕。");
        });
        Case("NextGroup 抑制本組 Loop，有限鏈仍可等待", () =>
        {
            var w = new World(); w.Group("One", next: "Two", loop: true); w.Group("Two");
            Check(w.List.TryPlayGroup("One", true, out var handle), "NextGroup 的原有優先規則應保留。");
            w.Frames(20); Check(handle.Completed, "有限鏈應完成。");
        });
        Case("拒絕等待不干擾原本循環播放", () =>
        {
            var w = new World(); w.Group("Loop", loop: true); w.List.PlayGroup("Loop");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "Loop", "wait");
            w.Frames(10);
            Check(!cmd.isPlaying && w.List.IsPlaying && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 0, "拒絕等待不應停止原本播放。");
        });
        Case("清單被替換或停止會取消等待", () =>
        {
            var w = new World(); w.Group("One"); w.Group("Two", "B");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "auto");
            w.List.PlayGroup("Two"); w.Frames(10);
            Check(!cmd.isPlaying && w.View.Clicks == 0 && NhkUISubtitlePanel.Locks == 0, "換組不可誤判成功。");
            cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "wait");
            w.List.StopPlaying(); w.Frames(1);
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0, "停止必須解除鎖。");
        });
        Case("清單軌道被外部替換時不再等待回收的 TrackEntry", () =>
        {
            var w = new World(); w.Group("One");
            w.List.TryPlayGroup("One", true, out var handle);
            w.State.SetAnimation(1, "B", false); w.Frames(10);
            Check(handle.IsFinished && !handle.Completed && !w.List.IsPlaying, "外部替換應取消舊流程。");
        });
        Case("清單條件跳轉仍追蹤同次流程", () =>
        {
            var w = new World(); w.Group("One").checkGroupName = "Two"; w.Group("Two", "B");
            bool condition = false; w.List.ConditionalTransitionCheck = () => condition;
            w.List.TryPlayGroup("One", true, out var handle);
            condition = true; w.Frames(20);
            Check(handle.Completed && !w.List.IsPlaying, "條件跳轉後應完成同次等待。");
        });
        Case("空清單可同步完成，不留下假播放狀態", () =>
        {
            var w = new World(); w.Group("Empty").clips.Clear();
            w.Command<SequencerCommandSpineListPlay>("actor", "Empty", "auto"); w.Frames(3);
            Check(!w.List.IsPlaying && w.View.Clicks == 1, "空清單不應留下 Coroutine 假狀態。");
        });
        Case("停用控制器或清單會解除等待", () =>
        {
            var w = new World(); w.Group("One");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "auto");
            w.List.PausePlaying(); w.Controller.isActiveAndEnabled = false; w.Frames(2);
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0 && w.View.Clicks == 0, "停用控制器應取消暫停中的等待。");
            w = new World(); w.Group("One");
            cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "wait");
            w.List.isActiveAndEnabled = false; TestLoop.Call(w.List, "OnDisable"); w.Frames(1);
            Check(!cmd.isPlaying && NhkUISubtitlePanel.Locks == 0, "停用清單應取消等待。");
        });
        Case("未新增等待的插播返回仍能返回原循環組", () =>
        {
            var w = new World(); w.Group("Idle", loop: true); w.Group("Insert", "B");
            w.List.PlayGroup("Idle"); w.Frames(1);
            w.List.PlayGroupAndGoBack("Insert"); w.Frames(12);
            Check(w.List.IsPlaying && w.List.CurrentGroupName == "Idle", "插播完成應返回原組。");
        });
        Case("OnGroupStarted 重入換組不覆蓋新流程", () =>
        {
            var w = new World(); w.Group("One"); w.Group("Two", "B");
            w.List.OnGroupStarted += name => { if (name == "One") w.List.PlayGroup("Two"); };
            w.List.TryPlayGroup("One", true, out var handle);
            Check(handle.IsFinished && !handle.Completed && w.List.CurrentGroupName == "Two", "舊要求應取消且保留新組。");
            w.Frames(10); Check(!w.List.IsPlaying, "新組應正常完成。");
        });
        Case("多個 wait 共用鎖，較早完成者不提前顯示按鈕", () =>
        {
            var w = new World(); w.Group("Long", "B").clips[0].repeatCount = 3;
            w.Command<SequencerCommandSpinePlay>("actor", "Face", "A", "1", "-1", "wait");
            w.Command<SequencerCommandSpineListPlay>("actor", "Long", "wait");
            w.Frames(5); Check(NhkUISubtitlePanel.Locks == 1 && !w.UI.ButtonVisible, "另一段還沒完成應繼續隱藏按鈕。");
            w.Frames(20); Check(NhkUISubtitlePanel.Locks == 0 && w.UI.ButtonVisible && w.View.Clicks == 0, "全部完成才顯示按鈕。");
        });
        Case("強制換句後舊播放完成不影響下一句", () =>
        {
            var w = new World(); w.Group("One");
            var cmd = w.Command<SequencerCommandSpineListPlay>("actor", "One", "auto");
            w.View.HandleContinueButtonClick(); w.Frames(10);
            Check(!cmd.isPlaying && w.View.Clicks == 1 && NhkUISubtitlePanel.Locks == 0, "舊流程不可再換一次句。");
        });
        TestLoop.Reset();
    }
}
