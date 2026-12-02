# 僅編譯純 C# 門檻 Model；UnityEvent、畫面刷新與 Actor 生命週期由 Unity Editor 驗證。
# 執行方式：pwsh -NoProfile -File Tests/Standalone/Test-InsertCGRemainingTimeModel.ps1
$ErrorActionPreference = 'Stop'
$modelPath = Join-Path $PSScriptRoot '../../Assets/Scripts/15_Tachie/Models/InsertCGRemainingTimeModel.cs'
Add-Type -TypeDefinition (Get-Content -LiteralPath $modelPath -Raw) -Language CSharp

function Assert-True([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}

$model = [InsertCGRemainingTimeModel]::new(2)
Assert-True (-not $model.TryTrigger(3)) '剩三秒時不應觸發兩秒門檻。'
Assert-True (-not $model.TryTrigger(2.001)) '尚未到門檻不應提早觸發。'
Assert-True ($model.TryTrigger(2)) '剩兩秒時應觸發。'
Assert-True (-not $model.TryTrigger(2)) '同一幀重入不應再次觸發。'
Assert-True (-not $model.TryTrigger(0)) '後續到零秒不應再次觸發。'
'通過：恰好到達門檻只觸發一次，重入與後續更新不重複。'

$model = [InsertCGRemainingTimeModel]::new(2)
Assert-True (-not $model.TryTrigger(2.5)) '尚未跨過門檻。'
Assert-True ($model.TryTrigger(0.5)) '跳幀跨過門檻仍須觸發。'
'通過：跳幀跨過門檻不漏發。'

$model = [InsertCGRemainingTimeModel]::new(5)
Assert-True ($model.TryTrigger(3)) '初始時長少於門檻應在第一次檢查觸發。'
'通過：短播放初始即符合門檻。'

$model = [InsertCGRemainingTimeModel]::new(0)
Assert-True (-not $model.TryTrigger(0.001)) '零秒門檻不應提早觸發。'
Assert-True ($model.TryTrigger(-0.01)) '跳幀超過零秒仍須觸發。'
$instant = [InsertCGRemainingTimeModel]::new(0)
Assert-True ($instant.TryTrigger(0)) '零秒播放也須觸發。'
'通過：零秒門檻及零秒播放。'

$model = [InsertCGRemainingTimeModel]::new(1)
Assert-True (-not $model.TryTrigger(2)) '暫停前尚未達到門檻。'
Assert-True (-not $model.TryTrigger(2)) '續播時相同剩餘秒數不應提早觸發。'
Assert-True ($model.TryTrigger(1)) '續播後首次到達門檻應觸發。'
Assert-True (-not $model.TryTrigger(1)) '觸發後再次暫停續播不應重複。'
$next = [InsertCGRemainingTimeModel]::new(1)
Assert-True ($next.TryTrigger(1)) '新一輪應可以重新觸發。'
'通過：沿用同輪狀態不重複，新一輪可重新觸發。'

$model = [InsertCGRemainingTimeModel]::new(1)
foreach ($invalid in @([double]::NaN, [double]::PositiveInfinity, [double]::NegativeInfinity)) {
    Assert-True (-not $model.TryTrigger($invalid)) '無效時間不應消耗門檻事件。'
}
Assert-True ($model.TryTrigger(1)) '無效輸入後有效時間仍應觸發。'
foreach ($invalid in @(-1, [double]::NaN, [double]::PositiveInfinity, [double]::NegativeInfinity)) {
    $rejected = $false
    try { $null = [InsertCGRemainingTimeModel]::new($invalid) }
    catch {
        if ($_.Exception.InnerException -is [ArgumentOutOfRangeException]) { $rejected = $true }
        else { throw }
    }
    Assert-True $rejected '無效門檻設定未被拒絕。'
}
'通過：無效設定被拒絕，無效時間不消耗通知。'
