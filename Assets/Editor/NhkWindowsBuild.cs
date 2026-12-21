#if UNITY_EDITOR_WIN
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using Debug = UnityEngine.Debug;

// 在 Burst 和 Spine 的建置回呼之後整理 Windows Player。
internal sealed class NhkWindowsBuild : IPostprocessBuildWithReport
{
    public int callbackOrder => int.MaxValue;

    public void OnPostprocessBuild(BuildReport report)
    {
        var summary = report.summary;
        if (summary.platform != BuildTarget.StandaloneWindows64 &&
            summary.platform != BuildTarget.StandaloneWindows) return;
        // 回呼執行中，Unity 可能還沒有寫入最終結果。
        if (summary.result == BuildResult.Failed || summary.result == BuildResult.Cancelled ||
            !string.Equals(Path.GetFileName(summary.outputPath), Player, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            string source = Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath), "Tools", "NhkLauncher.cs");
            string root = Path.GetDirectoryName(Path.GetFullPath(summary.outputPath));
            Package(root, PlayerSettings.bundleVersion, source);
            Debug.Log("[NHK] 已建立啟動器。發布時請包含隱藏的 Game 資料夾：" + root);
        }
        catch (Exception error)
        {
            throw new BuildFailedException("[NHK] Windows 版本整理失敗：" + error.Message);
        }
    }

    const string Player = "NHK.exe";
    const string Manifest = ".nhk-build";
    const string BurstFolder = "NHK_BurstDebugInformation_DoNotShip";

    // 只處理遊戲的建置項目，保留輸出目錄裡的說明文件與其他無關檔案。
    static readonly string[] PlayerFiles =
    {
        Player, "UnityPlayer.dll", "UnityCrashHandler64.exe",
        "WinPixEventRuntime.dll", "GameAssembly.dll", "UnityPlayer.pdb",
        "NHK.pdb", "UnityCrashHandler64.pdb", "GameAssembly.pdb", "SymbolMap"
    };
    static readonly string[] PlayerFolders = { "NHK_Data", "MonoBleedingEdge", "D3D12" };

    internal static void Package(string root, string version, string source)
    {
        string exe = Path.Combine(root, Player);
        string game = Path.Combine(root, "Game");
        string burst = Path.Combine(root, BurstFolder);
        string parent = Path.GetDirectoryName(root);
        if (string.IsNullOrEmpty(parent) || File.Exists(Path.Combine(root, Manifest)) ||
            string.Equals(Path.GetFileName(root), "NHK_DebugSymbols", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(exe) || !Directory.Exists(Path.Combine(root, "NHK_Data")) ||
            !File.Exists(Path.Combine(root, "UnityPlayer.dll")) ||
            FileVersionInfo.GetVersionInfo(exe).ProductName == "NHK Launcher")
            throw new IOException("請將完整的 NHK.exe 建置到獨立的版本資料夾，勿選取內層 Game。");

        CheckPath(root);
        bool replace = Directory.Exists(game);
        if (File.Exists(game)) throw new IOException("已有同名檔案：" + game);
        if (replace) VerifyPreviousBuild(game);

        string stage = Path.Combine(root, ".nhk-" + Guid.NewGuid().ToString("N"));
        string launcher = Path.Combine(stage, Player);
        string previous = Path.Combine(stage, "Previous");
        string next = Path.Combine(stage, "Game");
        string backup = null;
        Directory.CreateDirectory(next);
        var moved = new List<string>();
        bool installed = false;
        try
        {
            CompileLauncher(source, exe, launcher);
            foreach (string name in PlayerFiles.Where(n => File.Exists(Path.Combine(root, n)))
                         .Concat(PlayerFolders.Where(n => Directory.Exists(Path.Combine(root, n)))))
            {
                string item = Path.Combine(root, name);
                CheckPath(item);
                Move(item, Path.Combine(next, name));
                moved.Add(name);
            }
            File.WriteAllLines(Path.Combine(next, Manifest), Inventory(next));
            File.SetAttributes(next, File.GetAttributes(next) | FileAttributes.Hidden);
            if (Directory.Exists(burst))
            {
                CheckPath(burst);
                string archive = Path.Combine(parent, "NHK_DebugSymbols");
                Directory.CreateDirectory(archive);
                CheckPath(archive);
                string label = string.Join("_", version.Split(Path.GetInvalidFileNameChars()));
                string destination = Path.Combine(archive, label + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
                Directory.Move(burst, destination);
                backup = destination;
            }

            if (replace) Directory.Move(game, previous);
            Directory.Move(next, game);
            installed = true;
            File.Move(launcher, exe);
        }
        catch
        {
            // 還原已移動的項目。若還原也失敗，保留暫存目錄供手動復原。
            if (installed) Directory.Move(game, next);
            if (Directory.Exists(previous)) Directory.Move(previous, game);
            foreach (string name in moved)
                Move(Path.Combine(next, name), Path.Combine(root, name));
            if (backup != null) Directory.Move(backup, burst);
            Directory.Delete(stage, true);
            throw;
        }

        if (backup != null) Debug.Log("[NHK] Burst 除錯資料已備份至 " + backup);
        try
        {
            if (replace) VerifyPreviousBuild(previous);
            Directory.Delete(stage, true);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[NHK] 舊版本尚未清除，發布前請檢查 " + stage + "：" + error.Message);
        }
    }

    static void Move(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    static void CheckPath(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("為避免修改連結指向的資料，請使用一般檔案或資料夾：" + path);
    }

    static void VerifyPreviousBuild(string directory)
    {
        CheckPath(directory);
        string manifest = Path.Combine(directory, Manifest);
        if (!File.Exists(manifest) || !File.Exists(Path.Combine(directory, Player)) ||
            !Directory.Exists(Path.Combine(directory, "NHK_Data")) ||
            !Inventory(directory).SequenceEqual(File.ReadLines(manifest)))
            throw new IOException("Game 不屬於此工具或內容已變動，已保留原檔。請改用新的版本目錄：" + directory);
    }

    // 記錄相對路徑、大小及修改時間，避免重建時誤刪手動放進 Game 的資料。
    static IEnumerable<string> Inventory(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        var entries = new List<string>();
        while (pending.Count > 0)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(pending.Pop()))
            {
                CheckPath(path);
                string relative = path.Substring(root.Length + 1);
                if (relative == Manifest) continue;
                if (Directory.Exists(path))
                {
                    pending.Push(path);
                    entries.Add(relative + "\\");
                }
                else
                {
                    var file = new FileInfo(path);
                    entries.Add(relative + "|" + file.Length + "|" + file.LastWriteTimeUtc.Ticks);
                }
            }
        }
        entries.Sort(StringComparer.Ordinal);
        return entries;
    }

    static void CompileLauncher(string source, string player, string output)
    {
        string compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"Microsoft.NET\Framework\v4.0.30319\csc.exe");
        if (!File.Exists(compiler)) throw new FileNotFoundException("找不到 .NET Framework 編譯器：" + compiler);
        if (!File.Exists(source)) throw new FileNotFoundException("找不到啟動器原始碼：" + source);
        string icon = Path.ChangeExtension(output, ".ico");
        ExportPlayerIcon(player, icon);
        var start = new ProcessStartInfo(compiler,
            "/nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll " +
            "/win32icon:\"" + icon + "\" /out:\"" + output + "\" \"" + source + "\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        using (Process process = Process.Start(start))
        {
            string log = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0 || !File.Exists(output))
                throw new IOException("啟動器編譯失敗：" + log);
        }
    }

    // 從實際建置的 EXE 讀取整組圖示，保留各種尺寸，無須修改 Unity 貼圖匯入設定。
    static void ExportPlayerIcon(string player, string output)
    {
        const int LoadAsDataFile = 2, GroupIcon = 14, Icon = 3;
        IntPtr module = LoadLibraryEx(player, IntPtr.Zero, LoadAsDataFile);
        if (module == IntPtr.Zero) throw new IOException("無法讀取遊戲圖示：" + player);
        try
        {
            byte[] group = null;
            EnumResourceNames(module, (IntPtr)GroupIcon, (handle, type, name, data) =>
            {
                group = ReadResource(handle, type, name);
                return false;
            }, IntPtr.Zero);
            if (group == null) throw new IOException("NHK.exe 沒有遊戲圖示。");

            // RT_GROUP_ICON 的 14 位元組記錄以資源 ID 結尾，ICO 則用 4 位元組檔案位移。
            int count = BitConverter.ToUInt16(group, 4);
            int offset = 6 + 16 * count;
            var images = new List<byte[]>();
            using (var writer = new BinaryWriter(File.Create(output)))
            {
                writer.Write(group, 0, 6);
                for (int i = 0; i < count; i++)
                {
                    int entry = 6 + i * 14;
                    int id = BitConverter.ToUInt16(group, entry + 12);
                    byte[] image = ReadResource(module, (IntPtr)Icon, (IntPtr)id);
                    writer.Write(group, entry, 8);
                    writer.Write(image.Length);
                    writer.Write(offset);
                    offset += image.Length;
                    images.Add(image);
                }
                foreach (byte[] image in images) writer.Write(image);
            }
        }
        finally { FreeLibrary(module); }
    }

    static byte[] ReadResource(IntPtr module, IntPtr type, IntPtr name)
    {
        IntPtr resource = FindResource(module, name, type);
        int size = SizeofResource(module, resource);
        IntPtr address = LockResource(LoadResource(module, resource));
        if (size <= 0 || address == IntPtr.Zero) throw new IOException("讀取圖示資源失敗。");
        var bytes = new byte[size];
        Marshal.Copy(address, bytes, 0, size);
        return bytes;
    }

    delegate bool VisitResource(IntPtr module, IntPtr type, IntPtr name, IntPtr data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string path, IntPtr file, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool EnumResourceNames(IntPtr module, IntPtr type, VisitResource visit, IntPtr data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32")] static extern int SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32")] static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32")] static extern IntPtr LockResource(IntPtr resource);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr module);
}
#endif
