# Conditions｜決定哪些節點能走

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

在候選節點填一個會回傳真假的 Lua 運算式。空白表示這裡沒有額外的 Lua 限制，仍受連線、優先度與選項設定影響。只讀資料，因為同一候選可能反覆被評估。下列例句以專案 ID 示範，門檻和旗標要依劇情選定。

## 常用條件

| 目的 | 可套用的寫法 | 判斷重點 |
|---|---|---|
| 限今天未聊過 | `GetTrust("sister") >= 50 and not Flag("Flag_ExampleTalk")` | 自訂示意 ID。完成後才在 [Script](Script.md) 寫入當日旗標 |
| 心情落在一段範圍 | `GetMood("sister") >= 4 and GetMood("sister") < 7` | 285 #12。上界交給下一段，避免重疊 |
| 心情低或鬧彆扭 | `GetMood("sister") < 4 or IsInPout("sister")` | 301 #77。再加體力限制時，先把整個 or 包在括號內 |
| 現在的情緒 | `GetCurrentEmotion("sister") == "Shy"` | 情緒、心情階段、立繪是三件事。換臉不會寫入 Model |
| 服裝 | `IsBodyMode("Sister", "Uniform")` | 查 VisualMode。姿勢如 Worry1 不能當服裝 |
| 週日 | `DayOfWeek() == 0` | 294 #25。週一為 1，週六為 6，亦可用 `IsDayOfWeek("Monday")` |
| 指定階段且今天有時間 | `GetPhase() == 2 and CanAdvanceMinisWithinDay(3)` | Phase 是索引，Slot 在當前 Phase 內，Mini 在當前 Slot 內 |
| 值在範圍內 | `Value("Value_IntroMood") > 0 and Value("Value_IntroMood") <= 4` | 進度數值。使用半形比較符號 |
| 有道具且數量足夠 | `HasItemCount("chocolate", 2)` | 物品 ID 須核對當前道具表。也可用 `ItemCount("chocolate") >= 2` |
| 可領指定獎勵 | `QuestCanClaim("Quest_Trash")` | 318 #98。已完成與仍可領取分開判定 |
| 可發整張任務 | `MissionCanIssue(GetRewardLevel())` | Mission 用等級，個別 Quest 用字串 ID |
| Dialogue 變數 | `Variable["BranchPick"] == 1` | 301 #78。確認這輪有重新寫入 |
| 此節點尚未觸及 | `Dialog[thisID].SimStatus == "Untouched"` | 319 #4。要另接可重訪的路徑，如 #16 |
| 場景 FSM | `GetIdInt("MainFsm", "fsm_LocalExcitedLv") > 10` | 試算表語法例。ID、變數名和型別都須在該場景存在 |

相等用 `==`、不等用 `~=`、否定用 `not`。Lua 的 0 與空字串都是真值，數值要明寫比較。不要把 `Value("Key")` 單獨當作「大於零」。Conditions 不加 `return`，不貼入 `[lua(...)]`、分號串接的多個動作或 Sequence。

## 會回傳哪些狀態字串

這些查詢可直接與帶引號的字串比較，例如 `GetCurrentSleepState("sister") == "Wake"`。找不到角色時可能回傳空字串。資料庫對話角色 Sister、正式 Model 的 sister、FSM 自訂字串要分開核對。

| 函式 | 對應的程式列舉 |
|---|---|
| `GetCurrentEmotion` | [Normal、Angry、Shy、Worried、Maternal、Relaxed、Disappointed](../../Assets/Scripts/Enum/HeroineEmotionCardType.cs) |
| `GetCurrentMoodState` | [Livid、Unhappy、Normal、Happy、Love](../../Assets/Scripts/01_PlayerStatus/Models/HeroineStatusModel.cs) |
| `GetCurrentSleepState` | [DeepSleep、SoundSleep、Sleep、HalfAwake、Dazed、Wake](../../Assets/Scripts/Enum/HeroineSleepState.cs) |
| `GetCyclePhase` | [Period、AfterPeriod、Ovulation、AfterOvulation、BeforePeriod、BeforePregnant、Pregnant](../../Assets/Scripts/Enum/OvulationTypes.cs) |
| `GetPregnancyState` | NotPregnant、EarlyPregnancy、Pregnant |
| `GetCurrentOvulationDayType` | Safe、Normal、Danger |

舊例的 `GetDominantEmotion`、`IsShyHigh`、`IsMaternalHigh`、`IsDisappointmentHigh` 未見於目前的專案 Lua 註冊。若企劃要判斷「現在的情緒」才用 GetCurrentEmotion，不能把舊卡片數量直接轉成情緒相等判斷。

## 評估時機與分支

[ConversationModel.GetState／EvaluateLinksAtPriority](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Model/Logic/Model/ConversationModel.cs) 會在評估目的節點時設定 `thisID`。一般流程進入當前節點後執行 Script 與 OnExecute，再建立字幕、評估後繼連線。若當次包含連線且非 linear group，這一步可以早於當句 Sequence 播放。GlobalStatusUI 目前將 `reevaluateLinksAfterSubtitle` 與 `useLinearGroupMode` 都設為 0，依 [OnFinishedSubtitle](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Controller/ConversationController.cs) 的一般路徑，播完不會再查一次連線。另有群組、強制連線及略過執行的路徑。

- 同一條路上，若要寫入後馬上判斷，優先在前一節點的 Script 寫入。若值來自 `WeightedRandom`、`RequestRoll` 或場景事件，在動作和讀值之間放一個不依賴結果的中繼節點。等動作完成再進入它，並從它分支。只在同一句尾端加 `Delay` 無法保證重新判斷。
- 多條條件同時成立時要核對 link priority、連線順序、群組、失敗處理與 Player 選項。互斥條件試上下界，另測全都不成立、有多條成立及取消返回。
- [GlobalStatusUI](../../Assets/MyScenes/Global/GlobalStatusUI.unity) 啟用 SimStatus。`WasOffered` 表示曾列為選項，`WasDisplayed` 表示已顯示，不能當作獎勵一定已入帳的證明。`thisID` 指正在檢查的那一格。要查別格須核對其 Conversation 和 ID，重編號後再查一次。
- `Flag` 查到同名正數也會成立。`BundleHasAnyFlag("FlagBundle_SpecialTopics")` 從 `Resources/Progress/FlagBundle/` 依檔名查組合，任一有效成員成立即可。找不到組合會警告並回傳 false。避免把找不到服務或 ID 的預設值誤當成劇情成立。

## 到哪裡確認函式能用

[BootstrapSceneLoader](../../Assets/Scripts/07_ScenceChangeTask/BootstrapSceneLoader.cs) 載入 [CoreManager](../../Assets/Resources/CoreManager.prefab)，上面有 StoryManager、進度、時間、道具、任務與請求難度 Bridge。[GlobalStatusUI](../../Assets/MyScenes/Global/GlobalStatusUI.unity) 的 `//Dialogue Manager` 掛著兩個角色 Bridge。這些都是靜態綁定，單開測試場景時還要確認初始化、元件啟用和 Model 實例。

`GetFsm*` 依賴掛載的 FsmStatBridge 或 FsmHeroineEmotionBridge，`GetId*` 依賴場景的 FsmValueManager。不可從某個小遊戲有註冊推論所有場景都有。`RequestDifficulty*` 回傳難度文字，適合放在台詞中顯示。需要成功與否時看 [RequestRoll](Sequence.md) 寫入的旗標。

## 查詢索引（79 個）

以 `Assets/Scripts` 的 `Lua.RegisterFunction` 對照 C# 簽章。表內是呼叫格式，實填時用值取代參數名，字串要加引號。數字欄含橋接端的 int、float、double。會修改資料的布林函式列在 [Script](Script.md)，文字排版列在 [對話框](DialogueUI.md)。

### [ProgressLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/ProgressLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `Flag(flagName)` | 字串 | 布林 |
| `BundleHasAnyFlag(bundleName)` | 字串 | 布林 |
| `Value(key)` | 字串 | 數字 |

### [TimeLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/TimeLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `GetDay()` | — | 數字 |
| `DayOfWeek()` | — | 數字 |
| `IsDayOfWeek(day)` | 字串 | 布林 |
| `IsWeekend()` | — | 布林 |
| `IsWeekday()` | — | 布林 |
| `GetPhase()` | — | 數字 |
| `IsPhase(phase)` | 字串 | 布林 |
| `GetSlot()` | — | 數字 |
| `GetMini()` | — | 數字 |
| `GetMinisInCurrentSlot()` | — | 數字 |
| `GetRemainingMinisInDay()` | — | 數字 |
| `CanAdvanceMinisWithinDay(minis)` | 數字 | 布林 |
| `IsTimeFlowing()` | — | 布林 |

### [HeroineLuaBridge](../../Assets/Scripts/01_PlayerStatus/LuaBridge/HeroineLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `IsBodyMode(characterID, mode)` | 字串、字串 | 布林 |
| `GetCyclePhase(heroineID)` | 字串 | 字串 |
| `GetCyclePhaseDay(heroineID)` | 字串 | 數字 |
| `GetCycleDay(heroineID)` | 字串 | 數字 |
| `GetCycleLength(heroineID)` | 字串 | 數字 |
| `IsCyclePaused(heroineID)` | 字串 | 布林 |
| `GetPregnancyProbability(heroineID)` | 字串 | 數字 |
| `GetPregnancyState(heroineID)` | 字串 | 字串 |
| `GetEarlyPregnancyDaysElapsed(heroineID)` | 字串 | 數字 |
| `GetCurrentOvulationDayType(heroineID)` | 字串 | 字串 |
| `GetMood(heroineID)` | 字串 | 數字 |
| `GetCurrentMoodState(heroineID)` | 字串 | 字串 |
| `GetOrgasm(heroineID)` | 字串 | 數字 |
| `GetNotFollowMood(heroineID)` | 字串 | 布林 |
| `GetFrustration(heroineID)` | 字串 | 數字 |
| `GetFrustrationMax(heroineID)` | 字串 | 數字 |
| `GetExcitement(heroineID)` | 字串 | 數字 |
| `GetCurrentEmotion(heroineID)` | 字串 | 字串 |
| `GetAwake(heroineID)` | 字串 | 數字 |
| `GetCurrentSleepState(heroineID)` | 字串 | 字串 |
| `GetInterest(heroineID)` | 字串 | 數字 |
| `GetLibido(heroineID)` | 字串 | 數字 |
| `GetTrust(heroineID)` | 字串 | 數字 |
| `GetAffinity(heroineID)` | 字串 | 數字 |
| `GetHCount(heroineID)` | 字串 | 數字 |
| `IsInHeat(heroineID)` | 字串 | 布林 |
| `IsInPout(heroineID)` | 字串 | 布林 |

### [ProtagonistLuaBridge](../../Assets/Scripts/01_PlayerStatus/LuaBridge/ProtagonistLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `GetLuck()` | — | 數字 |
| `GetRoomMessLevel()` | — | 數字 |
| `GetStickerCount()` | — | 數字 |
| `GetRewardLevel()` | — | 數字 |
| `GetLust()` | — | 數字 |
| `GetHardness()` | — | 數字 |
| `GetShootTimesMax()` | — | 數字 |
| `GetStaminaMax()` | — | 數字 |
| `GetStamina()` | — | 數字 |
| `GetMoney()` | — | 數字 |
| `GetSkillPoints()` | — | 數字 |
| `GetSemen()` | — | 數字 |
| `IsOverShoot()` | — | 布林 |
| `GetShootTimes()` | — | 數字 |

### [InventoryLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/InventoryLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `HasItem(itemID)` | 字串 | 布林 |
| `HasItemCount(itemID, count)` | 字串、數字 | 布林 |
| `ItemCount(itemID)` | 字串 | 數字 |

### [QuestLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/QuestLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `MissionCanIssue(level)` | 數字 | 布林 |
| `MissionIsIssued(level)` | 數字 | 布林 |
| `QuestIsActive(questID)` | 字串 | 布林 |
| `QuestIsCompleted(questID)` | 字串 | 布林 |
| `QuestCanClaim(questID)` | 字串 | 布林 |
| `QuestHasIncomplete()` | — | 布林 |
| `QuestHasUnclaimedRewards()` | — | 布林 |

### [RequestDifficultyLuaBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/RequestDifficultyLuaBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `RequestDifficulty(archetypeID)` | 字串 | 字串 |
| `RequestDifficultyBonus(archetypeID, bonus)` | 字串、數字 | 字串 |

### [FsmStatBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/MiniGame/FsmStatBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `GetFsmInt(varName)` | 字串 | 整數 |
| `GetFsmFloat(varName)` | 字串 | 數字 |
| `GetFsmString(varName)` | 字串 | 字串 |
| `GetFsmBool(varName)` | 字串 | 布林 |
| `GetFsmEnum(varName)` | 字串 | 字串 |

### [FsmValueManager](../../Assets/Scripts/MyPlayMaker/Manager/FsmValueManager.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `GetIdInt(id, varName)` | 字串、字串 | 整數 |
| `GetIdFloat(id, varName)` | 字串、字串 | 數字 |
| `GetIdBool(id, varName)` | 字串、字串 | 布林 |
| `GetIdString(id, varName)` | 字串、字串 | 字串 |

### [FsmHeroineEmotionBridge](../../Assets/Scripts/MyDialogueSystem/LuaBridge/MiniGame/FsmHeroineEmotionBridge.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `GetFsmEmotion()` | — | 字串 |
