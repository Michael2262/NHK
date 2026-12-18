# 僅編譯與驗證純 C# Model，不載入 Unity 或執行 Unity 專案編譯。
# 執行方式：pwsh -File Tests/Standalone/Test-WoodenManModel.ps1
$ErrorActionPreference = 'Stop'
$modelPath = Join-Path $PSScriptRoot '../../Assets/Scripts/20_NhkMiniGame/20_2WoodenMan/Model/WoodenManModel.cs'
$modelSource = Get-Content -LiteralPath $modelPath -Raw
$casesSource = @'
namespace WoodenManModelVerification
{
    using System;
    using System.Collections.Generic;
    using Model = WoodenManModel;

    public static class Cases
    {
        // 模擬正式 Awake 的存取契約，驗證 Model 使用外部唯一來源與同步通知。
        private sealed class AwakeSource
        {
            public float Value;
            public float Maximum = 140f;
            public int Writes;
            public event Action Changed;
            public void Set(float value)
            {
                Writes++;
                value = Math.Max(0f, Math.Min(Maximum, value));
                if (Value == value) return;
                Value = value;
                Changed?.Invoke();
            }
            public void Add(float amount) => Set((float)Math.Min(Maximum, (double)Value + amount));
        }

        private static readonly Dictionary<Model, AwakeSource> Sources = new Dictionary<Model, AwakeSource>();

        // 測試場景先修改正式來源，再呼叫不帶 Awake 的開始入口；不是 Model 的設定功能。
        private static void PrepareAndStart(Model model, float value)
        {
            Sources[model].Set(value);
            model.Start(0d);
        }

        private static Model Create(float maximum, float looking, float warningSeconds, float idleSeconds,
            IReadOnlyList<Model.Stage> stages, Func<double> random = null, AwakeSource source = null,
            float cooldown = 1f, float grace = 0.5f, int countdown = 10, float pulse = 0.5f)
        {
            source = source ?? new AwakeSource { Maximum = maximum };
            var model = new Model(maximum, looking, warningSeconds, idleSeconds, stages,
                () => source.Value, source.Add, random, cooldown, grace, countdown, pulse);
            Sources.Add(model, source);
            source.Changed += model.SynchronizeAwareness;
            return model;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static Model Make(float normalChance = 0f, float normalAmount = 1f,
            float warningChance = 1f, float lookingChance = 1f, float lookingAmount = 10f)
        {
            return Create(100f, lookingAmount, 1f, 4f,
                new[] { new Model.Stage("測試", 0f, normalChance, normalAmount, warningChance, lookingChance) }, () => 0.5d);
        }

        private static void ExpectInvalid(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            throw new Exception("無效設定未被拒絕。");
        }

        public static string[] Run()
        {
            var results = new List<string>();
            Action<string, Action> test = (name, action) => { action(); results.Add("通過：" + name); };

            test("未啟動不判定；啟動同步數值、階段、安全事件", () =>
            {
                var m = Make();
                var log = new List<string>();
                m.OnAwarenessChanged += value => log.Add("數值:" + value);
                m.OnStageEntered += index => log.Add("階段:" + index);
                m.OnStateEntered += state => log.Add("狀態:" + state);
                m.NotifyAction(0d);
                m.Tick(100d);
                Check(log.Count == 0 && m.State == Model.PlayState.Inactive, "未啟動卻接受操作。");
                PrepareAndStart(m, 25f);
                Check(string.Join(",", log) == "數值:25,階段:0,狀態:Safe", "啟動通知或順序錯誤。");
            });

            test("完整預告、注視、延長停手倒數與保留警覺", () =>
            {
                var m = Make();
                int lookingEvents = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Looking) lookingEvents++; };
                PrepareAndStart(m, 0f);
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Warning && m.Awareness == 0f, "觸發預告的操作不應套用注視懲罰。");
                m.Tick(0.5d);
                m.Tick(0.5d);
                Check(m.GetWarningRemaining(0.5d) == 0.5d, "相同遊戲時間不應推進倒數。");
                m.Tick(1d);
                m.NotifyAction(2d);
                m.Tick(2d);
                m.Tick(2.5d);
                m.NotifyIdle();
                m.Tick(3.5d);
                m.NotifyAction(4d);
                Check(m.Awareness == 20f && m.GetIdleRemaining(4d) == 4d, "注視加值或延長倒數錯誤。");
                m.NotifyIdle();
                m.Tick(7.99d);
                Check(m.State == Model.PlayState.Looking, "停手尚未滿時提早解除。");
                m.Tick(8d);
                Check(m.State == Model.PlayState.Safe && m.Awareness == 20f && lookingEvents == 1,
                    "解除檢查應保留警覺，延長期間不重播回頭。");
            });

            test("預告中增加警覺並跨階，仍使用最初的回頭機率與預告期限", () =>
            {
                var m = Create(100f, 10f, 1f, 4f, new[]
                {
                    new Model.Stage("低", 0f, 1f, 1f, 1f, 0f),
                    new Model.Stage("高", 2f, 1f, 5f, 1f, 1f)
                });
                int stagesEntered = 0;
                m.OnStageEntered += index => stagesEntered++;
                PrepareAndStart(m, 0f);
                m.NotifyAction(0d);
                m.NotifyAction(0.2d);
                m.NotifyAction(0.8d);
                Check(m.Awareness == 7f && m.StageIndex == 1 && stagesEntered == 2,
                    "預告操作應依當次階段加值，跨階只通知一次。");
                m.Tick(1d);
                Check(m.State == Model.PlayState.Safe, "跨階不應把已選定的 0% 回頭改成 100%，也不應延長預告。");
            });

            test("安全操作跨階後，本輪仍使用舊階段的預告機率", () =>
            {
                var m = Create(100f, 10f, 1f, 4f, new[]
                {
                    new Model.Stage("低", 0f, 1f, 10f, 0f, 0f),
                    new Model.Stage("高", 10f, 0f, 1f, 1f, 1f)
                });
                PrepareAndStart(m, 0f);
                m.NotifyAction(0d);
                Check(m.StageIndex == 1 && m.State == Model.PlayState.Safe, "本輪不應使用剛跨入階段的預告機率。");
                m.NotifyAction(0.1d);
                Check(m.State == Model.PlayState.Warning, "下次操作應使用新階段。");
            });

            test("機率邊界及抽選順序：先增加，再預告，最後回頭", () =>
            {
                var draws = new Queue<double>(new[] { 0.1d, 0.1d, 0.9d, 0.1d });
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0.2f, 2f, 0.3f, 0.4f) }, () => draws.Dequeue());
                PrepareAndStart(m, 0f);
                m.NotifyAction(0d);
                m.NotifyAction(0.5d);
                m.Tick(1d);
                Check(m.Awareness == 2f && m.State == Model.PlayState.Looking && draws.Count == 0,
                    "預告期間不應重抽預告或回頭機率。");
            });

            test("安全、預告、注視都可滿值；滿值只通知一次且停止倒數", () =>
            {
                for (int scenario = 0; scenario < 3; scenario++)
                {
                    var m = Make(1f, 5f);
                    int fullEvents = 0;
                    m.OnStateEntered += state => { if (state == Model.PlayState.Full) fullEvents++; };
                    PrepareAndStart(m, scenario == 0 ? 95f : 90f);
                    m.NotifyAction(0d);
                    if (scenario == 1) m.NotifyAction(0.5d);
                    if (scenario == 2) { m.Tick(1d); m.Tick(2d); }
                    m.NotifyAction(2d);
                    m.Tick(100d);
                    Check(m.Awareness == 100f && m.State == Model.PlayState.Full && fullEvents == 1 && !m.IsRunning,
                        "滿值未固定上限或仍繼續運作。");
                    Check(m.GetWarningRemaining(100d) == 0d && m.GetIdleRemaining(100d) == 0d, "滿值應清除倒數。");
                    PrepareAndStart(m, 95f);
                    m.NotifyAction(101d);
                    Check(fullEvents == 2, "恢復後再次滿值應可重新通知。");
                }
            });

            test("停手期限恰好到達時，操作改按安全規則判定", () =>
            {
                var m = Make();
                PrepareAndStart(m, 0f);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.NotifyAction(5d);
                Check(m.Awareness == 0f && m.State == Model.PlayState.Safe,
                    "到期操作應套用安全規則，並因冷卻而不立即觸發預告。");
            });

            test("事件回呼停止並重新開始後，舊的預告通知不再發送", () =>
            {
                var m = Make(1f, 1f);
                PrepareAndStart(m, 0f);
                int warnings = 0;
                bool restarted = false;
                m.OnAwarenessChanged += value =>
                {
                    if (value == 1f && !restarted) { restarted = true; m.Stop(); m.Start(0d); }
                };
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Safe && m.Awareness == 1f && warnings == 0,
                    "恢復後仍發出舊的預告事件。");
            });

            test("事件回呼停用時，不再發送舊階段與狀態通知", () =>
            {
                var m = Make();
                int trailingEvents = 0;
                m.OnAwarenessChanged += value => m.Stop();
                m.OnStageEntered += index => trailingEvents++;
                m.OnStateEntered += state => trailingEvents++;
                PrepareAndStart(m, 0f);
                Check(m.State == Model.PlayState.Inactive && trailingEvents == 0, "停用後不應再通知安全演出。");
            });

            test("忽略事件內巢狀操作與啟動遞迴；滿值事件可立即恢復", () =>
            {
                var m = Make(1f, 5f);
                m.OnAwarenessChanged += value => m.NotifyAction(0d);
                m.OnStateEntered += state =>
                {
                    if (state == Model.PlayState.Safe) m.Start(0d);
                    if (state == Model.PlayState.Full) PrepareAndStart(m, 50f);
                };
                PrepareAndStart(m, 95f);
                Check(m.Awareness == 95f, "啟動回呼不應重入操作或遞迴啟動。");
                m.NotifyAction(0d);
                Check(m.Awareness == 50f && m.State == Model.PlayState.Safe, "滿值事件應可恢復。");
            });

            test("無效設定被拒絕；設定清單建立快照", () =>
            {
                ExpectInvalid(() => Make(lookingAmount: 0f));
                ExpectInvalid(() => Make(normalChance: float.NaN));
                ExpectInvalid(() => Make(warningChance: 1.1f));
                ExpectInvalid(() => Make(normalAmount: -1f));
                ExpectInvalid(() => Create(100f, 10f, 0f, 4f, new[] { new Model.Stage("低", 0f, 0f, 0f, 0f, 0f) }));
                ExpectInvalid(() => Create(100f, 10f, 1f, 4f, new Model.Stage[0]));
                ExpectInvalid(() => Create(100f, 10f, 1f, 4f, new[] { new Model.Stage("低", 1f, 0f, 0f, 0f, 0f) }));
                ExpectInvalid(() => Create(100f, 10f, 1f, 4f, new[]
                {
                    new Model.Stage("低", 0f, 0f, 0f, 0f, 0f), new Model.Stage("高", 0f, 0f, 0f, 0f, 0f)
                }));
                var definitions = new[] { new Model.Stage("原始", 0f, 0f, 0f, 0f, 0f) };
                var m = Create(100f, 10f, 1f, 4f, definitions);
                definitions[0] = new Model.Stage("外部變更", 0f, 1f, 90f, 1f, 1f);
                PrepareAndStart(m, 20f);
                m.NotifyAction(0d);
                Check(m.Awareness == 20f && m.StageName == "原始" && m.State == Model.PlayState.Safe,
                    "外部清單修改不應破壞當前狀態。");
            });

            test("停用後不自動恢復；同場景不同 Model 互不影響", () =>
            {
                var a = Make();
                var b = Make();
                PrepareAndStart(a, 10f);
                PrepareAndStart(b, 20f);
                a.NotifyAction(0d);
                a.Stop();
                a.Tick(10d);
                a.NotifyAction(10d);
                Check(a.State == Model.PlayState.Inactive && b.State == Model.PlayState.Safe && b.Awareness == 20f,
                    "停用或另一個 Model 的操作不應互相污染。");
                a.Start(10d);
                Check(a.State == Model.PlayState.Safe && a.Awareness == 10f, "明確開始應保留原值。");
            });
            test("操作直接讀寫外部 Awake，開始保留現值，沒有第二份遊戲數值", () =>
            {
                var source = new AwakeSource();
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 0f, 0f) }, source: source);
                source.Set(50f);
                int writes = source.Writes;
                m.Start(0d);
                Check(source.Value == 50f && source.Writes == writes, "開始不應寫入角色。");
                m.NotifyAction(0d);
                Check(source.Value == 55f && m.Awareness == 55f, "操作沒有寫入角色。");
                source.Set(90f);
                m.NotifyAction(1d);
                Check(source.Value == 95f, "操作覆蓋外部更新或沿用舊數值。");
                m.Stop();
                source.Set(30f);
                Check(m.Awareness == 30f && source.Value == 30f, "停用後讀值不應保留另一份警覺值。");
            });

            test("外部 Awake 跨階更新；Wake 100 仍可遊玩，140 才停止", () =>
            {
                var source = new AwakeSource();
                var names = new[] { "DeepSleep", "SoundSleep", "Sleep", "HalfAwake", "Dazed", "Wake" };
                var stages = new Model.Stage[6];
                for (int i = 0; i < stages.Length; i++) stages[i] = new Model.Stage(names[i], i * 20f, 0f, 1f, 0f, 0f);
                var m = Create(140f, 10f, 1f, 4f, stages, source: source);
                int full = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Full) full++; };
                PrepareAndStart(m, 0f);
                for (int i = 1; i < 6; i++)
                {
                    source.Set(i * 20f - 0.01f);
                    Check(m.StageIndex == i - 1, "小數邊界提早跨階。");
                    source.Set(i * 20f);
                    Check(m.StageName == names[i] && m.IsRunning, "階段邊界錯誤或提早停止。");
                }
                source.Set(140f);
                Check(full == 1 && !m.IsRunning && m.AwarenessRatio == 1f, "正式上限應停止一次。");
                source.Set(50f);
                Check(m.StageIndex == 2 && m.State == Model.PlayState.Full, "降值只能更新階段，不能自動恢復。");
                m.NotifyAction(10d);
                source.Set(140f);
                Check(full == 1, "未恢復時不應再次發出滿值事件。");
                PrepareAndStart(m, 50f);
                source.Set(140f);
                Check(full == 2, "明確恢復後應能再次滿值。");
            });

            test("外部降階不重抽預告；外部滿值會中斷預告與注視", () =>
            {
                for (int scenario = 0; scenario < 2; scenario++)
                {
                    var source = new AwakeSource();
                    var m = Create(140f, 10f, 1f, 4f, new[]
                    {
                        new Model.Stage("低", 0f, 0f, 0f, 1f, 0f),
                        new Model.Stage("高", 60f, 0f, 0f, 1f, 1f)
                    }, source: source);
                    PrepareAndStart(m, 70f);
                    m.NotifyAction(0d);
                    source.Set(10f);
                    Check(m.State == Model.PlayState.Warning && m.GetWarningRemaining(0.5d) == 0.5d,
                        "外部降階重設了預告。");
                    if (scenario == 1)
                    {
                        m.Tick(1d);
                        Check(m.State == Model.PlayState.Looking, "外部降階不應改變鎖定的回頭機率。");
                    }
                    source.Set(140f);
                    m.Tick(100d);
                    Check(m.State == Model.PlayState.Full && m.GetWarningRemaining(0d) == 0d
                        && m.GetIdleRemaining(0d) == 0d, "外部滿值未清除檢查。");
                }
            });

            test("寫入 Awake 的回呼停用／恢復時取消舊操作", () =>
            {
                var source = new AwakeSource();
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                int warnings = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                PrepareAndStart(m, 0f);
                source.Changed += () => { if (source.Value == 5f) m.Stop(); };
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Inactive && warnings == 0, "寫入回呼停用後仍發出預告。");
                PrepareAndStart(m, 50f);
                source.Changed += () => { if (source.Value == 55f) { m.Stop(); m.Start(1d); } };
                m.NotifyAction(1d);
                Check(source.Value == 55f && m.State == Model.PlayState.Safe && warnings == 0,
                    "寫入回呼恢復後仍處理舊操作。");
            });

            test("數值通知中外部改值不漏掉滿值事件，也不重播預告", () =>
            {
                var source = new AwakeSource();
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                int full = 0, warnings = 0;
                m.OnStateEntered += state =>
                {
                    if (state == Model.PlayState.Full) full++;
                    if (state == Model.PlayState.Warning) warnings++;
                };
                PrepareAndStart(m, 135f);
                m.OnAwarenessChanged += value => { if (value == 140f) source.Set(50f); };
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Full && source.Value == 50f && full == 1 && warnings == 0,
                    "滿值通知被巢狀數值事件遺失，或自行恢復。");
            });

            test("寫入期間其他監聽者改值，使用最終正式 Awake", () =>
            {
                var source = new AwakeSource();
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                PrepareAndStart(m, 50f);
                source.Changed += () => { if (source.Value == 55f) source.Set(140f); };
                m.NotifyAction(0d);
                Check(m.Awareness == 140f && m.State == Model.PlayState.Full,
                    "寫入完成後沒有重新讀取最終正式數值。");
            });
            test("角色先更新數值但尚未派發 Awake 通知時，不使用過期狀態", () =>
            {
                for (int scenario = 0; scenario < 2; scenario++)
                {
                    var source = new AwakeSource();
                    var m = Create(140f, 10f, 1f, 4f,
                        new[] { new Model.Stage("測試", 0f, 0f, 0f, 1f, 1f) }, source: source);
                    int looking = 0;
                    m.OnStateEntered += state => { if (state == Model.PlayState.Looking) looking++; };
                    PrepareAndStart(m, 0f);
                    m.NotifyAction(0d);
                    // 模擬 HeroineStatusModel 先呼叫跨階事件、之後才呼叫 Awake 事件。
                    source.Value = 140f;
                    if (scenario == 0) m.Tick(1d);
                    else m.NotifyAction(1d);
                    Check(m.State == Model.PlayState.Full && looking == 0,
                        "正式 Awake 已滿時不應先派發回頭事件。");
                }
            });
            test("開始、暫停、接續與停止完全不寫入 Awake", () =>
            {
                var source = new AwakeSource { Value = 37f };
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                m.Pause(0d);
                m.Stop();
                m.Start(1d);
                m.Start(2d);
                m.Pause(3d);
                m.NotifyAction(4d);
                m.Tick(50d);
                m.Start(50d);
                m.Stop();
                m.Start(60d);
                Check(source.Value == 37f && source.Writes == 0 && m.IsRunning,
                    "控制入口或暫停中的操作修改了 Awake。");
            });

            test("預告暫停保留剩餘時間，接續不重播預告或重抽機率", () =>
            {
                int draws = 0, warnings = 0;
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 0f, 1f, 0.5f) }, () => { draws++; return 0.1d; });
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.Pause(0.25d);
                m.Pause(30d);
                m.Tick(100d);
                m.NotifyAction(100d);
                Check(m.IsPaused && !m.IsRunning && m.State == Model.PlayState.Warning
                    && m.GetWarningRemaining(100d) == 0.75d && draws == 0, "暫停沒有凍結預告。");
                m.Start(100d);
                m.Start(100.5d);
                m.Tick(100.5d);
                Check(m.GetWarningRemaining(100.5d) == 0.25d && warnings == 1 && draws == 0,
                    "接續或重複開始重設預告／重播事件。");
                m.Tick(100.75d);
                Check(m.State == Model.PlayState.Looking && draws == 1, "接續未依剩餘時間判定回頭。");
            });

            test("注視暫停保留停手倒數，接續後新操作才延長", () =>
            {
                var m = Make();
                int looking = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Looking) looking++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.NotifyAction(2d);
                m.Tick(2d);
                m.Pause(2.25d);
                m.Tick(100d);
                m.NotifyAction(100d);
                Check(m.GetIdleRemaining(100d) == 3.75d && m.Awareness == 10f, "暫停未保留注視倒數。");
                m.Start(100d);
                Check(looking == 1 && m.GetIdleRemaining(100d) == 3.75d, "接續重播注視或重設時間。");
                m.NotifyAction(100.125d);
                m.Tick(100.249d);
                Check(m.Awareness == 10f && m.GetIdleRemaining(100.125d) == 4d, "接續後操作應只延長解除倒數。");
                m.Tick(100.25d);
                Check(m.Awareness == 20f, "接續應保留下一次脈衝的剩餘時間。");
                m.NotifyIdle();
                m.Tick(104.125d);
                Check(m.State == Model.PlayState.Safe && m.Awareness == 20f, "接續後未正常解除檢查。");
            });

            test("安全狀態可暫停；停止暫停中的遊戲後，開始為新一輪", () =>
            {
                var m = Make();
                int safe = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Safe) safe++; };
                PrepareAndStart(m, 42f);
                m.Pause(0d);
                m.NotifyAction(50d);
                m.Start(50d);
                Check(m.State == Model.PlayState.Safe && safe == 1, "安全接續不應重播演出。");
                m.NotifyAction(50d);
                m.Pause(50.25d);
                m.Stop();
                Check(!m.IsPaused && m.State == Model.PlayState.Inactive && m.StageIndex == -1
                    && m.GetWarningRemaining(100d) == 0d && safe == 1, "停止未清除判定，或誤發安全事件。");
                m.Start(100d);
                Check(m.State == Model.PlayState.Safe && safe == 2 && m.Awareness == 42f,
                    "停止後開始應使用現有 Awake 進入新一輪。");
            });

            test("暫停期間外部 Awake 變動，接續才同步階段與滿值", () =>
            {
                var source = new AwakeSource { Value = 10f };
                var m = Create(140f, 10f, 1f, 4f, new[]
                {
                    new Model.Stage("低", 0f, 0f, 0f, 1f, 1f),
                    new Model.Stage("高", 60f, 0f, 0f, 1f, 1f)
                }, source: source);
                int full = 0, values = 0;
                m.OnAwarenessChanged += value => values++;
                m.OnStateEntered += state => { if (state == Model.PlayState.Full) full++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.Pause(0.25d);
                source.Set(70f);
                Check(m.Awareness == 70f && m.StageIndex == 0 && values == 1, "暫停中不應判定跨階。");
                m.Start(50d);
                Check(m.StageIndex == 1 && m.Awareness == 70f && m.GetWarningRemaining(50d) == 0.75d
                    && values == 2, "接續未同步現值，或覆寫 Awake／預告時間。");
                m.Pause(50d);
                source.Set(140f);
                Check(m.IsPaused && full == 0, "暫停中不應派送滿值。");
                int writes = source.Writes;
                m.Start(100d);
                Check(m.State == Model.PlayState.Full && !m.IsPaused && full == 1
                    && m.GetWarningRemaining(100d) == 0d && source.Writes == writes,
                    "接續未按目前 Awake 滿值停止，或有寫入。");
            });

            test("開始時已滿值只通知一次；降低 Awake 後可明確開始並再次滿值", () =>
            {
                var source = new AwakeSource { Value = 140f };
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                int full = 0, safe = 0;
                m.OnStateEntered += state =>
                {
                    if (state == Model.PlayState.Full) full++;
                    if (state == Model.PlayState.Safe) safe++;
                };
                m.Start(0d);
                m.Start(1d);
                m.Pause(2d);
                m.Start(3d);
                Check(full == 1 && safe == 0 && !m.IsPaused && source.Writes == 0, "開始滿值時重複通知或改值。");
                source.Set(135f);
                Check(m.State == Model.PlayState.Full, "外部降值不應自動開始。");
                m.Start(4d);
                Check(safe == 1 && m.Awareness == 135f && source.Writes == 1, "開始應保留外部設定值。");
                m.NotifyAction(4d);
                Check(full == 2, "重新開始後無法再次滿值。");
            });

            test("回呼中暫停取消舊通知，接續補發尚未送出的狀態且不重播數值", () =>
            {
                var m = Make(1f, 1f);
                m.Start(0d);
                int values = 0, warnings = 0;
                m.OnAwarenessChanged += value => { values++; m.Pause(0d); };
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.NotifyAction(0d);
                Check(m.IsPaused && warnings == 0, "暫停後仍派發舊通知。");
                m.Start(100d);
                Check(!m.IsPaused && warnings == 1 && values == 1 && m.GetWarningRemaining(100d) == 1d,
                    "接續遺失未送出的狀態或重播數值而再次暫停。");
            });

            test("寫入 Awake 的外部回呼暫停時，接續才處理最終滿值", () =>
            {
                var source = new AwakeSource { Value = 135f };
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 1f, 1f) }, source: source);
                int full = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Full) full++; };
                m.Start(0d);
                source.Changed += () => m.Pause(0d);
                m.NotifyAction(0d);
                Check(m.IsPaused && full == 0 && source.Value == 140f, "外部暫停未中斷舊操作。");
                m.Start(100d);
                Check(full == 1 && m.State == Model.PlayState.Full && source.Writes == 1,
                    "接續未處理最終滿值，或控制入口再度寫入 Awake。");
            });

            test("到期當下暫停保留零秒，接續後才推進；無效時間不改變狀態", () =>
            {
                var m = Make();
                m.Start(double.NaN);
                Check(m.State == Model.PlayState.Inactive, "無效時間不應開始。");
                m.Start(0d);
                m.NotifyAction(0d);
                m.Pause(double.PositiveInfinity);
                Check(!m.IsPaused, "無效時間不應暫停。");
                m.Pause(1d);
                Check(m.IsPaused && m.GetWarningRemaining(100d) == 0d && m.State == Model.PlayState.Warning,
                    "到期暫停不應偷偷推進判定。");
                m.Start(double.NaN);
                Check(m.IsPaused, "無效時間不應接續。");
                m.Start(100d);
                m.Tick(100d);
                Check(m.State == Model.PlayState.Looking && m.GetIdleRemaining(100d) == 4d,
                    "零秒預告接續後應正常回頭。");
            });
            test("預告期間不重播；假預告結束後冷卻一秒，操作仍增加 Awake", () =>
            {
                int draws = 0, warnings = 0;
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 1f, 0.5f, 0f) }, () => { draws++; return 0d; });
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.NotifyAction(0.25d);
                m.NotifyAction(0.75d);
                Check(warnings == 1 && draws == 1 && m.GetWarningRemaining(0.75d) == 0.25d,
                    "預告期間重抽、重播或延長了預告。");
                // 操作先推進到期的假預告，這次操作也必須受冷卻限制。
                m.NotifyAction(1d);
                m.NotifyAction(1.5d);
                m.NotifyAction(1.999d);
                Check(m.State == Model.PlayState.Safe && warnings == 1 && draws == 1 && m.Awareness == 6f,
                    "冷卻中觸發或抽選了預告，或阻擋了正常 Awake 增加。");
                m.NotifyAction(2d);
                Check(m.State == Model.PlayState.Warning && warnings == 2 && draws == 2,
                    "冷卻滿一秒後應可由新操作再次觸發預告，操作不應延長冷卻。");
            });

            test("真預告後注視正常加值，注視解除時重新冷卻一秒", () =>
            {
                foreach (float idle in new[] { 0.25f, 4f })
                {
                    var m = Create(140f, 10f, 1f, idle,
                        new[] { new Model.Stage("測試", 0f, 1f, 1f, 1f, 1f) }, grace: 0f, pulse: 0.125f);
                    int warnings = 0;
                    m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                    m.Start(0d);
                    m.NotifyAction(0d);
                    m.Tick(1d);
                    m.NotifyAction(1.125d);
                    m.Tick(1.125d);
                    m.NotifyIdle();
                    Check(m.State == Model.PlayState.Looking && m.Awareness == 11f,
                        "預告結束後的冷卻不應阻擋注視加值。");
                    double endedAt = 1.125d + idle;
                    m.Tick(endedAt);
                    m.NotifyAction(endedAt);
                    m.NotifyAction(endedAt + 0.999d);
                    Check(m.State == Model.PlayState.Safe && warnings == 1 && m.Awareness == 13f,
                        "注視解除應重新起算冷卻，不能沿用預告結束的冷卻期限。");
                    m.NotifyAction(endedAt + 1d);
                    Check(m.State == Model.PlayState.Warning && warnings == 2, "注視解除滿一秒後應可預告。");
                }
            });

            test("冷卻隨暫停凍結，接續與重複 Start 不跳過或重設冷卻", () =>
            {
                var m = Make(lookingChance: 0f);
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.Pause(1.25d);
                m.Tick(100d);
                m.NotifyAction(100d);
                m.Start(100d);
                m.Start(100.5d);
                m.NotifyAction(100.5d);
                Check(m.State == Model.PlayState.Safe, "暫停後接續跳過了剩餘冷卻。");
                m.NotifyAction(100.75d);
                Check(m.State == Model.PlayState.Warning, "接續應只保留原剩餘冷卻，不重新起算一秒。");
            });

            test("冷卻中仍可滿值；停止或滿值後開始新一輪不沿用舊冷卻", () =>
            {
                var m = Make(1f, 5f, lookingChance: 0f);
                int full = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Full) full++; };
                PrepareAndStart(m, 90f);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.NotifyAction(1.25d);
                Check(m.State == Model.PlayState.Full && full == 1, "冷卻不應阻擋 Awake 滿值判定。");
                Sources[m].Set(10f);
                m.Start(1.5d);
                m.NotifyAction(1.5d);
                Check(m.State == Model.PlayState.Warning, "滿值後開始新一輪仍殘留舊冷卻。");
                m.Tick(2.5d);
                m.Stop();
                float before = m.Awareness;
                m.Start(2.75d);
                Check(m.Awareness == before, "開始新一輪不應修改 Awake。");
                m.NotifyAction(2.75d);
                Check(m.State == Model.PlayState.Warning, "Stop 後開始仍殘留舊冷卻。");
            });

            test("延遲處理到期狀態時，冷卻從實際演出轉換時間起算", () =>
            {
                var m = Make(lookingChance: 0f);
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(10d);
                m.NotifyAction(10.5d);
                Check(m.State == Model.PlayState.Safe, "延遲結束預告時不應跳過冷卻。");
                m.NotifyAction(11d);
                Check(m.State == Model.PlayState.Warning, "實際結束預告滿一秒後應可觸發。");
            });
            test("自訂冷卻長度同時套用於預告結束與注視解除", () =>
            {
                foreach (float seconds in new[] { 0.25f, 2.5f })
                foreach (float looking in new[] { 0f, 1f })
                {
                    var m = Create(140f, 10f, 1f, 0.5f,
                        new[] { new Model.Stage("測試", 0f, 0f, 0f, 1f, looking) }, cooldown: seconds);
                    m.Start(0d);
                    m.NotifyAction(0d);
                    m.Tick(1d);
                    double endedAt = 1d;
                    if (looking == 1f) { endedAt = 1.5d; m.Tick(endedAt); }
                    m.NotifyAction(endedAt + seconds - 0.125d);
                    Check(m.State == Model.PlayState.Safe, "未滿自訂冷卻時間就再次預告。");
                    m.NotifyAction(endedAt + seconds);
                    Check(m.State == Model.PlayState.Warning, "未使用自訂冷卻長度。");
                }
            });

            test("零秒只取消結束後的冷卻，預告中仍不重播", () =>
            {
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 0f, 1f, 0f) }, cooldown: 0f);
                int warnings = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.NotifyAction(0.5d);
                Check(warnings == 1 && m.GetWarningRemaining(0.5d) == 0.5d, "零秒冷卻不應改變預告中的限制。");
                m.NotifyAction(1d);
                Check(warnings == 2 && m.State == Model.PlayState.Warning, "零秒冷卻應允許結束後立即再次預告。");
            });

            test("負值與非有限冷卻時間被拒絕", () =>
            {
                var stages = new[] { new Model.Stage("測試", 0f, 0f, 0f, 1f, 0f) };
                foreach (float seconds in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                    ExpectInvalid(() => Create(140f, 10f, 1f, 4f, stages, cooldown: seconds));
            });
            test("禁止注視仍接受操作、增加 Awake 與預告，預告結束回安全並冷卻", () =>
            {
                var m = Make(1f, 1f);
                Check(m.CanTriggerLooking, "注視觸發預設應開啟。");
                m.CanTriggerLooking = false;
                int warnings = 0, looking = 0, safe = 0;
                m.OnStateEntered += state =>
                {
                    if (state == Model.PlayState.Warning) warnings++;
                    if (state == Model.PlayState.Looking) looking++;
                    if (state == Model.PlayState.Safe) safe++;
                };
                m.Start(0d);
                m.NotifyAction(0d);
                m.NotifyAction(0.5d);
                Check(m.IsRunning && !m.IsPaused && warnings == 1 && m.Awareness == 2f,
                    "禁止注視不應停用操作、Awake 增加或預告。");
                m.Tick(1d);
                m.NotifyAction(1.5d);
                Check(m.State == Model.PlayState.Safe && looking == 0 && safe == 2 && m.Awareness == 3f,
                    "禁止注視時不應回頭，且須保留安全事件、冷卻與平常加值。");
                m.NotifyAction(2d);
                Check(m.State == Model.PlayState.Warning && warnings == 2, "禁止注視不應禁止下一次預告。");
            });

            test("預告中可切換注視權限，依結束當下設定判定且不重設時間", () =>
            {
                for (int scenario = 0; scenario < 2; scenario++)
                {
                    var m = Make();
                    m.CanTriggerLooking = scenario == 0;
                    m.Start(0d);
                    m.NotifyAction(0d);
                    m.Tick(0.5d);
                    m.CanTriggerLooking = scenario != 0;
                    Check(m.State == Model.PlayState.Warning && m.GetWarningRemaining(0.5d) == 0.5d,
                        "切換權限不應取消或重設預告。");
                    m.Tick(1d);
                    Check(m.State == (scenario == 0 ? Model.PlayState.Safe : Model.PlayState.Looking),
                        "沒有依預告結束當下的權限判定。");
                }
            });

            test("注視開始後關閉權限不解除注視，也不改變注視加值與解除冷卻", () =>
            {
                var m = Make();
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.CanTriggerLooking = false;
                Check(m.State == Model.PlayState.Looking && m.GetIdleRemaining(1d) == 4d && m.Awareness == 0f,
                    "關閉觸發權限不應解除已開始的注視或改值。");
                m.NotifyAction(2d);
                m.Tick(2d);
                Check(m.State == Model.PlayState.Looking && m.Awareness == 10f && m.GetIdleRemaining(2d) == 4d,
                    "已開始的注視應維持原本加值與倒數規則。");
                m.Tick(6d);
                m.NotifyAction(6.5d);
                Check(m.State == Model.PlayState.Safe, "注視解除仍應冷卻。");
                m.NotifyAction(7d);
                m.Tick(8d);
                Check(m.State == Model.PlayState.Safe, "下一次預告不應再次進入注視。");
            });

            test("禁止注視不會解除暫停，也不阻擋滿值與下一輪啟動", () =>
            {
                var m = Make(1f, 5f);
                PrepareAndStart(m, 90f);
                m.NotifyAction(0d);
                m.Pause(0.25d);
                m.CanTriggerLooking = false;
                m.Tick(100d);
                Check(m.IsPaused && m.GetWarningRemaining(100d) == 0.75d, "切換注視權限不應解除暫停。");
                m.Start(100d);
                m.Tick(100.75d);
                Check(m.State == Model.PlayState.Safe, "接續後應使用目前注視權限。");
                m.NotifyAction(101d);
                Check(m.State == Model.PlayState.Full && m.Awareness == 100f, "禁止注視仍應正常滿值停止。");
                Sources[m].Set(10f);
                m.Start(102d);
                m.NotifyAction(102d);
                m.Tick(103d);
                Check(!m.CanTriggerLooking && m.IsRunning && m.State == Model.PlayState.Safe,
                    "開始新一輪不應擅自開啟注視權限。");
            });
            test("預設寬限半秒，操作僅更新停手與解除倒數，寬限結束再等一個間隔才判定", () =>
            {
                var m = Make();
                int looking = 0;
                m.OnStateEntered += state =>
                {
                    if (state != Model.PlayState.Looking) return;
                    looking++;
                    Check(!m.CanAcceptAction(1d) && m.GetLookingGraceRemaining(1d) == 0.5d,
                        "演出回呼前應已建立寬限。");
                };
                m.Start(0d);
                m.NotifyAction(0d);
                m.NotifyAction(1d);
                m.NotifyIdle();
                m.NotifyAction(1.25d);
                Check(!m.IsIdle && m.GetIdleRemaining(1.25d) == 4d, "寬限內仍須記錄操作並更新解除時間。");
                m.NotifyAction(1.499d);
                Check(looking == 1 && m.State == Model.PlayState.Looking && m.IsRunning,
                    "寬限不應延遲注視演出或停止狀態推進。");
                Check(Sources[m].Writes == 0, "寬限內不應寫入 Awake。");
                Check(m.CanAcceptAction(1.5d), "寬限邊界應恢復判定。");
                m.NotifyAction(1.5d);
                m.NotifyAction(1.75d);
                m.Tick(1.999d);
                Check(m.Awareness == 0f && m.GetIdleRemaining(1.75d) == 4d, "操作不應直接增加 Awake。");
                m.Tick(2d); m.Tick(2d);
                Check(m.Awareness == 10f && Sources[m].Writes == 1 && m.GetIdleRemaining(2d) == 3.75d,
                    "脈衝應只發生一次且不延長注視。");
            });

            test("寬限可設零或自訂秒數，並拒絕無效值", () =>
            {
                var stages = new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 1f) };
                foreach (float grace in new[] { 0f, 2f })
                {
                    var m = Create(100f, 10f, 1f, 4f, stages, grace: grace);
                    m.Start(0d);
                    m.NotifyAction(0d);
                    m.Tick(1d);
                    if (grace > 0f)
                    {
                        m.NotifyAction(1d + grace - 0.001d);
                        Check(m.Awareness == 0f, "自訂寬限提早接受操作。");
                    }
                    m.NotifyAction(1d + grace);
                    m.Tick(1d + grace);
                    Check(m.Awareness == 0f, "寬限結束當下不應提早觸發脈衝。");
                    m.Tick(1.5d + grace);
                    Check(m.Awareness == 10f, "零秒或自訂寬限後應等待一個間隔。");
                }
                foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
                    ExpectInvalid(() => Model.ValidateSettings(100f, 10f, 1f, 4f, stages,
                        lookingGraceSeconds: invalid));
            });

            test("暫停保留寬限，接續不重播注視也不重設寬限", () =>
            {
                var m = Make();
                int looking = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Looking) looking++; };
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.Pause(1.25d);
                m.Tick(99d);
                Check(!m.CanAcceptAction(99d) && m.GetLookingGraceRemaining(99d) == 0.25d,
                    "暫停未保留寬限剩餘時間。");
                m.Start(100d);
                m.Start(100.125d);
                m.Tick(100.249d);
                Check(m.Awareness == 0f && looking == 1 && m.GetIdleRemaining(100d) == 3.75d,
                    "接續不應重播注視、重設倒數或提早接受判定。");
                m.NotifyAction(100.25d);
                m.Tick(100.749d);
                Check(m.Awareness == 0f, "接續後脈衝提早發生。");
                m.Tick(100.75d);
                Check(m.Awareness == 10f, "接續後應保留剩餘寬限與完整脈衝間隔。");
            });

            test("注視事件內暫停也保留完整寬限，停止或滿值清除寬限", () =>
            {
                var m = Make();
                m.OnStateEntered += state => { if (state == Model.PlayState.Looking) m.Pause(1d); };
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                Check(m.IsPaused && m.GetLookingGraceRemaining(50d) == 0.5d,
                    "注視回呼暫停時遺失寬限。");
                m.Stop();
                Check(m.GetLookingGraceRemaining(50d) == 0d && !m.CanAcceptAction(50d),
                    "停止後仍有寬限或接受操作。");
                m.Start(50d);
                Check(m.CanAcceptAction(50d), "重新開始安全狀態不應殘留寬限。");

                var fullModel = Make();
                int full = 0;
                fullModel.OnStateEntered += state => { if (state == Model.PlayState.Full) full++; };
                fullModel.Start(0d);
                fullModel.NotifyAction(0d);
                fullModel.Tick(1d);
                Sources[fullModel].Set(100f);
                fullModel.NotifyAction(1.25d);
                Check(full == 1 && fullModel.State == Model.PlayState.Full
                    && fullModel.GetLookingGraceRemaining(1.25d) == 0d && !fullModel.CanAcceptAction(2d),
                    "外部 Awake 滿值仍應停止並清除寬限。");
            });

            test("停手倒數短於寬限仍能解除注視，下一次注視重新起算寬限", () =>
            {
                var m = Create(100f, 10f, 1f, 0.25f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 1f) }, grace: 1f);
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.NotifyIdle();
                m.Tick(1.25d);
                Check(m.State == Model.PlayState.Safe && m.GetLookingGraceRemaining(1.25d) == 0d,
                    "寬限不應延長注視，解除時也應清除寬限。");
                m.NotifyAction(2.25d);
                m.Tick(3.25d);
                Check(m.GetLookingGraceRemaining(3.25d) == 1d && m.Awareness == 0f,
                    "每次實際進入注視都應取得完整寬限。");
            });

            test("延遲更新仍從實際注視事件起算寬限，相同遊戲時間不推進", () =>
            {
                var m = Make();
                m.Start(0d);
                m.NotifyAction(0d);
                m.Tick(10d);
                m.Tick(10d);
                m.NotifyAction(10d);
                Check(m.GetLookingGraceRemaining(10d) == 0.5d && m.Awareness == 0f,
                    "延遲更新或凍結遊戲時間不應吃掉寬限。");
                m.NotifyAction(10.5d);
                m.Tick(10.999d);
                Check(m.Awareness == 0f, "脈衝不應使用原本預定的注視時間。");
                m.Tick(11d);
                Check(m.Awareness == 10f, "實際注視後應等待寬限與一個間隔。");
            });
            test("預設連續十次未中後，第十一次預告結束必定注視並重設", () =>
            {
                var m = Make(lookingChance: 0f);
                int looking = 0;
                m.OnStateEntered += state =>
                {
                    if (state != Model.PlayState.Looking) return;
                    looking++;
                    Check(m.ForcedLookingRemaining == 10, "注視事件前應先重設次數。");
                };
                m.Start(0d);
                for (int i = 0; i < 10; i++)
                {
                    double now = i * 3d;
                    m.NotifyAction(now);
                    Check(m.State == Model.PlayState.Warning && m.ForcedLookingRemaining == 10 - i,
                        "預告開始時不應提前扣次數。");
                    m.Tick(now + 1d);
                    m.Tick(now + 1d);
                    Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 9 - i,
                        "未命中應只扣一次；扣到零的當次仍不注視。");
                }
                m.NotifyAction(30d);
                Check(m.State == Model.PlayState.Warning && looking == 0, "保證注視仍須先完成預告。");
                m.NotifyAction(31d);
                Check(m.State == Model.PlayState.Looking && looking == 1
                    && m.GetLookingGraceRemaining(31d) == 0.5d && m.Awareness == 0f,
                    "保證注視應沿用事件、寬限與 Awake 規則。");
                m.Tick(35d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 10,
                    "解除注視不是抽選，不應扣減次數。");
            });

            test("一般抽中注視也會重設自訂倒數，後續未命中重新累積", () =>
            {
                var draws = new Queue<double>(new[] { 0.9d, 0.1d, 0.9d });
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0.5f) },
                    () => draws.Dequeue(), cooldown: 0f, countdown: 3);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                Check(m.ForcedLookingRemaining == 2, "第一次未命中應扣一。");
                m.NotifyAction(2d); m.Tick(3d);
                Check(m.State == Model.PlayState.Looking && m.ForcedLookingRemaining == 3,
                    "一般抽中也應重設，不能只在強制注視後重設。");
                m.Tick(7d); m.NotifyAction(7d); m.Tick(8d);
                Check(m.ForcedLookingRemaining == 2 && draws.Count == 0, "注視後未重新計次或多抽亂數。");
            });

            test("零次代表每次預告結束必定注視，保證注視不再消耗亂數", () =>
            {
                var stages = new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0.5f) };
                var m = Create(100f, 10f, 1f, 4f, stages,
                    () => { throw new Exception("保證注視不應抽亂數。"); }, cooldown: 0f, countdown: 0);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                Check(m.State == Model.PlayState.Looking && m.ForcedLookingRemaining == 0, "零次未強制注視。");
                m.Tick(5d); m.NotifyAction(5d); m.Tick(6d);
                Check(m.State == Model.PlayState.Looking, "零次應每次都注視。");
                ExpectInvalid(() => Model.ValidateSettings(100f, 10f, 1f, 4f, stages,
                    forcedLookingCountdown: -1));
            });

            test("關閉注視權限不扣次數，零次保證保留至再次允許注視", () =>
            {
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0f) }, cooldown: 0f, countdown: 1);
                m.CanTriggerLooking = false;
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 1,
                    "禁止注視時不應扣減。");
                m.NotifyAction(2d); m.CanTriggerLooking = true; m.Tick(3d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 0,
                    "依預告結束時的權限扣次數，當次不應提前注視。");
                m.NotifyAction(4d); m.CanTriggerLooking = false; m.Tick(5d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 0,
                    "保證注視不能繞過開關，也不能消耗待用保證。");
                m.CanTriggerLooking = true;
                m.NotifyAction(6d); m.Tick(7d);
                Check(m.State == Model.PlayState.Looking && m.ForcedLookingRemaining == 1,
                    "重新允許後應使用保證並重設。");
            });

            test("關閉權限時即使亂數抽中也不重設已累積的次數", () =>
            {
                var draws = new Queue<double>(new[] { 0.9d, 0.1d });
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0.5f) },
                    () => draws.Dequeue(), cooldown: 0f, countdown: 2);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                m.CanTriggerLooking = false;
                m.NotifyAction(2d); m.Tick(3d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 1 && draws.Count == 0,
                    "未實際注視時應保留次數，並維持原本關閉權限時的抽選流程。");
            });

            test("暫停與重複開始保留次數，停止後新一輪重設", () =>
            {
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0f) }, cooldown: 0f, countdown: 2);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                m.Start(1d); m.NotifyAction(2d); m.Pause(2.5d); m.Tick(99d);
                Check(m.ForcedLookingRemaining == 1, "暫停或重複開始不應改變次數。");
                m.Start(100d); m.Tick(100.5d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 0,
                    "接續後應沿用原次數。");
                m.Stop(); m.Start(101d);
                Check(m.ForcedLookingRemaining == 2, "停止後新一輪應回到設定值。");
            });

            test("預告中滿值取消抽選，降低 Awake 開始新一輪重設次數", () =>
            {
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 0f) }, cooldown: 0f, countdown: 2);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                m.NotifyAction(2d);
                Sources[m].Set(100f); m.Tick(3d);
                Check(m.State == Model.PlayState.Full && m.ForcedLookingRemaining == 1,
                    "未完成的預告不應扣次數。");
                Sources[m].Set(20f); m.Start(4d);
                Check(m.State == Model.PlayState.Safe && m.ForcedLookingRemaining == 2 && m.Awareness == 20f,
                    "新一輪應重設次數且不修改 Awake。");
            });
            test("預告期間先停手會保留到注視，重新操作只等原定的下一拍", () =>
            {
                var m = Make();
                m.Start(0d);
                Check(m.IsIdle, "開始時應為停手狀態。");
                m.NotifyAction(0d);
                Check(!m.IsIdle && m.State == Model.PlayState.Warning, "操作應取消停手。");
                m.NotifyIdle();
                m.Tick(1d);
                m.Tick(2d);
                m.Tick(2.5d);
                Check(m.IsIdle && m.State == Model.PlayState.Looking && Sources[m].Writes == 0,
                    "提早停手應保留到注視並略過脈衝。");
                m.NotifyAction(2.875d);
                m.Tick(2.999d);
                Check(!m.IsIdle && m.Awareness == 0f, "重新操作不應立刻加值。");
                m.Tick(3d);
                Check(m.Awareness == 10f && m.GetIdleRemaining(3d) == 3.875d,
                    "重新操作應沿用原來的脈衝時刻，且脈衝不可重設解除倒數。");
            });

            test("頻繁通知不重排自訂脈衝，停手不改解除時間，逾期的停手脈衝不補發", () =>
            {
                var m = Create(100f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 1f) }, grace: 0.25f, pulse: 0.25f);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                for (int i = 1; i <= 7; i++)
                {
                    double now = 1d + i * 0.125d;
                    m.NotifyAction(now); m.NotifyAction(now); m.Tick(now);
                }
                Check(m.Awareness == 20f && Sources[m].Writes == 2, "頻繁操作不應加速或延後脈衝。");
                m.NotifyIdle(); m.NotifyIdle();
                Check(m.IsIdle && m.GetIdleRemaining(2d) == 3.875d, "手動停手不可改動解除期限。");
                m.NotifyAction(2.625d); m.Tick(2.625d);
                Check(m.Awareness == 20f, "不可補發停手期間略過的脈衝。");
                m.Tick(2.75d);
                Check(m.Awareness == 30f, "下一拍未恢復加值。");
                m.NotifyIdle();
                m.Tick(6.624d);
                Check(m.State == Model.PlayState.Looking && m.Awareness == 30f, "停手不應提前解除或繼續加值。");
                m.Tick(6.625d);
                Check(m.IsIdle && m.State == Model.PlayState.Safe, "原定期限應照常解除。");
            });

            test("沒有手動停手時持續按節拍加值，解除與脈衝同時到期先解除", () =>
            {
                var m = Make(normalChance: 1f);
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                m.Tick(2.125d); m.Tick(3.125d); m.Tick(4.5d);
                Check(m.Awareness == 61f && !m.IsIdle && m.GetIdleRemaining(4.5d) == 0.5d,
                    "延遲更新時應按原節拍結算，脈衝不延長注視。");
                m.Tick(5d); m.Tick(6d);
                Check(m.State == Model.PlayState.Safe && m.IsIdle && m.Awareness == 61f,
                    "自動解除應標記停手，不得額外加值。");
                m.NotifyAction(6d);
                Check(!m.IsIdle && m.Awareness == 62f && m.State == Model.PlayState.Warning,
                    "解除後應恢復平常操作與抽選。");
            });

            test("脈衝觸發跨階與滿值，滿值後停止本輪剩餘脈衝", () =>
            {
                var m = Create(25f, 10f, 1f, 4f, new[] {
                    new Model.Stage("低", 0f, 0f, 1f, 1f, 1f),
                    new Model.Stage("高", 15f, 0f, 1f, 1f, 1f)
                });
                var log = new List<string>();
                m.OnStageEntered += index => log.Add(m.StageName);
                m.OnStateEntered += state => { if (state == Model.PlayState.Full) log.Add("滿"); };
                m.Start(0d); m.NotifyAction(0d); m.Tick(1d);
                m.Tick(4d); m.Tick(5d);
                Check(m.State == Model.PlayState.Full && m.IsIdle && m.Awareness == 25f
                    && Sources[m].Writes == 3 && string.Join(",", log) == "低,高,滿",
                    "脈衝應使用正式 Awake，達上限後不再寫入或重複派送。");
            });

            test("事件回呼可以停手或停止，不繼續派送同幀剩餘脈衝", () =>
            {
                foreach (bool stop in new[] { false, true })
                {
                    var m = Make();
                    m.OnAwarenessChanged += value =>
                    {
                        if (value != 10f) return;
                        if (stop) m.Stop(); else m.NotifyIdle();
                    };
                    m.Start(0d); m.NotifyAction(0d); m.Tick(1d); m.Tick(3.25d); m.Tick(4d);
                    Check(m.IsIdle && m.Awareness == 10f && Sources[m].Writes == 1
                        && m.State == (stop ? Model.PlayState.Inactive : Model.PlayState.Looking),
                        "回呼改變狀態後不可繼續舊脈衝。");
                }
            });

            test("脈衝間隔拒絕零、負值和非有限值", () =>
            {
                var stages = new[] { new Model.Stage("測試", 0f, 0f, 1f, 1f, 1f) };
                foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                    ExpectInvalid(() => Model.ValidateSettings(100f, 10f, 1f, 4f, stages,
                        lookingPulseInterval: invalid));
            });
            return results.ToArray();
        }
    }
}
'@

Add-Type -TypeDefinition ($modelSource + [Environment]::NewLine + $casesSource) -Language CSharp
[WoodenManModelVerification.Cases]::Run()
