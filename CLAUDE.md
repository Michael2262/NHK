# CLAUDE.md — NHK 專案開發指南

本檔提供給 Claude Code（與其他 AI 協作工具）閱讀，說明本專案的架構慣例。
**動手前請先讀完「嚴格規則」「協作流程」「核心架構」「鐵則」四節**，避免破壞 Unity 資產參照、存檔相容性與初始化順序。

---

## 嚴格規則（絕對遵守）

**不可碰的檔案 —— 這些一律只「讀」不「寫」，除非我明確要求：**

1. **絕對不要修改或刪除任何 `.meta` 檔** —— 會造成 Unity GUID 參照斷裂、資產遺失。
2. **不要手動編輯 `.prefab`、`.unity`（場景）、`.asset`、`.controller` 等序列化檔**，除非我明確要求。這些檔優先「讀」不要「寫」。
3. **不要動 Spine 匯出檔**（`.skel`、`.atlas`，以及對應的 `.json`）與其 `.meta`。
4. **不要動產生物資料夾**：`Library/`、`Temp/`、`obj/`、`Logs/`、`.vs/`、`Builds/`。
5. **PlayMaker FSM 邏輯多半存在場景或 prefab 中（非純 C#）**。要調整 FSM 行為時，**先跟我說明你打算怎麼做，由我在 Editor 內手動操作**，不要自行去改場景／prefab 檔。

---

## 協作流程

- **你（Claude Code）負責編輯 `.cs` 等純文字程式碼檔**（不含翻譯字串與 CSV）。
- **你無法編譯或執行 Unity。** Compile 與 Play Mode 測試由我在 Unity Editor 進行。
- 我用 **Visual Studio** 開啟專案；你改檔後我會在 VS 重新載入。
- **有編譯錯誤或執行期錯誤時，我會把 Unity Console 的訊息貼給你，再請你修。**
- **大型或跨多檔的修改：先提出計畫讓我確認，再動手**，方便我逐筆審 diff。

---

## 專案概觀

- **引擎**：Unity（C#）
- **類型**：以對話、養成、情緒系統為核心的單機遊戲
- **關鍵第三方套件**：
  - **Pixel Crushers Dialogue System**：對話、劇情流程、Lua 變數、存檔（Saver/SaveSystem）
  - **DOTween**：動畫補間
  - **Newtonsoft.Json**：自訂存檔的序列化（**不是** Unity 內建 JsonUtility）
- **程式位置**：`Assets/Scripts/`，以 `數字_模組名` 編號分模組，單一 assembly（無 asmdef 切分）。

---

## 核心架構

### 1. `GameStatusService` —— 全域唯一的服務核心

`Assets/Scripts/00_Save/GameStatusService.cs`

- **Singleton MonoBehaviour**，掛在場景 GameObject 上，`DontDestroyOnLoad`。
- `[DefaultExecutionOrder(-900)]`：比一般腳本更早 `Awake`，確保其他系統存取時它已就緒。
- **職責**：作為服務定位器（Service Locator）+ 生命週期管理者。
  - `Awake → InitializeGameModels()`：用 `new` 實例化**所有** Model 與 Manager，並完成依賴注入。
  - 對外以唯讀屬性公開所有 Model（資料層）與 Manager/Service（邏輯層）。
  - 持有 `SaveManager`（`SaveGameManager`），所有檔案讀寫都委派給它。
  - 協調跨系統流程：`StartNewGame()`、`HandleDayPassed()`、`HandleSceneChanged()`、時間事件清 Flag 等。
- **存取方式**：`GameStatusService.Instance.Protagonist`、`.Heroines["xxx"]`、`.ProgressFlags`、`.SaveManager` …

> ⚠️ 幾乎所有跨模組的存取都從 `GameStatusService.Instance` 出發。新增系統時，把它的 Model/Manager 也註冊進 `InitializeGameModels()`，並視需要訂閱 `OnGameStatusLoaded`。

### 2. 每個模組的標準資料夾分工

各模組（`01_PlayerStatus`、`09_Progress` … 等）大致遵循以下分工：

| 資料夾 | 職責 | 是否 MonoBehaviour |
|--------|------|--------------------|
| `Models/` `Model/` | **模組核心**：狀態 + 邏輯 + 對外事件 | ❌ 純 C# 類別 |
| `DTO/` | **存檔項目**：`[Serializable]` 資料容器，與 Model 用 `ToSaveData()`/`LoadFromSaveData()` 對接 | ❌ 純 C# 類別 |
| `Config/` `SO/` | ScriptableObject 設定 / 資料庫，在 Inspector 拖入 `GameStatusService` | ❌ ScriptableObject |
| `BridgeAPI/` `Bridge/` `LuaBridge/` | **轉接層**：把 Model 方法暴露給 `Button.onClick` / `UnityEvent` / Dialogue System Lua | ✅ MonoBehaviour |
| `Trigger/` | 場景中監聽狀態並反應的元件 | ✅ MonoBehaviour |
| `UI/` | 視圖層 | ✅ MonoBehaviour |
| `Debug/` `DeBug/` | 除錯工具 | ✅ MonoBehaviour |
| `Editor/` | 自訂編輯器視窗（EditorWindow / CustomEditor） | ❌ Editor only |

**Model 是純 C# 類別（不是 MonoBehaviour）**，由 `GameStatusService` 用 `new` 建立並持有。
邏輯與狀態都放在 Model；MonoBehaviour 只做「轉接 / 顯示 / 觸發」。

### 3. 存檔架構（最重要，改動前務必理解）

#### 資料流

```
存檔：各 Model.ToSaveData() → 塞進 GameSaveData（根容器）→ Newtonsoft JSON → persistentDataPath
讀檔：JSON → GameSaveData → ApplySaveData() → 各 Model.LoadFromSaveData() → NotifyGameStatusLoaded() → 各系統整批 refresh
```

- **根容器**：`00_Save/GameSaveData.cs`。它彙整**散在各模組 `DTO/` 的存檔型別**
  （`ProtagonistSaveData`、`HeroineSaveData`、`ProgressFlagSaveData` …）。
- **讀寫器**：`00_Save/SaveGameManager.cs`
  - `SaveGame(slot)` → `CollectSaveData()` 收集所有 Model 狀態 → 寫 `gamesave_{slot}.json`，
    同時呼叫 `SaveSystem.SaveToSlot(slot)` 存 Pixel Crushers 對話資料。
  - `LoadGame(slot)` → **走 `SceneController.ChangeScene` 正規轉場管線**，
    在 `onBeforeHandlers` 套用存檔資料（`ApplySaveData`），再 `NotifyGameStatusLoaded`，
    最後套 Pixel Crushers 資料（`SaveSystem.ApplySavedGameData`）。

#### 兩種存檔範圍

| 範圍 | 型別 / 檔案 | 用途 |
|------|-------------|------|
| 單一存檔槽（per-slot） | `GameSaveData` → `gamesave_{n}.json` | 一般遊戲進度。槽位 0 為自動存檔（`AUTOSAVE_SLOT_INDEX`） |
| 跨存檔全域（cross-save） | `GlobalProgressModel` → `global_progress.json` | 解鎖 CG、通關次數等。`UnlockGlobalFlag` / `SetGlobalValue` / `AddGlobalValue` 會**即時寫檔** |

#### 為什麼 `GameSaveData` 用平行 List 而非 Dictionary

JSON 序列化（含 Unity JsonUtility）無法直接還原 `Dictionary`。
因此多實例資料（女主角、家人 RiskAgent）用**兩個對齊的 List** 模擬：

```csharp
public List<string> HeroineIDs;            // key
public List<HeroineSaveData> HeroineSaveDataList; // value（與 IDs 同 index 對齊）
```

> ✅ **新增可存檔的多實例資料時，必須沿用這個「ID List + Data List」配對 pattern**，
> 並在 `CollectSaveData()` / `ApplySaveData()` 兩端同步維護（含長度不匹配的防呆）。

---

## 模組地圖（`Assets/Scripts/`）

| 編號 | 模組 | 內容 |
|------|------|------|
| `00_Save` | 存檔核心 | `GameStatusService`、`GameSaveData`、`SaveGameManager`、全域進度 keys |
| `00_Setting` | 設定 | 遊戲設定 |
| `01_PlayerStatus` | 角色狀態 | 主角 / 女主角 Model、情緒卡池、解鎖、Bridge、Lua 橋接 |
| `02_ShopItemInventory` | 商店 / 道具 / 背包 | |
| `03_Skill` | 技能樹 | |
| `04_Time` | 時間系統 | Phase / Slot / Day 推進 |
| `05_MainUI` | 主 UI | |
| `06_Bridge` | 通用橋接層 | |
| `07_ScenceChangeTask` | 場景切換流程 | `SceneController` 轉場管線、ReadyHandler |
| `08_StatusEffect` | 狀態效果 | |
| `09_Progress` | 進度旗標系統 | `ProgressFlagModel`（Flag + 數值 Variable）、觸發器、解鎖條件 |
| `10_GlobalProgress` | 全域進度 | 跨存檔 `GlobalProgressModel` |
| `11_MiniGame` | 小遊戲元件 / 工具 | 部分仍在使用；舊 MinigameManager 架構已移除，勿整包視為退役 |
| `12_EncounterGenerator` | 遭遇 / 事件生成 | |
| `13_Risk` | 風險代理人（家人） | `RiskAgentModel` |
| `14_Hub` | Hub 場景控制 | `HubController` 等 ReadyHandler |
| `15_Tachie` | 立繪 | |
| `19_MainLoop` | 主迴圈 | |
| `20_NhkMiniGame` | NHK 小遊戲 | 各遊戲獨立 Model / Controller，例如 `20_1Adventure` |
| 工具庫 | `MyDialogueSystem` `MyPlayMaker` | 自製 Dialogue System / PlayMaker 工具 —— 見下方「兩個工具庫」專節 |
| 其他 | `Enum` `Router` `SO` `Spine` `Tool` `ImgChange` `Collider` `Cursor` `ParticleAndEffect` | 共用工具 / 第三方整合 |

---

## 小遊戲架構與舊流程退役（2026-11-02）

- **MinigameManager 舊架構已從程式碼移除，不再維護舊流程相容性。**
  `IMinigameController`、`MinigameContext`、`MinigameResult`、舊 Adapter / Mocker / Stub、
  舊結果計分與演出，以及 `ContinueToNextMinigameAction` / `OverrideReturnScene` 均已移除。
- **新增或修改小遊戲，不得要求依循 MinigameManager、實作舊介面或恢復舊 Context 注入流程。**
  各遊戲依需求建立純 C# Model 與場景端 Controller / Bridge；
  共用遊戲資料從 `GameStatusService.Instance` 取得，轉場仍走 `SceneController` 正規管線。
  場景內單次遊玩的 Model 可由該遊戲 Controller 持有（參考 `AdventureController`）；
  需要跨場景共用的狀態才由 `GameStatusService` 管理。
- 時間推進、結束結算與返回場景由個別遊戲流程明確安排，不再由舊 Manager 自動處理。
- `SceneActionQueueModel` 與 Queue 工具仍是現用的共用轉場功能。
  已移除舊串關專用的 `Suspend` / `Resume`；命令在下一場景的
  `Task_ExecuteSceneActionQueue` 執行（包含進入小遊戲），不等待小遊戲結束。
  若要在返回場景執行，應在離開小遊戲前才登記命令。既有執行順序與過期清除機制保留。
- `11_MiniGame` 與 `MyPlayMaker/actions/Minigame` 仍包含現用 UI 和共用工具，
  不可僅依資料夾名稱刪除或重新接回舊架構。
- 舊場景 / Prefab / FSM / ScriptableObject 及 `.meta` 的清理由使用者在 Unity Editor 完成。
  殘留參照應移除，不可為消除 Missing Script 而重建退役類別。
  本次變更清單與資產清理位置見 `Docs/MinigameManager-retirement.txt`。
- 舊 WoodenMan 鬼怪系統於 2026-12-01 移除：`WoodenManGameManager`、`GhostController`、
  `UiSliderSmoother`、九個舊 FSM Action、舊版 Sequencer 操作與其註冊的
  `IsGhostActive` / `IsGhostActiveByID` Lua 函式不再提供；`WoodenMan(...)` 名稱改由新版指令使用。
  新版位於 `20_NhkMiniGame/20_2WoodenMan`，直接使用正式角色 Awake；
  `WoodenManBehaviour.ID` 與 `HeroineID` 共用同一欄位。
  使用 `WoodenMan(Start, 角色ID)`、`WoodenMan(Pause, 角色ID)`、
  `WoodenMan(Stop, 角色ID)` 與 `WoodenMan(NotifyAction, 角色ID)`；
  Start 在暫停時接續原狀態與剩餘倒數，Stop 清除本輪，三種控制都不修改 Awake。
  UnityEvent／C# 的開始方法為 `StartGame()`，避免 Unity 自動呼叫 `Start()`。
  滿值後需由場景降低 Awake 再明確開始；查找只接受已載入場景中唯一啟用的對象。
  資產殘留與搬移步驟見 `Docs/WoodenMan-retirement.txt`，不得為舊參照恢復退役實作。

---

## 進度旗標系統（`09_Progress`）

`ProgressFlagModel` 同時管理**布林 Flag** 與**數值 Variable**，且 Flag 依生命週期分桶：

| `FlagLifetime` | 何時自動清除 |
|----------------|--------------|
| `Persistent` | 永不（存入存檔） |
| `Scene` | 切換場景 |
| `UntilNextSlot` | 時間推進一個 Slot |
| `UntilNextPhase` | 進入下一個 Phase |
| `UntilNextDay` | 跨日 |

- 語法糖：`AddPersistentFlag` / `AddSceneFlag` / `AddSlotFlag` / `AddPhaseFlag` / `AddDailyFlag`。
- 數值 `> 0` 也會被 `Contains()` 視為「擁有該 Flag」（為了舊腳本相容）。
- 清桶由 `GameStatusService` 訂閱時間 / 場景事件後呼叫（`ClearSlotFlags` 等）。
- 預設 Flag / Value 由 `ApplyAllDefaults()` 從 `Resources/Progress` 載入 `ProgressBaseDefinition` 套用。

---

## 兩個工具庫（高頻使用，新增工具請照範本）

這兩個資料夾是**自製工具的集中地**，劇情與 FSM 幾乎都靠它們驅動遊戲邏輯。
兩者的共通點：**工具本身不放邏輯，而是呼叫 `GameStatusService.Instance` 上的 Model/Manager**。

### `MyDialogueSystem/` —— 自製 Dialogue System 工具

針對 Pixel Crushers Dialogue System 擴充的工具集合：

- **`Sequencer/`（工具庫核心）**：自製 Sequencer Command，讓對話腳本能用一行指令驅動遊戲。
  - 繼承 `PixelCrushers.DialogueSystem.SequencerCommand`，命名空間放在
    `PixelCrushers.DialogueSystem.SequencerCommands`，類別名 `SequencerCommandXxx`。
  - 在 `Awake()` 解析參數（`GetParameter`、`GetParameterAsInt`…）→ 取 `GameStatusService.Instance` 上的 Model → 執行 → `Stop()`。
  - **對話腳本中的呼叫語法 = 去掉 `SequencerCommand` 前綴**，例如
    `SequencerCommandProgressFlag` → `ProgressFlag(Add, FlagID)`。
  - 既有命令涵蓋：情緒卡池、女主角數值/UI、進度旗標、時間、場景切換、Spine、立繪、音樂、劇情佇列、警告提示等。
    **新增同類功能時，先找有沒有現成命令可擴充，再決定要不要開新檔。**
- `LuaBridge/`：把 C# 函式註冊成 Dialogue System 的 Lua 函式（給對話條件式 / 腳本用）。
- `Manager/`（`StoryManager`）、`Trigger/`（`StoryTrigger`、`ConditionalStoryTrigger`）、`Bridge/`、`SaveDialogue/`：劇情排程、觸發與存檔監聽。

### `MyPlayMaker/` —— 自製 PlayMaker 工具

針對 PlayMaker（FSM）擴充的工具集合：

- **`actions/`（工具庫核心）**：自製 `FsmStateAction`，供 FSM 在 Editor 內拖用。
  - 繼承 `HutongGames.PlayMaker.FsmStateAction`，命名空間 `MyGame.Actions`。
  - 用 `[ActionCategory("...")]`、`[Tooltip]`、`[RequiredField]` 標註；欄位用 `FsmEnum`/`FsmInt`/SO 參照等。
  - 在 `OnEnter()` 取 `GameStatusService.Instance` 上的 Model → 執行 → `Finish()`。
  - 既有 action 依功能分子資料夾：`ProgressFlag/`、`Heroine/`、`Protagonist/`、`Minigame/`、
    `SaveSystem/`、`Scenario/`、`Spine/`、`Collider2DManager/`、`FsmValueManager/` 等。
- `Manager/`（`FsmValueManager`）、`SmallTool/`：FSM 數值管理與小工具。

> ⚠️ 你可以**新增 / 修改這些工具的 `.cs` 原始碼**；但**把工具實際掛到哪個 State、連哪條 transition、設哪個參數，是存在場景/prefab 裡的 FSM 設定** —— 依「嚴格規則 5」，那部分由我在 Editor 手動處理。

---

## 鐵則（修改前必讀）

1. **存檔相容性**：更動任何 `DTO/*SaveData` 欄位時要想到舊存檔。
   - 新增多實例可存檔資料 → 沿用 `IDs List + Data List` pattern。
   - 不要把 `Dictionary` 直接塞進 `GameSaveData`。

2. **初始化順序**：新系統的 Model/Manager 要在 `InitializeGameModels()` 內建立，
   依賴別人就排在被依賴者之後（`SaveManager` 依賴 `this`，固定最後實例化）。

3. **讀檔後刷新走事件**：`LoadFromSaveData` 期間**不要**逐項廣播 UI 事件，
   等 `NotifyGameStatusLoaded()` 統一觸發 `OnGameStatusLoaded`，各系統整批 refresh，
   避免訂閱者看到「半殘的世界狀態」。

4. **讀檔走 SceneController 管線**，不要用 `SaveSystem.LoadFromSlot` 的 `LoadSceneMode.Single`
   （會卸載 `GlobalStatusUI` 並跳過 ReadyHandler）。Unity 場景上 Save System 元件需**取消勾選
   "Save Current Scene"**。

5. **邏輯放 Model，不要放 MonoBehaviour**：Bridge / UI / Trigger 只做轉接與顯示。

6. **女主角數值以正式 `HeroineStatusModel` 為唯一來源**：
   - 多角色由 `GameStatusService.Heroines` 依 ID 持有；測試 Bridge / UI 亦使用正式 Model。
   - `Trust`、`Affinity`：0～999，初始 0；`Mood`：0～10，初始 5。
   - `Libido`：0～250；當日沒有實際增加才跨日衰減 2，滿值時正數 Add 不算增加。
     `LibidoIncreasedToday` 每位角色獨立保存，讀檔不算增加，跨日後重新記錄。
   - `Excitement`：0～100 的獨立浮點數，不套用 Libido 倍率；跨日平時歸零、發情中最多保留 50。
     Bridge / Lua 的 `WeightedAddExcitement` 舊名稱只作為 `AddExcitement` 別名。
   - `Orgasm`：0～100，跨日歸零，不自動增加 `HCount`。
   - 情緒只保留 `CurrentEmotion`（初始 Angry），與 `Mood` 互相獨立。
   - `Frustration`：0～100 的浮點數。開局與 `CurrentMoodState` 跨階時，依 Love／Happy／Normal／Unhappy／Livid 設為 0／20／40／60／80。
     可手動增減或設定，同階與換日保留實際值。讀檔保留已存數值，缺欄位才依已還原的心情階段補值。
     每位女主角的 `NotFollowMood` 預設為 false，隨角色存檔。開啟期間暫停跨階更新；換日自動關閉，從下次跨階起再套用基準。
     從下方跨入 98 時發出 `OnFrustrationNearFull`，達 100 時發出 `OnFrustrationFull`，一次跨過兩者時依此順序通知。
     `FrustrationSliderVisualizer` 的 `OnReachedNearFull` 在畫面填色到達該門檻時通知，保留原有比例與滿格事件；啟用、換角與讀檔不補發。
   - 情緒卡池、PersonalSuspicion、舊能力／等級／經驗／鎖定與女主角 StatusEffectModel 已退役。
     舊序列化工具可保留型別供搬移，但不得把舊門檻自動解讀為新數值。
   - 處女／週期／懷孕僅保留預留接口；可調數值集中在 Model 頂部。

---

## UI 多語系（程式端動態查表標準寫法）

文字來源統一是 **Pixel Crushers Text Table**（`Assets/Localization/MyTextTable/Common_TextTable.asset`）。
Key 的新增／翻譯內容由我在 Editor 維護，**程式只負責用 key 查表**。

**程式端動態查表**（UI 由 C# 塞字時一律用這個模式，範本：`StoryManager.Localize`、`HeroineStatusUI.Localize`）：

```csharp
private string Localize(string key)
{
    if (string.IsNullOrEmpty(key)) return "";
    string text = PixelCrushers.DialogueSystem.DialogueManager.GetLocalizedText(key);
    if (string.IsNullOrEmpty(text))
    {
        Debug.LogWarning($"[類別名] Text Table 找不到 Key: {key}");
        return key; // 查不到時 fallback 顯示 key 本身
    }
    return text;
}
```

- 需要帶參數時：先 `Localize(key)` 取模板，再 `string.Format(template, ...)` 填 `{0}` `{1}`
  （參考 `StoryManager` 的 `Tn` / `Ts` / `Tsn` 系列）。
- **注意刷新時機**：程式塞的字在切換語言當下**不會**自動更新，只有重新執行該段程式
  （重進場景、`OnGameStatusLoaded`、UI 重開）才會刷新。若該文字必須即時跟著語言切換，
  請在每次更新 UI 時重新查表，不要把查表結果快取起來。
- 對照組：**場景靜態標籤**用 Pixel Crushers `LocalizeUI` 元件（掛在 TMP 物件上，由我在 Editor 設定），
  切語言時 `LanguageManager.SetLanguage → UILocalizationManager.UpdateUIs` 會自動重查表，程式不用管。
  **不要在程式裡對掛了 LocalizeUI 的物件硬塞字**（會在 OnEnable/初始化時互相覆蓋）。
- 語言切換指揮鏈在 `00_Setting/SettingManager/LanguageManager.cs`；進場景後的保底刷新是
  `07_ScenceChangeTask/Initializer/Task/Task_ReapplyLanguage.cs`。

---

## 慣例

- **語言**：程式註解與 Debug 訊息以繁體中文為主，沿用既有風格。
- **序列化**：自訂存檔一律用 **Newtonsoft.Json**（`JsonConvert`），對話相關交給 **Pixel Crushers SaveSystem**。
- **存取全域狀態**：一律經 `GameStatusService.Instance`，不要自行再開 Singleton 持有遊戲資料。
- **多實例角色**：以 `Dictionary<string, Model>`（key = ID）儲存，從對應的 `Config`/`Database` SO 建立。
