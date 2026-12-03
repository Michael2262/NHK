# 使用專案內真正的純 C# Spine runtime，加上最小的 Unity／對話測試替身。
# 不載入 Unity Editor、不產生遊戲組件；畫面、生命週期與按鈕操作仍需在 Editor 驗證。
# 執行：pwsh -NoProfile -File Tests/Standalone/Test-SpinePlaybackWait.ps1
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$runtimeRoot = Join-Path $projectRoot 'Assets/Spine/Runtime/spine-csharp'
# Spine 同時附帶 MonoGame 的顏色型別；獨立 .NET 測試使用 ColorOther，排除 MonoGame 版本。
$sources = @(Get-ChildItem -LiteralPath $runtimeRoot -Filter '*.cs' -Recurse |
    Where-Object Name -ne 'ColorMono.cs' | ForEach-Object FullName)
$sources += @(
    'Assets/Scripts/Enum/MySpineSystem.cs'
    'Assets/Scripts/Spine/SpineAni/SpineAnimationCompletion.cs'
    'Assets/Scripts/Spine/SpineAni/SpineAnimationController.cs'
    'Assets/Scripts/Spine/SpineAni/SpinePlayByList.cs'
    'Assets/Scripts/MyDialogueSystem/Bridge/NhkContinueButtonSession.cs'
    'Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SpineDialogueLineCleanup.cs'
    'Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpinePlay.cs'
    'Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineListPlay.cs'
    'Tests/Standalone/SpinePlaybackWaitHarness.cs'
) | ForEach-Object { Join-Path $projectRoot $_ }
# Unity 的序列化欄位由測試注入；此處僅略過編譯器對未直接賦值私有欄位的警告。
Add-Type -Path $sources -CompilerOptions '/nowarn:0649'
[SpinePlaybackWaitHarness]::Run()
