# 僅編譯及驗證純 C# Model；Unity 編譯與事件接線由 Unity Editor 驗證。
# 執行方式：pwsh -NoProfile -File Tests/Standalone/Test-ProgressAccumulatorModel.ps1
$ErrorActionPreference = 'Stop'
$modelPath = Join-Path $PSScriptRoot '../../Assets/Scripts/21_SceneTools/ProgressAccumulator/Model/ProgressAccumulatorModel.cs'
$modelSource = Get-Content -LiteralPath $modelPath -Raw
$casesSource = @'
namespace ProgressAccumulatorVerification
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Model = ProgressAccumulatorModel;

    public static class Cases
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Add(Model model, float amount)
        {
            Check(model.TryAddProgress(amount, out string error), error);
        }

        private static void AddText(Model model, string expression)
        {
            Check(model.TryAddProgressFromString(expression, out string error), error);
        }

        public static string[] Run()
        {
            var results = new List<string>();
            Action<string, Action> test = (name, action) => { action(); results.Add("通過：" + name); };

            test("多次累積，預設不保留餘額，達標後可再次累積觸發", () =>
            {
                var m = new Model(10f);
                int events = 0;
                m.OnThresholdReached += () => { events++; Check(m.CurrentProgress == 0d, "應先清零才派送事件。"); };
                Add(m, 3f); Add(m, 5f);
                Check(!m.KeepRemainder && m.CurrentProgress == 8d && events == 0, "提早觸發或預設值錯誤。");
                Add(m, 4f);
                Check(events == 1 && m.CurrentProgress == 0d, "達標應丟棄餘額。");
                Add(m, 10f);
                Check(events == 2, "恰好達標也應觸發。");
            });

            test("保留餘額只扣一次門檻，不因大額輸入連發或由零輸入補發", () =>
            {
                var m = new Model(10f, true);
                int events = 0;
                m.OnThresholdReached += () => events++;
                Add(m, 25f);
                Check(events == 1 && m.CurrentProgress == 15d, "大額輸入應只觸發一次並保留完整餘額。");
                Add(m, 0f);
                Check(events == 1 && m.CurrentProgress == 15d, "零輸入不應補發事件。");
                Add(m, 1f);
                Check(events == 2 && m.CurrentProgress == 6d, "下一次正數輸入應結算一次。");
            });

            test("不保留餘額時，大額輸入仍只觸發一次", () =>
            {
                var m = new Model(10f);
                int events = 0;
                m.OnThresholdReached += () => events++;
                Add(m, 1000f);
                Check(events == 1 && m.CurrentProgress == 0d, "大額輸入不應連發。");
            });

            test("固定字串與相同上下限不需要抽選，允許小數與前後空白", () =>
            {
                var m = new Model(100f, nextRandom: () => { throw new Exception("不應抽選。"); });
                AddText(m, " 3 "); AddText(m, "1.5"); AddText(m, " 2 ~ 2 ");
                Check(m.CurrentProgress == 6.5d, "固定值解析錯誤。");
            });

            test("逗號選項等機率，3,5 是二選一而不是範圍或相加", () =>
            {
                var draws = new Queue<double>(new[] { 0d, 0.499d, 0.5d, 0.999d });
                var m = new Model(100f, nextRandom: () => draws.Dequeue());
                var expected = new[] { 3d, 3d, 5d, 5d };
                foreach (double amount in expected)
                {
                    m.ResetProgress(); AddText(m, "3,5");
                    Check(m.CurrentProgress == amount, "選項邊界錯誤。");
                }
                Check(draws.Count == 0, "固定選項應只抽一次。");
            });

            test("混合選項先等機率選項，再於範圍內取連續數值", () =>
            {
                var draws = new Queue<double>(new[] { 0d, 0.5d, 0.25d, 0.999d });
                var m = new Model(100f, nextRandom: () => draws.Dequeue());
                foreach (double expected in new[] { 2d, 3.5d, 10d })
                {
                    m.ResetProgress(); AddText(m, "2,3~5,10");
                    Check(m.CurrentProgress == expected, "混合選項抽選錯誤。");
                }
                Check(draws.Count == 0, "只有選中範圍時才應增加一次抽選。");
            });

            test("獨立範圍每次重新抽選，支援小數界限", () =>
            {
                var draws = new Queue<double>(new[] { 0d, 0.5d, 0.75d });
                var m = new Model(100f, nextRandom: () => draws.Dequeue());
                foreach (double expected in new[] { 1.5d, 2d, 2.25d })
                {
                    m.ResetProgress(); AddText(m, "1.5~2.5");
                    Check(m.CurrentProgress == expected, "範圍不應整數化或重用上次結果。");
                }
            });

            test("整段輸入驗證失敗不累積、不抽選，也不觸發事件", () =>
            {
                var m = new Model(10f, nextRandom: () => { throw new Exception("無效輸入不應抽選。"); });
                Add(m, 4f);
                m.OnThresholdReached += () => { throw new Exception("無效輸入不應觸發。"); };
                foreach (string invalid in new[] { null, "", " ", "3,", ",3", "2,,5", "2,3~~5",
                    "3-5", "~5", "3~", "5~3", "2,3~5,錯誤", "NaN", "Infinity", "1e100", "-1", "-1~3", "2,3~5.10.2" })
                {
                    Check(!m.TryAddProgressFromString(invalid, out string error) && !string.IsNullOrEmpty(error),
                        "未拒絕無效輸入：" + invalid);
                    Check(m.CurrentProgress == 4d, "無效輸入改變進度。");
                }
            });

            test("固定數值拒絕負值與非有限值，門檻拒絕零及無效值", () =>
            {
                var m = new Model(10f);
                Add(m, 2f);
                foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    Check(!m.TryAddProgress(invalid, out string error) && !string.IsNullOrEmpty(error)
                        && m.CurrentProgress == 2d, "無效數值不應累積。");
                }
                foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                {
                    bool rejected = false;
                    try { new Model(invalid); } catch (ArgumentException) { rejected = true; }
                    Check(rejected, "無效門檻未拒絕。");
                }
            });

            test("小數點不受作業系統地區影響", () =>
            {
                CultureInfo previous = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                    var m = new Model(10f);
                    AddText(m, "1.5");
                    Check(m.CurrentProgress == 1.5d, "小數解析不應依賴系統語系。");
                }
                finally { CultureInfo.CurrentCulture = previous; }
            });

            test("達標事件內重入累積會忽略，但允許清零且下次呼叫正常", () =>
            {
                var m = new Model(10f, true);
                int events = 0;
                m.OnThresholdReached += () =>
                {
                    events++;
                    Check(m.CurrentProgress == 2d, "事件前應已結算餘額。");
                    Add(m, 100f); AddText(m, "100");
                    m.ResetProgress();
                };
                Add(m, 12f); Add(m, 12f);
                Check(events == 2 && m.CurrentProgress == 0d, "回呼清零被覆蓋或重入防護未解除。");
            });

            test("事件例外後仍可繼續累積，獨立實例互不影響", () =>
            {
                var first = new Model(10f);
                var second = new Model(10f);
                Action throwing = () => { throw new InvalidOperationException("測試事件例外"); };
                first.OnThresholdReached += throwing;
                try { Add(first, 10f); } catch (InvalidOperationException) { }
                first.OnThresholdReached -= throwing;
                Add(first, 3f); Add(second, 5f);
                Check(first.CurrentProgress == 3d && second.CurrentProgress == 5d,
                    "例外後防護未解除，或實例共用了進度。");
                first.ResetProgress();
                Check(first.CurrentProgress == 0d && second.CurrentProgress == 5d, "重設不應影響其他實例。");
            });

            test("接近 float 上限的累積與範圍計算不溢位", () =>
            {
                var m = new Model(float.MaxValue, true);
                Add(m, float.MaxValue / 2f); Add(m, float.MaxValue);
                Check(m.CurrentProgress == (double)(float.MaxValue / 2f), "相加應以 double 避免 float 溢位。");
                var random = new Model(float.MaxValue, nextRandom: () => 0.5d);
                AddText(random, "0~3e38");
                Check(random.CurrentProgress > 0d && random.CurrentProgress < float.MaxValue,
                    "大範圍抽選應保持有限值。");
            });

            test("無效隨機來源不修改進度", () =>
            {
                foreach (double invalid in new[] { -0.1d, 1d, double.NaN, double.PositiveInfinity })
                {
                    var m = new Model(10f, nextRandom: () => invalid);
                    Add(m, 1f);
                    Check(!m.TryAddProgressFromString("2,3~5,10", out string error)
                        && !string.IsNullOrEmpty(error) && m.CurrentProgress == 1d, "無效抽選改變進度。");
                }
            });
            return results.ToArray();
        }
    }
}
'@
Add-Type -TypeDefinition ($modelSource + [Environment]::NewLine + $casesSource) -Language CSharp
[ProgressAccumulatorVerification.Cases]::Run()
