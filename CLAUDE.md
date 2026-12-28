# NHKProject — Unity 架構與相容性指南

開始分析、審查或修改前，請完整讀完本檔與根目錄的 [AGENTS.md](AGENTS.md)。若已從該檔進入，接著讀完本檔即可。
工作範圍、跨檔計畫確認、Unity 資產限制與 Editor 分工統一依 `AGENTS.md` 執行。

## 程式入口與職責

NHK 是以對話、養成與情緒系統為核心的 Unity 單機遊戲。以下程式路徑以 `Assets/Scripts/` 為起點。

- **共用狀態**由 [GameStatusService](Assets/Scripts/00_Save/GameStatusService.cs) 持有。跨模組從 `GameStatusService.Instance` 取得服務與 Model，不另建 Singleton 持有遊戲資料。
- **純 C# Model** 管理狀態、規則與事件。Bridge、LuaBridge、UI、Trigger 等 MonoBehaviour 負責轉接、顯示和觸發。設定由 Config 或 ScriptableObject 提供，存檔欄位由 DTO 承載。
- **初始化**由 `GameStatusService.Awake()` 呼叫 `InitializeGameModels()`。保留 `DefaultExecutionOrder(-900)` 與 `DontDestroyOnLoad`。先建立依賴，再建立使用它的服務。核心 Model 與服務就緒後才建立 `SaveManager`，接著用它載入 `GlobalProgress`，再初始化觸發與解鎖規則。
- **生命週期**由服務協調。新增共用狀態時，核對初始化、`StartNewGame()`、存讀檔、跨日及轉場。若角色實例可能重建，重新依 ID 取得實例並更新事件訂閱。

### 常用查找位置

| 要追查的行為 | 起點 |
| --- | --- |
| 主角、女主角、貼紙數與獎勵階段 | `01_PlayerStatus/Models/` 的 `ProtagonistStatusModel`、`HeroineStatusModel` |
| 時間推進、旗標、跨存檔進度 | `04_Time`、`09_Progress`、`10_GlobalProgress` |
| 轉場、Hub、主迴圈 | `07_ScenceChangeTask`、`14_Hub`、`19_MainLoop` |
| 請求判定與演出 | `16_Request` 的 `RequestRoller`、`RequestPerformanceManager` |
| 任務、階段門檻與獎勵 | `17_Quest` 的 `QuestModel`、`QuestStageModel`、`QuestRewardService` |
| 小遊戲、場景計時、群組狀態與按鈕 | `20_NhkMiniGame`、`21_SceneTools` |
| 對話、Lua、PlayMaker | `MyDialogueSystem`、`MyPlayMaker` 與各模組的 Bridge |
| 設定、主 UI 與立繪 | `00_Setting`、`05_MainUI`、`15_Tachie` |

這張表只列常用入口。其餘模組直接從 `Assets/Scripts/` 搜尋。數值、預設值與門檻應核對正式 Model、設定資產及呼叫端，避免在文件另存一套數字。

## 存檔與讀檔

主要檔案為 [GameSaveData](Assets/Scripts/00_Save/GameSaveData.cs) 與 [SaveGameManager](Assets/Scripts/00_Save/SaveGameManager.cs)。

### 儲存範圍

- **單一槽位**由 `SaveGame(slot)` 呼叫 `CollectSaveData()`，彙整各 Model 的 `ToSaveData()` 到 `GameSaveData`。用 Newtonsoft.Json 的 `JsonConvert` 寫入 `persistentDataPath` 下的 `gamesave_{slot}.json`。槽位 0 保留給自動存檔。對話資料由 Pixel Crushers 的 `SaveSystem.SaveToSlot(slot)` 存入同一槽位。
- **跨存檔進度**由 `GlobalProgressModel` 管理，獨立存入 `global_progress.json`。透過 `GameStatusService` 的 `UnlockGlobalFlag`、`SetGlobalValue`、`AddGlobalValue` 修改會立即寫檔。一般遊戲進度留在個別槽位。

### 讀檔順序

1. `LoadGame(slot)` 透過 `SceneController.ChangeScene` 走正式轉場管線，在 `onBeforeHandlers` 內還原資料，讓 ReadyHandler 取得完整狀態。
2. `ApplySaveData()` 呼叫各 Model 的 `LoadFromSaveData()`。還原期間不逐項廣播 UI 事件，也不觸發一般遊玩時的獎勵或跨階效果。
3. 自訂資料全部套用後，以 `NotifyGameStatusLoaded()` 觸發 `OnGameStatusLoaded`，各系統統一刷新。
4. 最後以 `SaveSystem.ApplySavedGameData` 還原 Pixel Crushers 資料。

禁止改用 `SaveSystem.LoadFromSlot` 的 `LoadSceneMode.Single` 路徑，會卸載 `GlobalStatusUI` 並跳過 ReadyHandler。場景中 Save System 元件的 **Save Current Scene** 必須取消勾選，由使用者在 Editor 確認。

### 修改存檔欄位

- 同步核對 DTO、`ToSaveData()`、`LoadFromSaveData()` 及根容器的收集與套用。舊存檔缺欄位時給合理預設，保留有效的 0 與 false。
- 多實例在執行期依 ID 存取。為維持既有存檔格式，`GameSaveData` 沿用同索引配對的 ID List 與 Data List，例如 `HeroineIDs` 配 `HeroineSaveDataList`。禁止直接加入 Dictionary。
- `CollectSaveData()` 同步寫入兩份清單。`ApplySaveData()` 檢查空值、長度不符與找不到的 ID，避免把資料套給錯誤角色。

## 時間與旗標

[ProgressFlagModel](Assets/Scripts/09_Progress/Model/ProgressFlagModel.cs) 管理布林旗標與數值變數。為相容舊腳本，`Contains(id)` 在同名數值大於 0 時也會回傳 true。

| `FlagLifetime` | 生效與清除時機 |
| --- | --- |
| `Persistent` | 隨槽位保存，直到明確移除或重設 |
| `Scene` | 切換場景時清除 |
| `UntilNextSlot`、`UntilNextPhase`、`UntilNextDay` | 分別於下一個 Slot、Phase 或跨日清除 |
| `NextDayAdd` | 下次跨日時轉為持久旗標 |
| `NextDayOnly` | 下次跨日時轉為當日旗標，再次跨日清除 |

預設值由 `ApplyAllDefaults()` 從 `Resources/Progress` 套用。時間與轉場事件由 `GameStatusService` 統一處理。跨日用 `ProgressFlags.HandleDayPassed()` 清除昨日旗標並啟用預約。新遊戲的初始時間刷新也可能發出 `OnDayPassed`，必須保留略過每日結算的保護。

## 女主角狀態

正式來源是 [01_PlayerStatus/Models/HeroineStatusModel.cs](Assets/Scripts/01_PlayerStatus/Models/HeroineStatusModel.cs)。由 `GameStatusService.Instance.Heroines` 依 ID 取得，測試用 Bridge 與 UI 也使用正式 Model。搜尋時留意 `State-Test/` 下的同名檔案。

修改時保留以下容易被忽略的行為。可調數值集中在正式 Model 頂部。

- `CurrentEmotion` 與 `Mood` 互相獨立。`Frustration` 只在開局與心情跨階時套用基準，同階、跨日或讀檔保留實際值。舊檔缺值時依已還原的心情階段補值。
- 每位角色的 `NotFollowMood` 預設關閉且隨角色存檔。開啟期間暫停跨階更新，跨日自動關閉，下次跨階才重新套用基準。
- 一次向上跨越兩個門檻時，依序通知 `OnFrustrationNearFull`、`OnFrustrationFull`。`FrustrationSliderVisualizer.OnReachedNearFull` 等畫面填色到達門檻才通知。保留原有比例與滿格事件，啟用、換角及讀檔不補發。
- `LibidoIncreasedToday` 逐角色保存。只有實際增加才記錄，滿值時加值與讀檔均不算。當日未增加才跨日衰減，新一天重新記錄。
- `Excitement` 獨立計算，不套用 Libido 倍率。跨日通常歸零，發情中依上限保留。`WeightedAddExcitement` 僅為 `AddExcitement` 的相容別名。`Orgasm` 跨日歸零，不自動增加 `HCount`。
- 週期與懷孕進度已有存讀檔邏輯，修改時核對 `CycleData` 與 `LoadCycle()`。處女狀態仍為預留介面。
- 情緒卡池、`PersonalSuspicion`、舊能力／等級／經驗／鎖定及女主角的 `StatusEffectModel` 已退役。舊型別可供資料搬移，禁止把舊門檻直接套到新數值。

## 小遊戲與轉場

- 單場遊玩的純 C# Model 可由場景 Controller 持有，參考 `20_NhkMiniGame/20_1Adventure` 的 `AdventureController`。跨場景共用資料由 `GameStatusService` 管理。
- 各遊戲自行安排時間推進、結算與返回場景。轉場統一走 `SceneController`。
- `SceneActionQueueModel` 仍在使用。命令由**下一個場景**的 `Task_ExecuteSceneActionQueue` 執行，進入小遊戲也算。需要返回時才執行的命令，在離開小遊戲前登記。保留既有執行順序與過期清除機制。
- 不恢復舊 `MinigameManager`、`IMinigameController`、Context 注入、舊結算與串關流程或 Queue 的 `Suspend`／`Resume`。`11_MiniGame` 與 `MyPlayMaker/actions/Minigame` 仍含現用工具。殘留參照由使用者在 Editor 清理，不為消除 Missing Script 重建退役類別。詳見 [舊小遊戲架構清理紀錄](Docs/MinigameManager-retirement.txt)。

### WoodenMan

`20_NhkMiniGame/20_2WoodenMan` 使用正式角色的 `Awake`。`WoodenManBehaviour.ID` 與 `HeroineID` 共用欄位，只接受已載入場景中唯一啟用的對象。

- 對話指令為 `WoodenMan(操作, 角色ID)`，操作可用 `Start`、`Pause`、`Stop`、`NotifyAction`。UnityEvent 與 C# 用 `StartGame()`，避免 Unity 自動呼叫 `Start()`。
- 暫停後開始會接續狀態與剩餘倒數，停止會清除本輪。開始、暫停與停止都不修改 Awake。滿值後由場景降低 Awake 再明確開始。
- 不恢復舊鬼怪系統、舊 FSM Action 或 `IsGhostActive`、`IsGhostActiveByID`。詳見 [WoodenMan 搬移紀錄](Docs/WoodenMan-retirement.txt)。

## 對話與 PlayMaker 工具

先找可沿用的命令或 Action。轉接工具負責解析參數、呼叫 Model 或服務及回報完成。修改公開名稱、參數或序列化欄位前，查對話、場景與 Prefab 的既有引用。

- **Sequencer** 參考 [SequencerCommandProgressFlag.cs](Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandProgressFlag.cs)。在 `PixelCrushers.DialogueSystem.SequencerCommands` 下繼承 `SequencerCommand`，命名為 `SequencerCommandXxx`。即時命令在 `Awake()` 解析並執行，完成後呼叫 `Stop()`。對話端省略類別前綴，例如 `ProgressFlag(Add, FlagID)`。
- **Lua** 查各模組的 `LuaBridge` 與函式註冊位置。追查劇情時從 `Assets/Dialogue Data/My Dialogue Database.asset` 的正式 Conversation 核對入口、條件、腳本與後續跳轉，留意同名備份。
- **PlayMaker** 參考 [ProgressFlagActions.cs](Assets/Scripts/MyPlayMaker/actions/ProgressFlag/ProgressFlagActions.cs)。在 `MyGame.Actions` 下繼承 `FsmStateAction`，沿用相近 Action 的欄位與 Inspector 標註。即時操作在 `OnEnter()` 執行並呼叫 `Finish()`。FSM 配置由使用者在 Editor 完成。

### 對話手冊

處理對話前，依 [協作規則](AGENTS.md#對話系統與演出文件維護) 查閱相關手冊。語法或行為有變動時，在同一次實作中更新對應文件。

| 文件 | 查閱與維護內容 |
| --- | --- |
| [PerformanceGuide.md](Docs/Dialogue/PerformanceGuide.md) | 演出節奏、留白、分支銜接與實際對話案例 |
| [Sequence.md](Docs/Dialogue/Sequence.md) | Sequencer 指令、排程、等待、完成訊息與 C# 實作對照 |
| [Conditions.md](Docs/Dialogue/Conditions.md) | Lua 查詢函式、條件判斷、連線優先度與評估時機 |
| [Script.md](Docs/Dialogue/Script.md) | Lua 寫入操作、旗標生命週期、數值變更與任務結算 |
| [Tachie.md](Docs/Dialogue/Tachie.md) | 立繪表情、圖層、姿勢、服裝相容性與進退場 |
| [DialogueUI.md](Docs/Dialogue/DialogueUI.md) | 字幕與選項面板、繼續按鈕、倒數、閱讀等待與動態文字 |

- 以現行程式碼、資產綁定及啟用條件為準。核對 Sequencer 的參數解析與 Lua 的註冊名稱、函式簽章及實際呼叫的服務。
- 更新語法時，同步調整索引與範例，交代用途、參數順序與型別、預設值、回傳值或完成時機、使用限制，並提供可直接套用的範例。改名或退役時，註明舊寫法是否相容及可用的替代方式。
- 新的演出慣例經實際對話案例確認後，再寫入 `PerformanceGuide.md`，附上 Conversation Title、節點 ID 與適用情境。單次劇情安排或臨時數值只作個案說明。

## UI 多語系

文字統一使用 Pixel Crushers Text Table，位置為 `Assets/Localization/MyTextTable/Common_TextTable.asset`。使用者在 Editor 維護 Key 與翻譯。

- **動態文字**參考 `StoryManager.Localize`。空 Key 回傳空字串，透過 `DialogueManager.GetLocalizedText(key)` 查表。結果為空時以繁體中文記錄警告並回傳 Key。帶參數時先查模板，再用 `string.Format` 填值。
- C# 已填入的字串不會自動切換語言。要即時切換時，讓 UI 在語言更新時重新查表，避免快取譯文。也要檢查重開 UI 與讀檔後的刷新。
- **靜態標籤**由使用者在 TMP 物件配置 `LocalizeUI`，程式不要覆寫同一欄位。切換語言由 `LanguageManager.SetLanguage` 呼叫 `UILocalizationManager.UpdateUIs`，進場後由 `Task_ReapplyLanguage` 再次套用。
