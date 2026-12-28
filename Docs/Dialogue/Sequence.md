# Sequence｜指令與排程速查

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

**先選欄位**。能否進入看 Conditions，進入當下的資料變更優先放 Script，需要畫面、時序或跨系統操作再用 Sequence。同一筆消耗或獎勵只選一處執行。以下 `[ ]` 包住可省略參數時，輸入時去掉括號。`[var=名稱]` 是實際的變數替換語法，須保留。中文參數代表要換掉的值，場景 ID 和資產名不可自行猜測。

## 同一句怎麼安排先後

[原生 Sequencer](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Sequencer/Sequencer.cs) 以分號分隔指令。沒有排程的指令一般從同一時間開始。分行方便閱讀，無法讓第二個動作等第一個完成。

| 要做的事 | 寫法 | 何時用 |
|---|---|---|
| 保留原有節奏 | 留空 | 允許 Default Sequence 或 NHK 等待模式處理，參考 [閱讀等待](DialogueUI.md) |
| 明確不加等待 | `None();` | 無字轉接格。先看是否已有其他等待來源 |
| 等秒數／字幕時長 | `Delay(0.5);`、`Delay({{end}});` | 延長整句，其他未排程命令仍會立即開始 |
| 句首後指定秒數 | `TachieControl(Eye, Sister, Half)@0.4;` | 第 0.4 秒改眼神。可能被提早跳過 |
| 句尾動作 | `required Anim(Stop)@{{end}};` | 必須在跳過時也補執行的收尾才加 required。不要套在所有表情或 Continue 上 |
| 動作完成後接續 | `Curtain(Cover, 0.5)->Message(Covered);` | 另一命令以 `@Message(Covered)` 接收。確認發送端真的等到動作完成 |
| 要求往下走 | `Continue();` | 立即請求繼續，避免放在希望玩家停留的有字節點 |

**先遮幕再揭開**。需要唯一啟用的 SceneCurtain。下例中兩個命令由訊息串起。若中間還要換圖，另確認換圖命令的完成時機。

```text
Curtain(Cover, 0.5)->Message(Covered);
Curtain(Reveal, 0.5)@Message(Covered);
```

`TachieControl`、`Anim` 送出動作後很快結束。它們發出的完成訊息不能證明淡入或 Animator 已播完。遇到必須看完的演出，優先採用有完成回呼的命令。只擋玩家點擊與延長當句是兩件事。

**常見誤用**。`Delay(2); Continue();` 兩個指令同時開始。需要鎖住 2 秒再自動前進時用 `ContinueButton(auto, 2);`。要 2 秒後才發出繼續請求，可用 `Continue()@2;`，這不會單獨禁止手動跳過。

## 分支、劇情和提示

| 指令 | 用法 |
|---|---|
| `PlayStory(標題[, 模式]);` | 使用完整 Conversation Title。對話中 Queue（此指令預設）排隊、Priority 插到前面、Interrupt 中斷、Skip 忙碌就略過。`PlayStory(Sticker/Get);` 見 285 #145 |
| `ClearStoryQueue();` | 清掉待播佇列。先確認是否會丟掉別段排好的劇情 |
| `RandomizeNextEntry();` | 原生隨機下一格。適合等權候選，放在實際分岔處。保留候選的條件與優先度 |
| `WeightedRandom(23, 77);` | 寫 `Variable["BranchPick"]`，第一項為 1。負數按 0，總和為 0 時警告並退到 1。`WeightedRandom([var=A], [var=B], 100-sum);` 扣掉前面總和，`80-prev` 扣前一項 |
| `SetVariable(Route, 2);` | 原生寫入 Dialogue 變數。結果供條件立即使用時，優先考慮 Script 的 `Variable["Route"] = 2` |
| `SetBranch(2);`、`SetBranch(2, Route);` | 預設寫 Dialogue 變數 StoryBranch，第二參數可改名，與 BranchPick 分開 |
| `StoryAlert(Key[, 秒數, 參數…]);` | 用本地化 Key 顯示公告。另見 [台詞文字函式](DialogueUI.md) |
| `Bark(對話標題[, 說話者, 聽者]);`、`BarkKey(Key[, 說話者, 聽者]);` | 前者走 Bark 對話，後者用 Text Table。說話者或子物件需有可用 Bark UI |
| `AutoSave();` | 走 GameStatusService 的自動存檔。只放在明確的存檔時機，別放在可能反覆進入的預覽格 |

**寫完 BranchPick 再讀**。301 #46 的 Sequence 先抽權重，正常路徑經過 #80 再走 #78 或 #79。新做法也可用一個普通的中繼格 `None();`，從它連到 `Variable["BranchPick"] == 1` 和 `Variable["BranchPick"] == 2`。中繼格本身不讀結果。若寫入端非同步，先等它完成。詳見 [條件評估順序](Conditions.md)。

## 進度、物品與角色

| 指令 | 用途與參數 |
|---|---|
| `ProgressFlag(動作, ID[, 數字]);` | Add、Scene、Slot、Phase、Day、NextDayAdd、NextDayOnly、Remove、SetInt、AddInt。與 Lua 的 [生命週期對照](Script.md) |
| `AddItem(物品ID[, 數量]);`、`Item(Add, 物品ID, 2);` | 加入背包，數量預設 1。兩個入口擇一，另查 [道具取得說明](../Item-acquisition-migration.txt) |
| `Item(Remove, 物品ID, 1);`、`Item(Set, 物品ID, 3);`、`Item(Check, 物品ID, 變數名);` | 扣除、設總量、把數量寫入 Dialogue 變數。只想檢查可以用 Lua `ItemCount` |
| `ItemImage(代號);`、`CookingImage(代號);` | 場上展示圖片。各自用 `stop` 淡出或關閉，顯圖不會發道具 |
| `StatPackage(封包ID[, 女主角ID, 報告模式]);` | 依設定一次套用多項變動。核對 StatChangeService 和封包內容。報告模式接受 alert、type、false |
| `HeroineStatChange(sister, mood, cappedadd, 1, 8);` | 這次加值限定上限，可再填結果變數。一般格式 `HeroineStatChange(角色, 屬性, 操作, 數字[, 結果變數]);`。屬性 interest、libido、trust、mood、affinity、excitement、orgasm。操作 add、set、get，weightedadd 僅 excitement |
| `HeroineEmotionDraw(sister, current, small, LastEmotionDraw);` | 讀當前情緒。mock 可在結果變數後指定情緒。表演尺寸 none、small、medium、big。須有 EmotionCardDrawMachine，舊卡池模式見文末 |
| `EmotionResultMessage(sister[, 情緒, 秒數, 等待]);` | 顯示情緒結果。情緒省略時查 LastEmotionDraw，預設 2 秒並等待 |
| `RequestRoll(原型ID[, 角色ID, 加減值, 結果旗標]);` | 先讀 Resources/RequestRoll 原型再擲骰。預設 sister、0、Flag_RequestPass。成功加 Scene 旗標，失敗移除。正常完成送 RequestRollDone |
| `Request(sister, 表演名稱[, 參數…]);` | 排入 Resources/RequestPerformance 指定表演，讀 Flag_RequestPass。整批完成送一次 RequestDone 並處理自動前進。改用自訂結果旗標時須另處理表演讀值 |

**扣款要分欄位**。Lua 的 `ReduceMoney(100)` 由 TryReduceMoney 回傳是否成功。Sequence 的 `ReduceMoney(100);` 透過 AddMoney 套用負數，沒有回傳是否付得起。購物資格要用 [Script 的扣款分支](Script.md)。

**主角數值**。以下命令第一參數是整數，第二參數可填 `alert` 或 `type` 通知，例如 `AddStamina(-10);`、`AddMoney(100, alert);`。Reduce 使用正數扣除量。強制操作與一般操作分開確認，尤其是會影響後續判斷的消耗。

| 資源 | 指令名稱 |
|---|---|
| 金錢、技能點 | AddMoney、ReduceMoney、SetMoney、AddSkillPoints、ReduceSkillPoints、SetSkillPoints |
| 房間髒亂 | AddRoomMess、ReduceRoomMess、SetRoomMess。Lua 的對應名稱含 Level |
| 體力 | AddStamina、ReduceStamina、SetStamina、ForceAddStamina、ForceReduceStamina、AddStaminaMax、SetStaminaMax |
| 次數 | AddShootTimes、ReduceShootTimes、SetShootTimes、ForceAddShootTimes、ForceReduceShootTimes、AddShootTimesMax、SetShootTimesMax |

## 時間、行程和轉場

**時間播放模式**。省略、auto 或 true 會在完成後自動前進，wait 在完成後等點擊，false 使用舊播放路徑，不加共用繼續鈕控制和額外計時。時間播放與同句 Delay 並行。Spine 的 false 意義不同。

| 要求 | 語法 |
|---|---|
| 逐 Mini 演出 | `PlayMini(2, wait);` 跨日停在隔天起點。`PlayAdvanceMinisWithinDay(2, wait);` 當日不足不播 |
| 設定好的短、中、長演出 | `PlayAdvanceShortTime(wait);`、`PlayAdvanceMediumTime();`、`PlayAdvanceLongTime(auto);`，數量取自 TimeConfig |
| 演到下一個起點 | `PlaySlot(1, wait);`、`PlayPhase(1, auto);`、`PlayDay(1, auto);`，數量預設 1，可跨日，不轉場 |
| 直接推進 | `AdvanceMinis(2);`、`AdvanceMinisWithinDay(2);`、`AdvanceShortTime();`、`AdvanceMediumTime();`、`AdvanceLongTime();` |
| 跳格／階段／天 | `AdvanceSlot(1, false);`、`AdvancePhase(false);`、`AdvanceDay(true);`。布林為是否帶轉場，範例使用各自預設 |
| 指定下一次 | `AdvanceToPhase(2);`、`AdvanceToWeekday(Monday);`、`AdvanceToWeekend();` |
| 換場 | `ChangeScene(場景名[, 色彩Phase, 更新地點]);`。-1 跟隨目前時段，-2 直接切換，更新地點預設 true |
| 推時間並換場 | `AdvanceTimeAndChangeScene(場景名, slot, 1, -1, true);`。第二參數 slot、phase 或 day，第三參數是 Slot 數量 |
| 行程 | `Scenario(Update);` 全圖刷新。`Scenario(Heroine, 角色ID, 地點ID, 行為);`、`Scenario(Risk, 代理人ID, 地點ID, 行為ID);` 直接移動 |
| 活動與旗標 | `Scenario(Activate, 角色ID, 活動ID);`、`Scenario(ActivateFlag, 角色ID, 旗標ID);`、`Scenario(Deactivate, 角色ID);`、`Scenario(RefreshHeroines);`。手動成批改旗標用 BeginBatch／EndBatch 配對，啟動與離場放在批次外 |
| 特殊時間 | `BulletTime(Begin);`、AdvanceOneMinute、EndAtNearestMini、EndAtConfiguredTime。`TimeScale(0);` 直接寫 Unity 全域 timeScale，先安排恢復原速度的路徑，避免被縮放時間卡住 |

## 畫面、聲音與 UI

[立繪手冊](Tachie.md) 列出 `TachieControl`、`BodyMode`、`Anim` 的參數與圖層。選單索引、字幕、閱讀等待、倒數與選項欄位見 [DialogueUI](DialogueUI.md)。以下各組需先確認目標元件、名稱與資產綁定。

| 用途 | 語法與注意 |
|---|---|
| 背景／CG | `CGControl(ShowBG, 圖名, 0.5, 1);` 依序為名稱、秒數、Alpha。SwitchBG、ShowCG、SwitchCG 同格式。`CGControl(HideBG, 0.5);`、HideCG 收起。BGMode／CGMode 接模式名、秒數 |
| 焦點／震動 | `CGControl(ZoomIn, 目標物件, 1.5, 1);`、ZoomOut 同格式。`CGControl(Focus, 目標物件, 1);`、`CGControl(ResetZoom, 1);`、`CGControl(ShakeBG, 0.5, 1);`、ShakeCG。`CameraShake(0.5, 0.2);` 指秒數與幅度 |
| 換圖 | `SpriteActorSet(角色ID, 圖名);`、`SpriteFade(管道ID, 圖名, 0.5);`。後者用 CrossfadeSpriteActor，圖名 none 可清空。`SetSpriteByName(UI物件, 圖片路徑);` |
| 顯隱 | `SetActive(Blocker, true);` 是原生命令。`CanvasAlpha(物件, 0);` 只立即改 CanvasGroup.alpha，第三個漸變秒數未實作。透明並不等於停用或停止擋點擊 |
| 遮幕 | `Curtain(Cover, 0.5, 2);`、`Curtain(Reveal, 0.5);` 等完成。`FadeOut(秒數, Phase);`、`FadeIn(秒數);` 負責淡出入。`GrayOverlay(On);`／`GrayOverlay(Off);` 切換壓灰 |
| 閃光／插圖 | `Flash(white, 0.5, 0.2, 0, false);` 依序為顏色、峰值、總秒數、峰值停留、等待。`InsertCG(ActorID, 圖片ID[, 跑條秒數, 模式]);`、`CenterAnim(動畫ID[, 模式]);` 預設 auto，也可 wait、shoot |
| 提示 | `WindowHintShow(ID[, 淡入秒數]);`、`WindowHintHide([淡出秒數]);`。`WarningHintShow(center, medium, fast);` 位置 left／center／right，後兩項為持續與閃爍強度，normal／medium／fast。`WarningHintHide();` |
| 任務 UI | `QuestTrackerUI(ShowAndExpand);`、Hide、Collapse、Refresh。無任務時不強制顯示 |
| 場景音訊 | `PlaySound(Key);`、`PlayMusic(Key, 1, Q);`、`StopMusic(1, false);`。Q 為序列淡化，Stop 的 false 表示不恢復場景曲。`PlayMusicUntilPhase(Key, 1, Q);`、`StopMusicUntilPhase(1);` 改本時段預設。使用前確認既有 Key |

### Spine

`SpinePlay(控制器ID, 軌道, 動畫名[, 策略, 延遲秒數, 模式]);`。軌道用已定義名稱或索引，核對場景中該 ID 的 SkeletonData。`SpinePlay(sister, Eye, Eye_Normal);` 是庫中常見的單軌寫法。要指定第六欄，請把前面的位置填齊，例如 `SpinePlay(sister, Eye, Eye_Normal, Line, 0, wait);`。

| 第四欄 | 如何結束 |
|---|---|
| 0（預設）／1 | 播完清軌／停在末幀 |
| 2／3 或 Loop | 播完等第五欄秒數再清軌／跨句循環，直到切換或停止 |
| Line／LineLoop | 播一次保留至句末／循環至句末。兩者忽略延遲秒數 |

- 第六欄省略、shoot 或 false 只啟動播放。auto 或 true 播完前進，wait 播完停在當句。循環等待第一輪，延遲清軌時間不算在內。參閱 [SpineAnimationController](../../Assets/Scripts/Spine/SpineAni/SpineAnimationController.cs)。
- `SpineStop(控制器ID[, 軌道]);` 省略軌道會停全部。`SpineWait(控制器ID, 軌道);` 訂閱軌道完成事件。確認該動畫仍在播放且會送完成事件，避免先停軌再等。
- `SpineListPlay(控制器ID, 組名[, 模式]);` 預設 shoot。`SpineListPlayBack(控制器ID, 組名);` 插播後回原組，目標勿帶循環尾段或 nextGroupName。`SpineListStop(控制器ID);` 停止。
- `FacialPart(StopRemote, ID);`、ResumeRemote、Remote 分別暫停、恢復、通知。全體版 StopRemoteAll、ResumeRemoteAll、RemoteAll 不填 ID。

## 場景控制與小遊戲

| 指令 | 參數與前提 |
|---|---|
| `FSMEvent(事件名, 物件名, FSM名);` | [PlayMaker 支援套件](../../Assets/Pixel%20Crushers/Dialogue%20System/Third%20Party%20Support/PlayMaker%20Support/Scripts/Sequencer%20Commands/SequencerCommandFSMEvent.cs) 直接依場景物件與 FSM 名稱發事件。與下列透過 ID／group 的派送分開 |
| `FsmManagerEvent(NextAction, TriggerDayLoop, group);` | 324 #23 的交接。依序事件、目標、id 或 group，預設 id。確認 FsmValueManager 已註冊目標 |
| `FsmValue(Set, ID, 目標, 變數名, 值);` | Set、Adjust、Revert。類型 ID 或 Group。Revert 省略值。文字會嘗試轉整數、浮點、布林，核對 FSM 欄位型別 |
| `GroupedState(Set, 組名, 狀態[, 物件名]);` | Check 同格式，呼叫 Controller 判定。`GroupedState(Clear, 組名[, 物件名]);` 清除 |
| `SceneTimer(StartTimer, 行為ID);` | CancelID、EvaluateID 接行為 ID。PauseTimer、CancelTimer、EvaluateTimer 接 Timer 名稱或編號。CancelAllTimers 取消全部。各命令可在末尾指定物件 |
| `SceneTimer(CheckTimer, Timer名, 結果變數);` | CheckID 改傳行為 ID。Check 寫 Dialogue 變數，Evaluate 觸發判斷 UnityEvent |
| `SwitchGroup(組名);`、`ForceRefreshZone();`、`SetDescriptionPanel(open);` | 切互動群組、刷新互動區、開啟敘述面板。關閉用 close |
| `ToolButtonGroupNavigate(ShowGroup, 組名);` | LastGroup、BackGroup、MainGroup、Show、Hide 不帶組名 |
| `PlayerButtonGroup(SetID, 組名);`、`ShootButtonGroup(SetID, 組名);` | 兩者可 RemoveID、Show、Hide、Refresh。後者另可 ShowCountdown、HideCountdown、StartFlashing、StopFlashing |
| `ActionOverlay(行動ID[, 等待, 完成訊息, 結果變數]);` | 同場啟用的 Trigger，預設 true、ActionOverlayDone、LastActionResult。確認該行動有結果再讀取 |
| `ProviderTrigger(行動ID[, 變數名]);` | 預設用行動 ID，寫百分比和加底線後綴 `_Result` 的成功值，同時更新 Provider、Provider_Result |
| `Adventure(Start, 地城ID);` | Draw、DrawByID 加卡片 ID、Dismiss、Challenge、AddMoves 加數量、SpendMove、ResetMoves、GoHome。按場景與當前狀態選用 |
| `WoodenMan(Start, 角色ID);` | Pause、Stop、NotifyAction 同格式。只匹配唯一啟用的對象。Start 接續暫停，Stop 清本輪，兩者不改 Awake。見 [搬移紀錄](../WoodenMan-retirement.txt) |

## 舊例隔離

- [EmotionCardDrawMachine](../../Assets/Scripts/01_PlayerStatus/EmotionCardDraw/EmotionCardDrawMachine.cs) 只保留 Current 和 Mock 用途。Bulk、Random、Fake、Adjacent 依賴舊卡池。HeroineEmotionCardChange 已退役，GiftUIShow 僅警告並結束。
- 主角舊 Stress、LifePower、Sociality、Dependency、BodyDirty 的 Add／Reduce／Set，以及 BadHealthy、BadDependency 仍有類別供警告。不要據此設計新效果。ContinueButtonLock 舊命令已移除，改法見 [對話框](DialogueUI.md)。
- 試算表末段的 `SetEnabled(元件名, true, 物件名);` 是原生元件開關。只改單句速度時優先用 `SlowTypewriter(5);`。`SetProperty`、`CallMethod`、`PlaySpineAnimEZ`、`ClearSpineTrack`、`FeedPublish`、`QTE` 等未在本次專案命令索引內確認，沿用前要另查外掛與執行環境。
- 指令定義只能證實解析入口。目標元件是否啟用、ID 是否唯一、資源是否存在、是否有結束通知，仍需依各場景確認。

## C# 指令對照

以下按來源檔排列，涵蓋 `Assets/Scripts` 中具體的 SequencerCommand 子類，包括程式內部等待和退役警告類別。原生指令另看 [Sequencer.cs](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Sequencer/Sequencer.cs)。查到檔案後以參數解析及真正呼叫的服務為準。

| 對話端名稱 | 實作 |
|---|---|
| ActionOverlay | [SequencerCommandActionOverlay.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandProviderTrigger/SequencerCommandActionOverlay.cs) |
| AddItem | [SequencerCommandAddItem.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandAddItem.cs) |
| Adventure | [SequencerCommandAdventure.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandAdventure/SequencerCommandAdventure.cs) |
| Anim | [SequencerCommandAnim.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandAnim.cs) |
| Bark | [SequencerCommandBark.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandBark.cs) |
| BarkKey | [SequencerCommandBarkKey.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandBarkKey.cs) |
| BodyMode | [SequencerCommandBodyMode.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandBodyMode.cs) |
| BulletTime | [SequencerCommandBulletTime.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandTime/SequencerCommandBulletTime.cs) |
| CameraShake | [SequencerCommandCameraShake.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandCameraShake.cs) |
| CanvasAlpha | [SequencerCommandCanvasAlpha.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandCanvasAlpha.cs) |
| CenterAnim | [SequencerCommandCenterAnim.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandCenterAnim.cs) |
| CGControl | [SequencerCommandCGControl.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandCGControl.cs) |
| ChangeScene | [SequencerCommandChangeScene.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandChangeScene/SequencerCommandChangeScene.cs) |
| ChoiceCountdown | [SequencerCommandChoiceCountdown.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandChoiceCountdown.cs) |
| ClearStoryQueue | [SequencerCommandClearStoryQueue.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandPlayStory/SequencerCommandClearStoryQueue.cs) |
| ContinueButton | [SequencerCommandContinueButtonLock.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandContinueButtonLock.cs) |
| CookingImage | [SequencerCommandCookingImage.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandCookingImage.cs) |
| Curtain | [SequencerCommandCurtain.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandChangeScene/SequencerCommandCurtain.cs) |
| EmotionResultMessage | [SequencerCommandEmotionResultMessage.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandEmotionResultMessage.cs) |
| FacialPart | [SequencerCommandFacialPart.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandFacialPart.cs) |
| FadeOut、FadeIn | [SequencerCommandFadeOutIn.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandChangeScene/SequencerCommandFadeOutIn.cs) |
| Flash | [SequencerCommandFlash.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandFlash.cs) |
| ForceRefreshZone | [SequencerCommandForceRefreshZone.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandInteraction/SequencerCommandForceRefreshZone.cs) |
| FsmManagerEvent | [SequencerCommandFsmManagerEvent.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandFsmValue/SequencerCommandFsmManagerEvent.cs) |
| FsmValue | [SequencerCommandFsmValue.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandFsmValue/SequencerCommandFsmValue.cs) |
| GiftUIShow | [SequencerCommandGiftUIShow.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandGiftUIShow.cs) |
| GrayOverlay | [SequencerCommandGrayOverlay.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandChangeScene/SequencerCommandGrayOverlay.cs) |
| GroupedState | [SequencerCommandGroupedState.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandGroupedState.cs) |
| HeroineEmotionCardChange | [SequencerCommandHeroineEmotionCardChange.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandHeroineEmotionCardChange.cs) |
| HeroineEmotionDraw | [SequencerCommandHeroineEmotionDraw.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandHeroineEmotionDraw.cs) |
| HeroineStatChange | [SequencerCommandHeroineStatChange.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandHeroineStatChange.cs) |
| InsertCG | [SequencerCommandInsertCG.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandInsertCG.cs) |
| Item | [SequencerCommandItem.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandItem.cs) |
| ItemImage | [SequencerCommandItemImage.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandItemImage.cs) |
| NhkAutoDialogueWait | [SequencerCommandNhkAutoDialogueWait.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandNhkAutoDialogueWait.cs) |
| NhkDefaultDialogueWait | [SequencerCommandNhkDefaultDialogueWait.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandNhkDefaultDialogueWait.cs) |
| PlayerButtonGroup | [SequencerCommandPlayerButtonGroup.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandPlayerButtonGroup.cs) |
| PlayMusic | [SequencerCommandPlayMusic.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandMusic/SequencerCommandPlayMusic.cs) |
| PlayMusicUntilPhase | [SequencerCommandPlayMusicUntilPhase.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandMusic/SequencerCommandPlayMusicUntilPhase.cs) |
| PlaySound | [SequencerCommandPlaySound.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandMusic/SequencerCommandPlaySound.cs) |
| PlayStory | [SequencerCommandPlayStory.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandPlayStory/SequencerCommandPlayStory.cs) |
| ProgressFlag | [SequencerCommandProgressFlag.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandProgressFlag.cs) |
| AddMoney、ReduceMoney、SetMoney、AddSkillPoints、ReduceSkillPoints、SetSkillPoints、AddStress、ReduceStress、SetStress、AddLifePower、ReduceLifePower、SetLifePower、AddSociality、ReduceSociality、SetSociality、AddDependency、ReduceDependency、SetDependency、AddRoomMess、ReduceRoomMess、SetRoomMess、AddBodyDirty、ReduceBodyDirty、SetBodyDirty、AddStamina、ReduceStamina、SetStamina、ForceAddStamina、ForceReduceStamina、AddStaminaMax、SetStaminaMax、AddShootTimes、ReduceShootTimes、SetShootTimes、ForceAddShootTimes、ForceReduceShootTimes、AddShootTimesMax、SetShootTimesMax、BadHealthy、BadDependency | [SequencerCommandProtagonistStatus.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandPlayer/SequencerCommandProtagonistStatus.cs) |
| ProviderTrigger | [SequencerCommandProviderTrigger.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandProviderTrigger/SequencerCommandProviderTrigger.cs) |
| QuestTrackerUI | [SequencerCommandQuestTrackerUI.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandQuestTrackerUI.cs) |
| Request | [SequencerCommandRequest.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandRequest.cs) |
| RequestRoll | [SequencerCommandRequestRoll.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandHeroine/SequencerCommandRequestRoll.cs) |
| AutoSave | [SequencerCommandSave.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSave/SequencerCommandSave.cs) |
| Scenario | [SequencerCommandScenario.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandScenario.cs) |
| SceneTimer | [SequencerCommandSceneTimer.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSceneTimer.cs) |
| SetActorAutoDialogue | [SequencerCommandSetActorAutoDialogue.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSetActorAutoDialogue.cs) |
| SetAutoDialogue | [SequencerCommandSetAutoDialogue.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSetAutoDialogue.cs) |
| SetBranch | [SequencerCommandSetBranch.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSetBranch.cs) |
| SetDefaultWait | [SequencerCommandSetDefaultWait.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSetDefaultWait.cs) |
| SetDescriptionPanel | [SequencerCommandSetDescriptionPanel.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandInteraction/SequencerCommandSetDescriptionPanel.cs) |
| SetSpriteByName | [SequencerCommandSetSpriteByName.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSetSpriteByName.cs) |
| ShootButtonGroup | [SequencerCommandShootButtonGroup.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandShootButtonGroup.cs) |
| SlowTypewriter | [SequencerCommandSlowTypewriter.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSlowTypewriter.cs) |
| SpineListPlay | [SequencerCommandSpineListPlay.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineListPlay.cs) |
| SpineListPlayBack | [SequencerCommandSpineListPlayBack.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineListPlayBack.cs) |
| SpineListStop | [SequencerCommandSpineListStop.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineListStop.cs) |
| SpinePlay | [SequencerCommandSpinePlay.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpinePlay.cs) |
| SpineStop | [SequencerCommandSpineStop.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineStop.cs) |
| SpineWait | [SequencerCommandSpineWait.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpine/SequencerCommandSpineWait.cs) |
| SpriteActorSet | [SequencerCommandSpriteActorSet.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpriteActorSet.cs) |
| SpriteFade | [SequencerCommandSpriteFade.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandSpriteFade.cs) |
| StatPackage | [SequencerCommandStatPackage.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandStatPackage/SequencerCommandStatPackage.cs) |
| PlayMini、PlayAdvanceMinisWithinDay、PlayAdvanceShortTime、PlayAdvanceMediumTime、PlayAdvanceLongTime、PlaySlot、PlayPhase、PlayDay、AdvanceMinis、AdvanceMinisWithinDay、AdvanceShortTime、AdvanceMediumTime、AdvanceLongTime、AdvanceSlot、AdvancePhase、AdvanceDay、AdvanceTimeAndChangeScene、AdvanceToPhase、AdvanceToWeekday、AdvanceToWeekend | [SequencerCommandsTime.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandTime/SequencerCommandsTime.cs) |
| StopMusic | [SequencerCommandStopMusic.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandMusic/SequencerCommandStopMusic.cs) |
| StopMusicUntilPhase | [SequencerCommandStopMusicUntilPhase.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandMusic/SequencerCommandStopMusicUntilPhase.cs) |
| StoryAlert | [SequencerCommandStoryAlert.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandPlayStory/SequencerCommandStoryAlert.cs) |
| SubtitlePanel | [SequencerCommandSubtitlePanel.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandUI/SequencerCommandSubtitlePanel.cs) |
| SwitchGroup | [SequencerCommandSwitchGroup.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandInteraction/SequencerCommandSwitchGroup.cs) |
| TachieControl | [SequencerCommandTachieControl.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandTachieControl.cs) |
| TimeScale | [SequencerCommandTimeScale.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandTimeScale.cs) |
| ToolButtonGroupNavigate | [SequencerCommandToolButtonGroupNavigate.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandToolButtonGroupNavigate.cs) |
| WarningHintHide | [SequencerCommandWarningHintHide.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWarningHint/SequencerCommandWarningHintHide.cs) |
| WarningHintShow | [SequencerCommandWarningHintShow.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWarningHint/SequencerCommandWarningHintShow.cs) |
| WeightedRandom | [SequencerCommandWeightedRandom.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWeightedRandom.cs) |
| WindowHintHide | [SequencerCommandWindowHintHide.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWarningHint/SequencerCommandWindowHintHide.cs) |
| WindowHintShow | [SequencerCommandWindowHintShow.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWarningHint/SequencerCommandWindowHintShow.cs) |
| WoodenMan | [SequencerCommandWoodenMan.cs](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandWoodenMan.cs) |
