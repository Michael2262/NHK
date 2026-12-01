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
            public event Action Changed;
            public void Set(float value)
            {
                value = Math.Max(0f, Math.Min(Maximum, value));
                if (Value == value) return;
                Value = value;
                Changed?.Invoke();
            }
            public void Add(float amount) => Set((float)Math.Min(Maximum, (double)Value + amount));
        }

        private static Model Create(float maximum, float looking, float warningSeconds, float idleSeconds,
            IReadOnlyList<Model.Stage> stages, Func<double> random = null, AwakeSource source = null)
        {
            source = source ?? new AwakeSource { Maximum = maximum };
            var model = new Model(maximum, looking, warningSeconds, idleSeconds, stages,
                () => source.Value, source.Set, source.Add, random);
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
                m.StartOrResume(25f);
                Check(string.Join(",", log) == "數值:25,階段:0,狀態:Safe", "啟動通知或順序錯誤。");
            });

            test("完整預告、注視、延長停手倒數與保留警覺", () =>
            {
                var m = Make();
                int lookingEvents = 0;
                m.OnStateEntered += state => { if (state == Model.PlayState.Looking) lookingEvents++; };
                m.StartOrResume(0f);
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Warning && m.Awareness == 0f, "觸發預告的操作不應套用注視懲罰。");
                m.Tick(0.5d);
                m.Tick(0.5d);
                Check(m.GetWarningRemaining(0.5d) == 0.5d, "相同遊戲時間不應推進倒數。");
                m.Tick(1d);
                m.NotifyAction(2d);
                m.NotifyAction(4d);
                Check(m.Awareness == 20f && m.GetIdleRemaining(4d) == 4d, "注視加值或延長倒數錯誤。");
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
                m.StartOrResume(0f);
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
                m.StartOrResume(0f);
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
                m.StartOrResume(0f);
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
                    m.StartOrResume(scenario == 0 ? 95f : 90f);
                    m.NotifyAction(0d);
                    if (scenario == 1) m.NotifyAction(0.5d);
                    if (scenario == 2) { m.Tick(1d); m.NotifyAction(1.5d); }
                    m.NotifyAction(2d);
                    m.Tick(100d);
                    Check(m.Awareness == 100f && m.State == Model.PlayState.Full && fullEvents == 1 && !m.IsRunning,
                        "滿值未固定上限或仍繼續運作。");
                    Check(m.GetWarningRemaining(100d) == 0d && m.GetIdleRemaining(100d) == 0d, "滿值應清除倒數。");
                    m.StartOrResume(95f);
                    m.NotifyAction(101d);
                    Check(fullEvents == 2, "恢復後再次滿值應可重新通知。");
                }
            });

            test("停手期限恰好到達時，操作改按安全規則判定", () =>
            {
                var m = Make();
                m.StartOrResume(0f);
                m.NotifyAction(0d);
                m.Tick(1d);
                m.NotifyAction(5d);
                Check(m.Awareness == 0f && m.State == Model.PlayState.Warning, "到期操作不應套用舊的注視懲罰。");
            });

            test("事件回呼恢復後，舊的預告通知不再發送", () =>
            {
                var m = Make(1f, 1f);
                m.StartOrResume(0f);
                int warnings = 0;
                m.OnAwarenessChanged += value => { if (value == 1f) m.StartOrResume(50f); };
                m.OnStateEntered += state => { if (state == Model.PlayState.Warning) warnings++; };
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Safe && m.Awareness == 50f && warnings == 0,
                    "恢復後仍發出舊的預告事件。");
            });

            test("事件回呼停用時，不再發送舊階段與狀態通知", () =>
            {
                var m = Make();
                int trailingEvents = 0;
                m.OnAwarenessChanged += value => m.Stop();
                m.OnStageEntered += index => trailingEvents++;
                m.OnStateEntered += state => trailingEvents++;
                m.StartOrResume(0f);
                Check(m.State == Model.PlayState.Inactive && trailingEvents == 0, "停用後不應再通知安全演出。");
            });

            test("忽略事件內巢狀操作與啟動遞迴；滿值事件可立即恢復", () =>
            {
                var m = Make(1f, 5f);
                m.OnAwarenessChanged += value => m.NotifyAction(0d);
                m.OnStateEntered += state =>
                {
                    if (state == Model.PlayState.Safe) m.StartOrResume(30f);
                    if (state == Model.PlayState.Full) m.StartOrResume(50f);
                };
                m.StartOrResume(95f);
                Check(m.Awareness == 95f, "啟動回呼不應重入操作或遞迴啟動。");
                m.NotifyAction(0d);
                Check(m.Awareness == 50f && m.State == Model.PlayState.Safe, "滿值事件應可恢復。");
            });

            test("無效設定及恢復值被拒絕；設定清單建立快照", () =>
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
                m.StartOrResume(20f);
                ExpectInvalid(() => m.StartOrResume(float.NaN));
                ExpectInvalid(() => m.StartOrResume(-1f));
                ExpectInvalid(() => m.StartOrResume(100f));
                m.NotifyAction(0d);
                Check(m.Awareness == 20f && m.StageName == "原始" && m.State == Model.PlayState.Safe,
                    "無效恢復或外部清單修改不應破壞當前狀態。");
            });

            test("停用後不自動恢復；同場景不同 Model 互不影響", () =>
            {
                var a = Make();
                var b = Make();
                a.StartOrResume(10f);
                b.StartOrResume(20f);
                a.NotifyAction(0d);
                a.Stop();
                a.Tick(10d);
                a.NotifyAction(10d);
                Check(a.State == Model.PlayState.Inactive && b.State == Model.PlayState.Safe && b.Awareness == 20f,
                    "停用或另一個 Model 的操作不應互相污染。");
                a.StartOrResume(0f);
                Check(a.State == Model.PlayState.Safe && a.Awareness == 0f, "明確恢復應可重新開始。");
            });
            test("操作與恢復直接讀寫外部 Awake，沒有第二份遊戲數值", () =>
            {
                var source = new AwakeSource();
                var m = Create(140f, 10f, 1f, 4f,
                    new[] { new Model.Stage("測試", 0f, 1f, 5f, 0f, 0f) }, source: source);
                m.StartOrResume(50f);
                Check(source.Value == 50f, "恢復沒有寫入角色。");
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
                m.StartOrResume(0f);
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
                m.StartOrResume(50f);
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
                    m.StartOrResume(70f);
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
                m.StartOrResume(0f);
                source.Changed += () => { if (source.Value == 5f) m.Stop(); };
                m.NotifyAction(0d);
                Check(m.State == Model.PlayState.Inactive && warnings == 0, "寫入回呼停用後仍發出預告。");
                m.StartOrResume(50f);
                source.Changed += () => { if (source.Value == 55f) m.StartOrResume(20f); };
                m.NotifyAction(1d);
                Check(source.Value == 20f && m.State == Model.PlayState.Safe && warnings == 0,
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
                m.StartOrResume(135f);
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
                m.StartOrResume(50f);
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
                    m.StartOrResume(0f);
                    m.NotifyAction(0d);
                    // 模擬 HeroineStatusModel 先呼叫跨階事件、之後才呼叫 Awake 事件。
                    source.Value = 140f;
                    if (scenario == 0) m.Tick(1d);
                    else m.NotifyAction(1d);
                    Check(m.State == Model.PlayState.Full && looking == 0,
                        "正式 Awake 已滿時不應先派發回頭事件。");
                }
            });
            return results.ToArray();
        }
    }
}
'@

Add-Type -TypeDefinition ($modelSource + [Environment]::NewLine + $casesSource) -Language CSharp
[WoodenManModelVerification.Cases]::Run()
