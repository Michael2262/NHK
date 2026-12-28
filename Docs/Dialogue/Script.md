# Script｜進入節點時修改資料

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

把會改變遊戲結果的 Lua 寫在確定執行的節點。[ConversationModel.ExecuteEntry](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Model/Logic/Model/ConversationModel.cs) 先執行 Script，再呼叫 OnExecute。當句演出可能還沒開始。若要玩家看完整段才結算，讓成功路徑進入獨立的尾節點，取消、拒絕與重試繞過它。另查有無 FSM、Sequence、UnityEvent 或任務服務已發過同一份獎勵。

## 可以直接套用的組合

**一天一次的對話**。這是示意，`Flag_ExampleTalk` 要換成實際旗標，50 是範例門檻。入口 Conditions 如下。

```lua
GetTrust("sister") >= 50 and not Flag("Flag_ExampleTalk")
```

在成功結尾填 Script。若這段也推進時間，先確認「今天」指推進前還是推進後。

```lua
SetFlagWithLifetime("Flag_ExampleTalk", "UntilNextDay")
```

**聊天結算**。298 #15 的 Script 對應以下兩個動作。該格 Sequence 同時負責收起立繪。這組數字只代表這一段對話。

```lua
AddTrust("sister", 2)
AddMood("sister", 1)
```

**每次進入重新判斷扣款**。先在入口用 `GetMoney() >= 100` 控制是否可選，確定購買後把扣款結果存進專用 Dialogue 變數，再以 `Variable["ExamplePaid"] == true` 與 `== false` 分支。這裡的變數是範例，先在資料庫確認名稱、布林型別與用途。

```lua
Variable["ExamplePaid"] = ReduceMoney(100)
```

`ReduceMoney`、`ReduceSkillPoints` 接受正的扣除量，不足時失敗。不要再同時用 `AddMoney(-100)`。成功後才能發物品，返回選單時避免再次經過扣款格。

## 進度、變數與清除時機

下表的 `ID` 代表同一個示意名稱。左右兩種寫法擇一，若下一個條件立即依賴新值，優先用 Script。`Persistent` 是當前存檔的進度。跨存檔進度另走 GlobalProgress。

| 生效範圍 | Script | 對應 Sequence |
|---|---|---|
| 寫入後持續保留 | `SetFlag("ID")` | `ProgressFlag(Add, ID);` |
| 切場景清除 | `SetFlagWithLifetime("ID", "Scene")` | `ProgressFlag(Scene, ID);` |
| 下一個 Slot 清除 | `SetFlagWithLifetime("ID", "UntilNextSlot")` | `ProgressFlag(Slot, ID);` |
| 下一個 Phase 清除 | `SetFlagWithLifetime("ID", "UntilNextPhase")` | `ProgressFlag(Phase, ID);` |
| 跨日清除 | `SetFlagWithLifetime("ID", "UntilNextDay")` | `ProgressFlag(Day, ID);` |
| 下次跨日轉為持久 | `SetFlagWithLifetime("ID", "NextDayAdd")` | `ProgressFlag(NextDayAdd, ID);` |
| 只在隔天生效 | `SetFlagWithLifetime("ID", "NextDayOnly")` | `ProgressFlag(NextDayOnly, ID);` |
| 移除同名資料及預約 | `RemoveFlag("ID")` | `ProgressFlag(Remove, ID);` |
| 設定整數 | `SetValue("Key", 3)` | `ProgressFlag(SetInt, Key, 3);` |
| 增減整數 | `AddValue("Key", -1)` | `ProgressFlag(AddInt, Key, -1);` |

- [ProgressLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/ProgressLuaBridge.cs) 對 lifetime 採精確字串比對，未識別值會落到 Persistent。大小寫或拼字錯誤可能讓每日事件永遠不再觸發。
- [ProgressFlagModel](../../Assets/Scripts/09_Progress/Model/ProgressFlagModel.cs) 的 `RemoveFlag` 會清掉所有生命週期、隔日預約及同名數值。只想歸零用 `SetValue("Key", 0)`。避免布林與整數共用名稱。
- `Variable["StoryBranch"] = 2` 是 Pixel Crushers 變數，`Value("StoryBranch")` 查的是 NHK 進度數值。兩者沒有自動同步。`SetFsmInt("Count", GetFsmInt("Count") + 1)` 又是另一個場景 FSM 的值，須有正確的 FsmStatBridge。

## 寫入前檢查

| 類型 | 實際使用與限制 |
|---|---|
| 情緒與心情 | `SetCurrentEmotion("sister", "Shy")` 寫當前情緒。`AddMood` 可能跨階並更新 Frustration 基準。純表演用 [TachieControl](Tachie.md)。`SetNotFollowMood` 逐角色保存，跨日關閉 |
| 通用數值 | `Set` 給目標值，`Add` 給變化量。多個 Lua 入口把 double 轉為 int。上限、強制操作與實際增量依 [主角 Model](../../Assets/Scripts/01_PlayerStatus/Models/ProtagonistStatusModel.cs) 和 [女主角 Model](../../Assets/Scripts/01_PlayerStatus/Models/HeroineStatusModel.cs) 判定。`WeightedAddExcitement` 是相容別名 |
| 任務 | `MissionIssue(GetRewardLevel())` 發整張，`QuestIncreaseSuccessCount("Quest_Trash")` 計單項。318 #98 先判斷 `QuestCanClaim`，#109 才 `QuestClaimReward("Quest_Trash")`。新分支需要處理領取失敗時，保存回傳值後再顯示成功文字，避免另加貼紙 |
| 時間 | `AdvanceMinisWithinDay(3)` 限當日。`PlayAdvanceShortTime()` 等 Lua 呼叫回傳布林，不能把它當演出完成通知。要等時間演完再換句用 [Sequence](Sequence.md) 的 `PlayAdvanceShortTime(wait);`。只推進一次 |
| 場景 | `SetFsmBool("Ready", true)` 等依賴場上綁定。按 ID 或群組修改可用 `FsmValue`。查詢函式 `GetIdInt` 不能據此推導出 `SetIdInt` |

## 寫入索引（87 個）

表內列實際 Lua 名稱與參數順序。字串值加引號，布林用 `true`／`false`。`—` 表示無參數或無回傳。即使回傳布林，下列操作也會嘗試修改狀態，不放進 Conditions。

### [ProgressLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/ProgressLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `SetFlag(flagName)` | 字串 | — |
| `SetFlagWithLifetime(flagName, lifetime)` | 字串、字串 | — |
| `RemoveFlag(flagName)` | 字串 | — |
| `SetValue(key, value)` | 字串、數字 | — |
| `AddValue(key, amount)` | 字串、數字 | — |

### [TimeLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/TimeLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `AdvanceMinis(minis)` | 數字 | 布林 |
| `AdvanceMinisWithinDay(minis)` | 數字 | 布林 |
| `AdvanceShortTime()` | — | 布林 |
| `AdvanceMediumTime()` | — | 布林 |
| `AdvanceLongTime()` | — | 布林 |
| `PlayAdvanceMinis(minis)` | 數字 | 布林 |
| `PlayAdvanceMinisWithinDay(minis)` | 數字 | 布林 |
| `PlayAdvanceShortTime()` | — | 布林 |
| `PlayAdvanceMediumTime()` | — | 布林 |
| `PlayAdvanceLongTime()` | — | 布林 |
| `CancelTimeFlow()` | — | — |

### [HeroineLuaBridge](../../Assets/Scripts/01_PlayerStatus/LuaBridge/HeroineLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `SetPregnancyState(heroineID, stateName)` | 字串、字串 | — |
| `SetPregnancyProbability(heroineID, value)` | 字串、數字 | — |
| `SetCyclePhase(heroineID, phaseName)` | 字串、字串 | — |
| `ClearPregnancy(heroineID)` | 字串 | — |
| `TryConceive(heroineID)` | 字串 | 布林 |
| `SetMood(heroineID, value)` | 字串、數字 | — |
| `AddMood(heroineID, amount)` | 字串、數字 | — |
| `SetOrgasm(heroineID, value)` | 字串、數字 | — |
| `AddOrgasm(heroineID, amount)` | 字串、數字 | — |
| `SetNotFollowMood(heroineID, value)` | 字串、布林 | — |
| `SetFrustration(heroineID, value)` | 字串、數字 | — |
| `AddFrustration(heroineID, amount)` | 字串、數字 | — |
| `SetExcitement(heroineID, value)` | 字串、數字 | — |
| `AddExcitement(heroineID, amount)` | 字串、數字 | — |
| `WeightedAddExcitement(heroineID, amount)` | 字串、數字 | — |
| `SetCurrentEmotion(heroineID, emotionName)` | 字串、字串 | — |
| `SetAwake(heroineID, value)` | 字串、數字 | — |
| `AddAwake(heroineID, amount)` | 字串、數字 | — |
| `SetInterest(heroineID, value)` | 字串、數字 | — |
| `AddInterest(heroineID, amount)` | 字串、數字 | — |
| `SetLibido(heroineID, value)` | 字串、數字 | — |
| `AddLibido(heroineID, amount)` | 字串、數字 | — |
| `SetTrust(heroineID, value)` | 字串、數字 | — |
| `AddTrust(heroineID, amount)` | 字串、數字 | — |
| `SetAffinity(heroineID, value)` | 字串、數字 | — |
| `AddAffinity(heroineID, amount)` | 字串、數字 | — |
| `SetHCount(heroineID, value)` | 字串、數字 | — |
| `AddHCount(heroineID, amount)` | 字串、數字 | — |
| `SetInHeat(heroineID, value)` | 字串、布林 | — |
| `SetInPout(heroineID, value)` | 字串、布林 | — |

### [ProtagonistLuaBridge](../../Assets/Scripts/01_PlayerStatus/LuaBridge/ProtagonistLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `AddLuck(amount)` | 數字 | — |
| `SetLuck(value)` | 數字或代碼 | — |
| `ForceAddStamina(value)` | 數字 | — |
| `ForceAddShootTimes(value)` | 數字 | — |
| `SetShootTimes(value)` | 數字 | — |
| `AddRoomMessLevel(value)` | 數字 | — |
| `SetRoomMessLevel(value)` | 數字 | — |
| `AddStickerCount(value)` | 數字 | — |
| `SetStickerCount(value)` | 數字 | — |
| `AddRewardLevel(amount)` | 數字 | — |
| `SetRewardLevel(value)` | 數字 | — |
| `AddLust(value)` | 數字 | — |
| `SetLust(value)` | 數字 | — |
| `SetHardness(value)` | 數字 | — |
| `AddHardness(amount)` | 數字 | — |
| `ForceAddHardness(amount)` | 數字 | — |
| `AddShootTimesMax(value)` | 數字 | — |
| `SetShootTimesMax(value)` | 數字 | — |
| `AddStaminaMax(value)` | 數字 | — |
| `SetStaminaMax(value)` | 數字 | — |
| `AddStamina(value)` | 數字 | — |
| `SetStamina(value)` | 數字 | — |
| `AddMoney(value)` | 數字 | — |
| `ReduceMoney(amount)` | 數字 | 布林 |
| `SetMoney(value)` | 數字 | — |
| `AddSkillPoints(value)` | 數字 | — |
| `ReduceSkillPoints(amount)` | 數字 | 布林 |
| `SetSkillPoints(value)` | 數字 | — |
| `AddShootTimes(amount)` | 數字 | — |
| `SetSemen(value)` | 數字 | — |
| `AddSemen(amount)` | 數字 | — |

### [QuestLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/QuestLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `MissionIssue(level)` | 數字 | 布林 |
| `QuestSetActive(questID, active)` | 字串、布林 | 布林 |
| `QuestIncreaseSuccessCount(questID)` | 字串 | 布林 |
| `QuestClaimNextReward()` | — | 布林 |
| `QuestClaimReward(questID)` | 字串 | 布林 |

### [FsmStatBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/MiniGame/FsmStatBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `SetFsmInt(varName, value)` | 字串、數字 | — |
| `SetFsmFloat(varName, value)` | 字串、數字 | — |
| `SetFsmString(varName, value)` | 字串、字串 | — |
| `SetFsmBool(varName, value)` | 字串、布林 | — |
| `SetFsmEnum(varName, value)` | 字串、字串 | — |
