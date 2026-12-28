# 對話框｜選項、字幕、閱讀等待

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

[GlobalStatusUI](../../Assets/MyScenes/Global/GlobalStatusUI.unity) 的 Dialogue Manager 引用 [專案 JRPG UI](../../Assets/Prefabs/JRPG%20Template%20Standard%20Dialogue%20UI.prefab)。以下索引依該 Prefab 的 menuPanels 和 subtitlePanels 引用順序，已排除名稱相近的未綁定備份。切換前先看此次場景是否另有覆寫。

## 選項放哪裡

在**選項出現前一格**指定 `SetMenuPanel(Player, 編號);`。選項本身的 Sequence 會在選中後執行，可用來決定下一層選單。若後面要回主選單，明確切回 0 或呼叫端需要的編號。

| 編號 | 面板名稱 | 可複製的 Sequence |
|---|---|---|
| 0 | Middle Response Menu Panel（預設） | `SetMenuPanel(Player, 0);` |
| 1 | Bubble Response Menu Panel | `SetMenuPanel(Player, 1);` |
| 2 | Bubble Response Menu Panel 2 | `SetMenuPanel(Player, 2);` |
| 3 | Sub Response Menu Panel | `SetMenuPanel(Player, 3);` |
| 4 | Side Response Menu Panel | `SetMenuPanel(Player, 4);` |
| 5 | Bubble Sub L Response Menu Panel | `SetMenuPanel(Player, 5);` |
| 6 | Bubble Sub R Response Menu Panel | `SetMenuPanel(Player, 6);` |

**案例**。285 #1 先隱藏字幕再切 1，選「講講話」的 #3 改成 5。298 #29 在女主角台詞末切回 0，接 Player #35。310 #1 的側欄是 4。這些是各段的選擇，不必把所有分支都改成同一種。

[SetPanel](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Sequencer/Sequencer.cs) 控制角色的**字幕框**。例如 `SetPanel(Sister, 1);` 改成 Angry，`SetPanel(Sister, 0);` 回 Basic。預設從後續字幕生效。要立即套用，第三參數填字面值 `immediate`，例如 `SetPanel(Sister, 1, immediate);`。目前 0 是 Basic、1 是 Angry、2 是 Empty、3 是 Black，PC 和 NPC 的預設引用都是 Basic。`SisterB`、`BrotherB` 是獨立 Actor 名稱，與 `Sister`、`Brother` 分開核對。

## 隱藏與還原

| Sequence | 作用 |
|---|---|
| `SubtitlePanel(hide);` | 隱藏目前開啟的 NHK 字幕框並記錄，省略操作亦為 hide |
| `SubtitlePanel(hide, shared);` | 只處理主框／共用框 |
| `SubtitlePanel(hide, actor);` | 只處理 Actor 自訂框 |
| `SubtitlePanel(hide, SisterB);` | 只處理該 Actor 的框 |
| `SubtitlePanel(show, shared);` | 只重開指定範圍內仍有隱藏記錄的框 |
| `SubtitlePanel(reset);` | 清掉還原記錄，保持當前顯示狀態 |

[SubtitlePanel](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSubtitlePanel.cs) 走面板的開關動畫，下一次有台詞時仍可自然開框。若只想暫時騰出畫面給選單，通常不必改面板編號。若要影響選單，另看 `SetMenuPanel` 和 Response Menu Sequence 欄。

原生 `SetDialoguePanel(false);`／`SetDialoguePanel(true);` 切換整個對話面板。`ClearSubtitleText(all);` 或 `ClearSubtitleText(0);` 清文字。只想當下把主字幕框收起來時，優先用 `SubtitlePanel(hide, shared);`，避免把整個對話 UI 一起關掉。

## 如何讓玩家讀完

場景序列化設定為單一對話、Continue 模式 Optional、Default Sequence 為 `Delay({{end}})`，NPC 字幕可與回應同時存在，Player 預設不重播選項字幕，且強制顯示選單。場景裡的最低字幕秒數為 20、每秒字數為 1，實際時長仍受覆寫與當句命令影響。**Sequence 留空和填入一個立即結束的指令，可能有不同閱讀時間。**

| 需求 | Sequence | 行為與還原 |
|---|---|---|
| 手動閱讀為主 | `SetDefaultWait(true);` | 當句及後續有台詞的句子補原生 `{{end}}` 等待，仍可依設定繼續。結尾用 `SetDefaultWait(false);` |
| 使用玩家設定秒數 | `{{wait}};` | StoryManager 將捷徑展開成 Delay。`Delay({{end}});` 則用原生字幕時長 |
| 整段強制自動 | `SetAutoDialogue(true);` | 用 StoryManager 的等待秒數，限制手動換句。`SetAutoDialogue(false);` 還原 |
| 自訂框自動、主框可手動 | `SetActorAutoDialogue(true);` | 依實際面板分流。false 還原啟用前狀態，另設 Auto 或 DefaultWait 會退出分流 |
| 本句放慢打字 | `SlowTypewriter(5);` | 每秒 5 字，省略為 15。直接放當句，不排 `@`。等打字完成，換句還原 |
| 鎖住輸入再交還 | `ContinueButton(off);` → `ContinueButton(on);` | 疊加計數，解除一層並請求顯示。鎖不會自己延長 Sequence。`reset` 清計數但不主動顯示 |
| 先看 3 秒，之後停住 | `ContinueButton(wait, 3);` | 隱藏按鈕、計時後在同句等點擊。自動模式會暫停到換句 |
| 先看 3 秒，自動換句 | `ContinueButton(auto, 3);` | 自行管理當句鎖，不用額外 off／on。避免同句再強制 Continue |
| 調整原生繼續模式 | `SetContinueMode(false);`、`SetContinueMode(original);` | false 為 Never，true 為 Always，Optional 允許手動繼續但不強制等。與 NHK 鎖分開 |

[NhkAutoDialogueBridge](../../Assets/Scripts/MyDialogueSystem/Bridge/NhkAutoDialogueBridge.cs) 由指令按需掛載。DefaultWait 遇明確的 `Delay`、`None` 或 `Continue` 不再補等待。等待模式開啟時，無文字且無指令的中繼格會在當次播放補 `None()`，沒有重播的玩家選項不補閱讀等待。Auto 啟用時優先。對話結束／排隊交接會清理等待模式，下一段獨立設定。內部 `NhkAutoDialogueWait`、`NhkDefaultDialogueWait` 由程式注入。

舊 `ContinueButtonLock(on)` 對應現在的 `ContinueButton(off)`，舊 off 對應現在的 on。舊名稱沒有相容別名。詳見 [遷移說明](../ContinueButton-migration.txt)。

## 按鈕欄位與限時選單

| 欄位 | 何時使用 |
|---|---|
| Conditions | 節點可否成立。顯示無效項目另受 includeInvalidEntries、Show Invalid 等設定影響 |
| Button Style／Button Skin | 前者在 [NhkUIMenuPanel](../../Assets/Scripts/MyDialogueSystem/OptionImage/NhkUIMenuPanel.cs) 選完整模板，ID 區分大小寫。後者在按鈕內換皮膚與背景 |
| Option Image／Option Conditions | 圖片 ID 與顯示圖片的 Lua 條件。只控制圖片，不拿來擋路線 |
| NG Conditions | 條件成立優先用 Ng 圖片與紅字。若不能購買，仍需分支或扣款檢查 |
| Narration／StaminaPreview | 額外敘述／滑入預覽。正數回復、負數消耗、0 不顯示。實際體力另行處理 |
| Right Click Select | 指定右鍵選項與逾時優先候選，須可見可點 |

[按鈕實作](../../Assets/Scripts/MyDialogueSystem/OptionImage/NhkUIResponseButton.cs) 需對應模板與引用。限時時，在選項前一格放以下 Sequence，並確認場上有 NhkDialogueUI、NhkUIMenuPanel 與 ChoiceCountdownDisplay。

```text
ChoiceCountdown(Start, 5);
ChoiceCountdown(AttachMenu);
ChoiceCountdown(Show);
```

Start 不覆蓋現有倒數。AttachMenu 接管目前或本對話下一組選項。Show／Hide 只影響顯示，Cancel 結束。逾時優先選可用且有勾選的項目，否則取第一個可用項目。手動右鍵沒有這個備援。未接管不自選。Shoot 本地清單另外處理，見 [倒數設定](../ChoiceCountdown-setup.txt)。

## 台詞內插入本地化文字

在 Dialogue Text 用 `[lua(T("Key"))]`、`[lua(TBn("Key", 3))]`。用正式 Text Table 已有的 Key 取代範例。`T` 原樣顯示，`TR`、`TE`、`TG`、`TP`、`TB` 依序包 em2 至 em6。後綴 n 傳數字、s 傳另一個本地化 Key、sn 先 Key 再數字。留意模板佔位符。以下 24 個函式由 StoryManager 註冊。

### [StoryManager](../../Assets/Scripts/MyDialogueSystem/Manager/StoryManager.cs)

| Lua 呼叫格式 | 參數型別（依序） | 回傳 |
|---|---|---|
| `T(key)` | 字串 | 字串 |
| `Tn(key, value)` | 字串、數字 | 字串 |
| `Ts(key, argKey)` | 字串、字串 | 字串 |
| `Tsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
| `TR(key)` | 字串 | 字串 |
| `TRn(key, value)` | 字串、數字 | 字串 |
| `TRs(key, argKey)` | 字串、字串 | 字串 |
| `TRsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
| `TE(key)` | 字串 | 字串 |
| `TEn(key, value)` | 字串、數字 | 字串 |
| `TEs(key, argKey)` | 字串、字串 | 字串 |
| `TEsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
| `TG(key)` | 字串 | 字串 |
| `TGn(key, value)` | 字串、數字 | 字串 |
| `TGs(key, argKey)` | 字串、字串 | 字串 |
| `TGsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
| `TP(key)` | 字串 | 字串 |
| `TPn(key, value)` | 字串、數字 | 字串 |
| `TPs(key, argKey)` | 字串、字串 | 字串 |
| `TPsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
| `TB(key)` | 字串 | 字串 |
| `TBn(key, value)` | 字串、數字 | 字串 |
| `TBs(key, argKey)` | 字串、字串 | 字串 |
| `TBsn(key, argKey, value)` | 字串、字串、數字 | 字串 |
