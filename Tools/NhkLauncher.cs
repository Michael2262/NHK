// 由 Assets/Editor/NhkWindowsBuild.cs 使用 Windows 的 .NET Framework 編譯器獨立建置。
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: AssemblyProduct("NHK Launcher")]
[assembly: AssemblyTitle("NHK")]

internal static class NhkLauncher
{
    [STAThread]
    private static int Main(string[] args)
    {
        string game = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Game");
        string player = Path.Combine(game, "NHK.exe");
        try
        {
            if (!File.Exists(player))
                throw new FileNotFoundException(@"找不到 Game\NHK.exe，請完整解壓縮遊戲，並保留隱藏的 Game 資料夾。");

            var start = new ProcessStartInfo(player)
            {
                UseShellExecute = false,
                WorkingDirectory = game,
                Arguments = string.Join(" ", Array.ConvertAll(args, QuoteArgument))
            };
            using (Process process = Process.Start(start))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "NHK 啟動失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    // Windows 引號前和字尾的反斜線要加倍，才能保留路徑、空字串和內嵌引號。
    private static string QuoteArgument(string value)
    {
        return "\"" + Regex.Replace(value, @"(\\*)(""|\z)", match =>
            new string('\\', match.Groups[1].Length * 2) +
            (match.Groups[2].Length == 0 ? "" : "\\\"")) + "\"";
    }
}
