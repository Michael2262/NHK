# 僅編譯純 C# Model；Unity 編譯與畫面互動由 Unity Editor 驗證。
$ErrorActionPreference = 'Stop'
$model = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../Assets/Scripts/MyDialogueSystem/ChoiceCountdown/ChoiceCountdownModel.cs') -Raw
$cases = @"
namespace ChoiceCountdownVerification
{
    using System;
    using System.Collections.Generic;
    using Model = ChoiceCountdownModel;
    public static class Cases
    {
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        public static string[] Run()
        {
            var results = new List<string>();
            Action<string, Action> test = (name, body) => { body(); results.Add("通過：" + name); };
            test("未點擊到期只結算一次，不能補點或接管", () => {
                var m = new Model(); long run;
                Check(m.TryStartShoot(2, out run), "啟動失敗");
                m.Tick(2);
                Check(m.IsExpired && !m.TryHandoff(run) && !m.RequestMenu(), "到期後仍可點擊");
                Check(m.TryTakeShootTimeout(run) && !m.TryTakeShootTimeout(run) && !m.IsActive, "重複結算");
            });
            test("點擊交接保留剩餘時間，本地取消與逾時不能影響對話", () => {
                var m = new Model(); long run, attached;
                m.TryStartShoot(5, out run); m.Tick(2);
                Check(m.TryHandoff(run) && m.Remaining == 3, "時間被重置");
                long conversation = m.OpenConversation();
                Check(!m.CancelShoot(run) && !m.TryTakeShootTimeout(run), "本地取消了對話");
                Check(m.RequestMenu() && m.TryBindMenu(conversation, "menu-a", out attached) && run == attached, "接管失敗");
                m.Tick(3);
                Check(!m.TryTakeShootTimeout(run) && m.IsExpired, "本地事件被補發");
                Check(m.TryCompleteMenu(run, "menu-a") && !m.TryCompleteMenu(run, "menu-a"), "選單重複結算");
            });
            test("對話尚未出現先到期，接管後仍可結算一次", () => {
                var m = new Model(); long run, attached;
                m.TryStartShoot(1, out run); m.TryHandoff(run); m.Tick(5);
                long conversation = m.OpenConversation();
                Check(m.IsExpired && m.Remaining == 0 && m.RequestMenu(), "遺失到期狀態");
                Check(m.TryBindMenu(conversation, "late-menu", out attached) && m.IsExpired, "接管重置時間");
                Check(m.TryCompleteMenu(attached, "late-menu"), "無法結算");
            });
            test("Show 可早於 Start，沒有 Attach 只顯示到零，Hide 不停止", () => {
                var m = new Model(); long run, attached;
                long conversation = m.OpenConversation(); m.Show();
                Check(!m.IsActive && m.DisplayRequested, "顯示要求啟動了倒數");
                Check(m.TryStartDialogue(5, out run) && m.DisplayRequested, "顯示要求遺失");
                m.Tick(2); m.Hide(); m.Tick(3);
                Check(m.IsExpired && !m.DisplayRequested && !m.MenuRequested, "隱藏停止時間或自動接管");
                Check(!m.TryBindMenu(conversation, "menu", out attached), "無 Attach 仍接管");
                m.Show(); Check(m.DisplayRequested && m.Remaining == 0, "Show 重啟倒數");
            });
            test("獨立對話倒數不需要 Shoot，沒有 Show 也能接管", () => {
                var m = new Model(); long run, attached;
                long conversation = m.OpenConversation();
                Check(m.TryStartDialogue(4, out run) && m.RequestMenu(), "獨立啟動失敗");
                Check(m.TryBindMenu(conversation, "menu", out attached) && !m.DisplayRequested, "接管擅自顯示");
                m.Tick(1); m.Hide();
                Check(m.Remaining == 3 && m.OwnsMenu(run, "menu"), "Hide 解除接管");
                Check(m.TryCompleteMenu(run, "menu") && !m.IsActive, "手動選擇未結束");
            });
            test("既有本輪不能被 Start 覆蓋，取消後舊回呼不能影響新本輪", () => {
                var m = new Model(); long a, b, ignored;
                long conversation = m.OpenConversation();
                m.TryStartDialogue(5, out a); m.RequestMenu(); m.TryBindMenu(conversation, "menu-a", out ignored);
                m.Tick(2);
                Check(!m.TryStartDialogue(10, out b) && m.Remaining == 3 && m.SessionId == a, "覆蓋既有本輪");
                m.Cancel(); Check(m.TryStartDialogue(8, out b) && b != a, "新本輪識別未更新");
                m.RequestMenu(); m.TryBindMenu(conversation, "menu-b", out ignored);
                Check(!m.TryCompleteMenu(a, "menu-a") && m.Owns(b) && m.Remaining == 8, "舊回呼清除新本輪");
            });
            test("接管只限同一對話與同一組 menu", () => {
                var m = new Model(); long run, ignored;
                long conversation = m.OpenConversation(); m.TryStartDialogue(3, out run); m.RequestMenu();
                Check(!m.TryBindMenu(conversation + 1, "menu-a", out ignored), "跨對話接管");
                Check(m.TryBindMenu(conversation, "menu-a", out ignored), "有效接管失敗");
                Check(!m.TryBindMenu(conversation, "menu-b", out ignored), "第二個 menu 搶走本輪");
                Check(!m.TryCompleteMenu(run, "menu-b") && m.IsActive, "錯誤 menu 清除本輪");
            });
            test("對話結束清理，舊對話 Close 不清除新對話", () => {
                var m = new Model(); long run;
                long a = m.OpenConversation(); m.TryStartDialogue(3, out run); m.Show(); m.RequestMenu();
                m.EndConversation(a);
                Check(!m.IsActive && !m.DisplayRequested && !m.MenuRequested, "結束未清理");
                long b = m.OpenConversation(); m.TryStartDialogue(3, out run);
                m.EndConversation(a); Check(m.Owns(run) && m.CurrentConversationId == b, "舊 Close 清除新對話");
                m.OpenConversation(); Check(!m.IsActive, "新對話繼承上一段本輪");
            });
            test("無關對話結束不取消未點擊的 Shoot", () => {
                var m = new Model(); long run;
                m.TryStartShoot(5, out run); long conversation = m.OpenConversation();
                m.EndConversation(conversation);
                Check(m.Owns(run) && m.Phase == Model.CountdownPhase.Shoot, "無關對話取消了本地倒數");
            });
            test("轉場立即阻擋新啟動，解除後允許新場景啟動", () => {
                var m = new Model(); long old, next;
                m.TryStartShoot(3, out old); m.Show(); m.Reset(true); m.Tick(100);
                Check(!m.IsActive && !m.DisplayRequested && !m.TryStartShoot(3, out next), "轉場仍能啟動");
                m.Reset(); Check(m.TryStartShoot(3, out next) && old != next, "新場景未解鎖");
                Check(!m.TryTakeShootTimeout(old) && !m.CancelShoot(old), "舊場景回呼影響新場景");
            });
            test("無效秒數與 Tick 不污染狀態", () => {
                var m = new Model(); long run;
                foreach (double invalid in new[] {0d, -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity})
                    Check(!m.TryStartShoot(invalid, out run) && !m.IsActive, "接受無效秒數");
                Check(!m.TryStartDialogue(2, out run), "無對話仍可獨立啟動");
                m.TryStartShoot(2, out run);
                foreach (double invalid in new[] {0d, -1d, double.NaN, double.PositiveInfinity}) m.Tick(invalid);
                Check(m.Remaining == 2, "無效 Tick 改變剩餘時間");
            });
            test("讀檔重置清除本輪與顯示要求，但不重用舊識別", () => {
                var m = new Model(); long old, next;
                m.OpenConversation(); m.TryStartDialogue(3, out old); m.Show(); m.Reset();
                Check(!m.IsActive && !m.DisplayRequested && m.CurrentConversationId == 0, "讀檔重置不完整");
                m.TryStartShoot(4, out next);
                Check(next != old && !m.TryHandoff(old), "讀檔重用舊本輪");
            });
            test("本地清單延續剩餘時間，重複點擊不重置延遲", () => {
                var m = new Model(); long run;
                m.TryStartShoot(6, out run); m.Tick(2);
                Check(m.TryOpenShootMenu(run, 1.5) && m.Remaining == 4, "開清單重置倒數");
                m.Tick(1);
                Check(!m.TryOpenShootMenu(run, 10) && m.Phase == Model.CountdownPhase.ShootMenuOpening, "重複點擊覆蓋延遲");
                m.Tick(0.5);
                Check(m.Phase == Model.CountdownPhase.ShootMenu && m.Remaining == 2.5, "清單開啟時間錯誤");
                Check(m.TryCompleteShootMenu(run) && !m.TryCompleteShootMenu(run), "手動選項重複執行");
                Check(!m.TryTakeShootTimeout(run) && !m.TryTakeShootMenuTimeout(run), "手動選取後補發逾時");
            });
            test("開啟延遲中到期走未開清單事件，同時到達也以逾時優先", () => {
                foreach (double delay in new[] {2d, 3d}) {
                    var m = new Model(); long run;
                    m.TryStartShoot(2, out run); m.TryOpenShootMenu(run, delay); m.Tick(5);
                    Check(m.Phase == Model.CountdownPhase.ShootMenuOpening && m.IsExpired, "過期仍開清單");
                    Check(!m.TryTakeShootMenuTimeout(run) && m.TryTakeShootTimeout(run), "選錯逾時路徑");
                    Check(!m.TryTakeShootTimeout(run), "逾時重複執行");
                }
            });
            test("清單先開後到期，即使同一幀跨過兩者仍走清單逾時", () => {
                var m = new Model(); long run;
                m.TryStartShoot(3, out run); m.TryOpenShootMenu(run, 1); m.Tick(5);
                Check(m.Phase == Model.CountdownPhase.ShootMenu && m.IsExpired, "未依時間先後開啟");
                Check(!m.TryCompleteShootMenu(run) && !m.TryTakeShootTimeout(run), "到期後仍能手動選或走錯事件");
                Check(m.TryTakeShootMenuTimeout(run) && !m.TryTakeShootMenuTimeout(run), "清單逾時未唯一結算");
            });
            test("本地清單不被對話開關或 AttachMenu 接管", () => {
                foreach (double delay in new[] {0d, 2d}) {
                    var m = new Model(); long run, ignored;
                    m.TryStartShoot(6, out run); m.TryOpenShootMenu(run, delay); m.Tick(1);
                    long conversation = m.OpenConversation(); m.Show();
                    Check(m.IsShootPhase && !m.RequestMenu(), "對話接管本地倒數");
                    Check(!m.TryBindMenu(conversation, "menu", out ignored), "對話綁到本地清單");
                    Check(!m.TryStartDialogue(10, out ignored) && !m.TryHandoff(run), "覆蓋本地本輪");
                    m.EndConversation(conversation); m.OpenConversation();
                    Check(m.Owns(run) && m.Remaining == 5, "對話開關取消本地本輪");
                    Check(m.CancelShoot(run) && !m.IsActive, "本地取消失效");
                }
            });
            test("選項完成後可啟動新對話倒數，舊清單不能取消它", () => {
                var m = new Model(); long a, b;
                m.TryStartShoot(6, out a); m.TryOpenShootMenu(a, 0);
                Check(m.TryCompleteShootMenu(a), "選項未完成");
                m.OpenConversation(); Check(m.TryStartDialogue(5, out b), "選項完成仍佔用倒數");
                Check(!m.CancelShoot(a) && !m.TryCompleteShootMenu(a) && !m.TryTakeShootMenuTimeout(a), "舊清單影響對話");
                Check(m.Owns(b) && m.Remaining == 5, "對話倒數遭修改");
            });
            test("本地清單讀檔或轉場清理，舊回呼不能影響新輪", () => {
                foreach (double delay in new[] {0d, 1d}) {
                    var m = new Model(); long a, b;
                    m.TryStartShoot(4, out a); m.TryOpenShootMenu(a, delay); m.Reset(true);
                    Check(!m.IsActive && !m.TryOpenShootMenu(a, 0), "重置仍可開清單");
                    m.Reset(); m.TryStartShoot(8, out b); m.TryOpenShootMenu(b, 0);
                    Check(!m.CancelShoot(a) && !m.TryCompleteShootMenu(a), "舊輪取消新輪");
                    Check(m.Owns(b) && m.Remaining == 8, "重置後延遲或剩餘時間污染");
                }
            });
            test("無效開啟延遲與逾時後點擊不改變狀態", () => {
                var m = new Model(); long run;
                m.TryStartShoot(2, out run);
                foreach (double delay in new[] {-1d, double.NaN, double.PositiveInfinity})
                    Check(!m.TryOpenShootMenu(run, delay) && m.Phase == Model.CountdownPhase.Shoot, "接受無效延遲");
                Check(!m.TryOpenShootMenu(run + 1, 0), "接受錯誤本輪");
                m.Tick(2); Check(!m.TryOpenShootMenu(run, 0), "到期後仍開清單");
            });
            return results.ToArray();
        }
    }
}
"@
Add-Type -TypeDefinition ($model + [Environment]::NewLine + $cases) -Language CSharp
[ChoiceCountdownVerification.Cases]::Run()
