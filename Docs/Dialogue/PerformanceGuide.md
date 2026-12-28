# NHK 對話演出手冊

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

**先找這句改變了什麼。** 在抽查的日常與聊天段落裡，美柚說話時幾乎每句都有立繪指令。哥哥接話時則多半留白，讓玩家繼續看美柚的反應。要沿用這個習慣，先看目前畫面，再決定改一個部位、換整組表情，或保留原樣。

| 想做的事 | 直接查 |
|---|---|
| 寫進入資格、可領獎條件、第一次與重訪 | [Conditions 和查詢函式](Conditions.md) |
| 寫旗標、扣款、時間、任務與狀態變更 | [Script 和生命週期表](Script.md) |
| 排演出、抽分支、叫下一段、通知 FSM | [Sequence 和 C# 對照](Sequence.md) |
| 配美柚的臉、姿勢、服裝、進退場 | [25 組表情與局部素材](Tachie.md) |
| 找面板編號、按鈕、倒數、等待、動態文字 | [對話框和台詞](DialogueUI.md) |

下文的 `298 #30` 代表 Conversation ID 298、Dialogue Entry ID 30。依 [主資料庫](../../Assets/Dialogue%20Data/My%20Dialogue%20Database.asset) 的 outgoingLinks 讀取，不依節點編號或畫布位置排序。**實例**描述目前資料，**建議**提供新段落可用的選擇。靜態路徑沒有代替實際播放。

## 一段對話怎麼配

### 1．先確定入口與上句留下的畫面

[坐姿互動 Prefab](../../Assets/Prefabs/Hub/HubActor%28Sister_Sitting%29.prefab) 的 ProgressSequenceRouter 有貼紙介紹、假日選單等分支，預設事件透過 StoryBridge.PlayConversation 進入 `HeroineMenu/Menu`（285）。同一物件不一定每次都進 285。

285 #158 先檢查強制事件。進到一般問候 #13 後，連線依優先度取第一組有回應的候選。下表由高到低，描述這段的做法，不能拿去當其他對話的通用門檻。

| 連線優先度 | 目的節點與條件 | 台詞及畫面重點 |
|---|---|---|
| 4 | #118，Mood < 2 | 「……？」用 Half、Angry1 眉和 Close2，Body 仍為 Normal |
| 3 | #129，IsInPout | 「……哼。」用 Angry2 表情和姿勢，#130 接旁白。這格資料的 Actor 是 Brother，演出目標仍是 Sister |
| 2 | #117，2 ≤ Mood < 4 | 「……嗯？」用 Normal2 再換 Normal1 眉 |
| 2 | #12，4 ≤ Mood < 7 | 「嗯？」用 Normal1 |
| 2 | #115，7 ≤ Mood < 9 | 「哥哥怎麼啦？」用 Happy1 再改 Smile3 |
| 2 | #116，Mood ≥ 9 | 「哥哥~~」用 Happy3 加 Relaxed。與 #115 一起經 #119 收回 Happy1、Anim(Stop)，再進 #1 |

**建議**。先讓同一種問候在用字、嘴型、眼神上有層次，最強的反應再加動態。說話者與畫面目標要分開看。如果分支匯合後選單應呈現一致狀態，就像 #119 那樣安排收束。確認優先度時看 link.priority，[判定程式](../../Assets/Plugins/Pixel%20Crushers/Dialogue%20System/Scripts/MVC/Model/Logic/Model/ConversationModel.cs) 逐級檢查。

### 2．用留白準備下一拍

**實例**。285 #3「講講話」→ #128 → #9「特別的話題」→ #125「同居生活」。#125 查 `Flag("Flag_ChatTopice_Parents")`，#126 檢查體力、移除該旗標並排入 `HeroineMenu/Dialogue/SpecialTopics/SettlingInWell`（298）。不足可走 #46 回選單。保留現有 ID 的拼字。旗標是在轉入子對話前移除，#126 的體力條件本身沒有扣款。

| 298 節點 | 台詞節點的作用 | Sequence 怎麼安排 |
|---|---|---|
| #17 → #18 → #1 | 哥哥先問住得習不習慣，美柚回「嗯？還不錯啊！怎麼這麼問？」 | 開 DefaultWait。哥哥句留白，回應用 Happy1 再覆寫 Small3 |
| #21 → #23 | 「小也有小的好處嘛。」 | 在哥哥接話後只換 Close_Sad，身體不動 |
| #28 | 「現在要找哥哥就方便多了～」 | Worry1 姿勢、Smile3、Normal 眼。姿勢可搭配笑臉 |
| #30 | 「只要像這樣……」 | **Sequence 空白**，保留前一句畫面與既有等待 |
| #31 | 「哥哥——！」 | 換 Small4、Close_Sad、Angry1 姿勢，把大動作留在喊人的這句 |
| #29 → #35 | 「就能把你叫過來了！很方便！」接玩家吐槽 | Close_Happy、Smile3、Angry3 眉，準備 Player 0 號選單 |
| #36 → #37 → #38 | 「接下來要教哥哥握手囉。」→ 哥哥抗議 →「……嘿嘿」 | 先只換 Half，哥哥句不動，最後換 Happy3 和 Worry2 |
| #15 → #34 | 清場、結算、結束 | Clear 與加信賴、心情在 #15，#34 關 DefaultWait |

**建議**。如果上一句的笑意還合適，下一句只改眼睛便能換語氣。新段落想重現這種節奏，可以用下面三格。這是示範，沒有寫回資料庫。

| 台詞 | Sequence | 用意 |
|---|---|---|
| 「我有個好消息喔。」 | `TachieControl(Expression, Sister, Happy1);` | 假設已在場、姿勢合適，先建立笑意 |
| 「你猜猜看……」 | 留空 | 暫時不揭曉，沿用上句 |
| 「答錯了～」 | `TachieControl(Eye, Sister, Half); TachieControl(Mouth, Sister, Smile3);` | 縮小眼神、加深笑意，維持同一個姿勢 |

### 3．把分支、演出與結算拆開看

**實例 A**。285 #53 → #135 → #120 排入 `HeroineMenu/Dialogue/NoTopic`（301）。#46 開啟等待並 `WeightedRandom(23, 77);`。抽到數字不代表一定看到該分支，還有較高優先度的心情判斷。

- #77 優先度 3。Mood < 4 或鬧彆扭時，走 #81 → #58 或 #98 → #59 → #61。#61 播短時間並扣體力，接 #47。
- #80 優先度 2。經這個空白中繼格才在 #78／#79 讀 BranchPick。各自再用 RandomizeNextEntry 選台詞，之後匯入 #92。#92 的 Script 加信賴，Sequence 處理時間和體力。
- #86 和 #102 都檢查 BranchPick 等於 1，兩格都設為 Passthrough。成立時看到額外好氣氛演出並加技能點，否則略過兩格繼續走 #47。#47 收立繪、改 Blush、還原 0 號選單，#52 關閉等待並 Continue。

**建議**。可選的獎勵提示漏設 Passthrough 可能讓失敗路徑停在清場前。真正要擋住後續的資格條件才用 Block。若 #86 跳過，該格的 Anim(Stop) 也不執行，需逐路檢查是否有前面啟動的動畫需要收尾。

**實例 B**。285 #86 判斷有未領獎勵，#145 排入 `Sticker/Get`（318）。以垃圾任務為例，#98 查 QuestCanClaim，#99 笑著播 Relaxed，#104 哥哥接話時維持畫面，#105 換姿勢並 Anim(Stop)。#109 由 Script 領獎、Sequence 播短時間並等點擊，再經 #103 到 #125。#125 只有達到提醒條件才顯示，未達會穿過，最後 #126 隱藏立繪並寫入每日旗標。

**實例 C**。285 #79 → #152 排入 `Sticker/AskRewards`（319）。#2 在獎勵階段為 0 時分到 #4、#16。#4 用 SimStatus 辨識第一次提問，#16 是再問一次的台詞。若只要換說法，可以先考慮此做法。跨多段共享的解鎖仍用明確進度資料。

### 4．辨別是哪一種演出系統

| 入口與案例 | 既有安排 | 可沿用的習慣 |
|---|---|---|
| [Room](../../Assets/MyScenes/Hub/Room.unity) 的 324 平日早晨 | #25 開等待，#18 顯示與問候，#20 清場，#24 在「…………」播 PlaySlot，哥哥 #21、#22 留白，#23 關等待並通知 TriggerDayLoop | 把時間流逝放在停頓或旁白。保留 FSM 交接點 |
| 325 假日早晨 | #30 之後兩條路。#18 → #29 用 Shy1、閉眼到打呵欠，#27 → #28 用 Angry1 姿勢搭 Happy3。兩路回 #23 | 同一句早安可以有不同精神狀態。資料的 RandomizeNextEntry 在 #25，#25 只連到 #30，不能從這點認定 #30 的兩路會隨機出現，需實測 |
| 294 基本早晨 | #17 → 週日 #25 發補助再接 #26，其他日可直接 #26。#28 回 FSM | 判斷和發放放在對應節點，避免每個出口各發一次 |
| 328 打掃 | #59 清立繪、藏字幕、鎖繼續、開 Blocker。#52、54、55、56、57、58 分段播時間與改髒亂，#58 收阻擋並解鎖 | 無台詞的格子也可能有重要效果。補演出前先查鎖、數值與返回路徑 |
| [LullToSleep](../../Assets/MyScenes/MiniGame/LullToSleep.unity) 的 307 #59 → 310 #4、#5 → 308 | 308 #1 切 4 號選單，#2 的童年話題依睡眠狀態分流。清醒路徑 #4 → #5 → #6 用 Spine 分軌改眉眼嘴，#7 收嘴並藏 Actor 框，#8 才改 Awake。取消 #57 → #58 返回 310 | 這類場景先查控制器、軌道和 GroupedState，別直接套用一般立繪組合 |

## 樣本與範圍

本次分析快照（`System/Menu` 有 #0 至 #3 時）共 252 個 Conversation、5,230 個節點，含測試與舊資料。去除首尾空白後，Dialogue Text 有字 3,247 格、Sequence 有內容 3,701 格、Conditions 829 格、Script 258 格，可互相重疊。統計採主欄，不合併各語系或 Response Menu Sequence。後續增修以當前資料庫為準。

下表前八段有 Hub／Room 入口或上述對話接力，作為主要樣本。從各段 #0 沿同段連線走訪，每個 ID 只計一次，含轉接格，不判斷玩家當前狀態。末兩段只作不同場景的對照。指令欄計含該命令的節點，包含無字格。未計入孤立節點、測試資料夾與只靠名稱猜測的舊稿。

| ID | Conversation | 可連到 | 有字 | 有字且 Sequence 空白 | TachieControl | Anim | SpinePlay |
|---|---|---:|---:|---:|---:|---:|---:|
| 285 | HeroineMenu/Menu | 128 | 89 | 46 | 44 | 2 | 0 |
| 298 | HeroineMenu/Dialogue/SpecialTopics/SettlingInWell | 16 | 12 | 5 | 8 | 0 | 0 |
| 301 | HeroineMenu/Dialogue/NoTopic | 30 | 20 | 7 | 13 | 3 | 0 |
| 318 | Sticker/Get | 44 | 40 | 12 | 28 | 12 | 0 |
| 319 | Sticker/AskRewards | 18 | 13 | 5 | 9 | 0 | 0 |
| 324 | DayLoop/Morning/WeekDay | 8 | 5 | 2 | 2 | 0 | 0 |
| 325 | DayLoop/Morning/Holiday | 9 | 6 | 2 | 4 | 0 | 0 |
| 294 | DayLoop/Morning/BasicTalk | 6 | 3 | 3 | 0 | 0 | 0 |
| 308 | LullToSleep/Chat | 59 | 46 | 6 | 0 | 0 | 38 |
| 328 | DayLoop/Clean/Sweep | 12 | 2 | 0 | 4 | 1 | 0 |

主要樣本合計 259 格，其中 188 格有字。按資料庫 Actor 分組，Player 含選項。這是靜態節點比例，不能換算成玩家看到的機率。

| Actor | 有字 | Sequence 空白 | 有 TachieControl | 有 Anim |
|---|---:|---:|---:|---:|
| Sister | 84 | 1 | 83 | 13 |
| Brother | 51 | 44 | 7 | 2 |
| Player | 37 | 31 | 0 | 0 |
| Empty | 16 | 6 | 4 | 1 |

**讀法**。Sister 的 84 格中，唯一整格留白是 298 #30。Brother 的 51 格中有 44 格留白，另外 7 格也能對美柚做反應演出。這比「每句換預設表情」更接近目前的節奏。樣本包含選單和任務，不能當作每條新劇情的配額。

## 舊例與待核對項目

| 來源 | 目前看到的差異 | 新稿處理 |
|---|---|---|
| [表情 Q2／Q3](https://docs.google.com/spreadsheets/d/1e4ZeqmPLUii33fs1Fi2G1Giv93vcMeeKGFKQkge6WZ8/edit#gid=347600922&range=Q2:Q3) | 標頭 ThinkAngry1，語法卻套 ThinkShy1 | 兩者都存在，依想要的表情選。生氣思考用 `TachieControl(Expression, Sister, ThinkAngry1);` |
| [動作](https://docs.google.com/spreadsheets/d/1e4ZeqmPLUii33fs1Fi2G1Giv93vcMeeKGFKQkge6WZ8/edit#gid=2017421834) | Shy2 未在 Sister 的四組姿勢名中看到 | 核對當前 Mode 和有效清單，見 [立繪](Tachie.md) |
| [Condition&Script F11、H11](https://docs.google.com/spreadsheets/d/1e4ZeqmPLUii33fs1Fi2G1Giv93vcMeeKGFKQkge6WZ8/edit#gid=506899237&range=F11:H12) | F11 有 `alue` 和 HTML 跳脫，H11 的 Slot 重複 | `Value("Key") <= 10`。若要階段換掉用 UntilNextPhase。另有 SetFrustrationMax 舊例，現行註冊只找到 GetFrustrationMax |
| [dialogue語法](https://docs.google.com/spreadsheets/d/1e4ZeqmPLUii33fs1Fi2G1Giv93vcMeeKGFKQkge6WZ8/edit#gid=2079006907) | 有舊卡池、送禮、鬼怪等例子 | 對照 [指令現況](Sequence.md)。不要從殘留節點推回現行規格 |
| [對話框](https://docs.google.com/spreadsheets/d/1e4ZeqmPLUii33fs1Fi2G1Giv93vcMeeKGFKQkge6WZ8/edit#gid=1538821294) | 0 到 6 對應選項面板 | 字幕索引另查。新例按專案 Prefab 順序列在 [對話框](DialogueUI.md) |
| 資料庫全庫搜尋 | 15 格仍含 ContinueButtonLock，14 格含 HeroineEmotionCardChange。167 #106 的 Conditions 內出現 TachieControl | 這些是字串命中，未證明目前入口可達。若要沿用，先查路徑，再將表演和資格分開 |

## 下次協作時怎麼用

1. 指定完整 Conversation Title 和起訖 ID。先記錄入口、Actor、前一格的可見圖層、等待模式和分支去向。對照相同場景的最近範例。
2. 逐格列出「ID、台詞摘要、保留或新增、Conditions、Script、Sequence、理由」。分清楚刻意留白、資料不足與已填寫。既有等待、訊息、數值、旗標、FSM 事件和跳轉先保留，改動要明示。
3. 檢查各分支的第一句、匯合格與取消出口。只為台詞語氣補演出時，不從語氣推算加減值、任務獎勵或旗標生命週期。資料不足就標記要查的場景物件或企劃決定。
4. 實際修改對話時，在 Editor 從正常入口測普通閱讀、快速點擊、自動播放、選項返回、條件邊界與跨日重入。預期只結算一次，立繪無殘留，面板與繼續鈕可用，下一段或 FSM 收到一次交接。
5. 日後新增命令時，按類別名、參數解析、服務與場景引用核對 Sequence。Lua 按註冊名稱、回傳型別和副作用更新對應索引。演出慣例有新例證時附 Title 和 ID，保留反例與適用範圍。
