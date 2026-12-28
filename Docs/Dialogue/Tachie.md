# 立繪｜先選姿勢，再決定哪些五官要動

[演出手冊](PerformanceGuide.md) · [Conditions](Conditions.md) · [Script](Script.md) · [Sequence](Sequence.md) · [立繪](Tachie.md) · [對話框](DialogueUI.md)

這頁的素材以 [Sister Variant](../../Assets/Prefabs/Tachie/TachieActorPrefab%28Sister%29%20Variant.prefab) 和它綁定的 [表情設定](../../Assets/Resources/Tachie/Tachie%20Expression%20Config_Sister.asset) 為準。GlobalStatusUI 有引用此 Variant。其他角色或場景用的 Spine 控制器需要另查，不能直接換 ID 套用全部名稱。

## 從一個完整表情開始

285 #115「哥哥怎麼啦？」在 Happy1 上換嘴，再顯示立繪。以下是該格整理過空白的 Sequence。

```text
TachieControl(Body, Sister, Normal);
TachieControl(Expression, Sister, Happy1);
TachieControl(Mouth, Sister, Smile3);
TachieControl(Show, Sister);
```

沿用上一句的表情，只讓眼神轉冷，可以只填 `TachieControl(Eye, Sister, Half);`，如 298 #36。分支匯合或重新進場時，先看每條來路的圖層狀態。若不確定表情，先指定預設再覆寫。若只要去掉臉紅，明寫 `TachieControl(Blush, Sister, None);`。

## 25 組表情預設

`TachieControl(Expression, Sister, ThinkAngry1);` 也接受動作名 `Expr`。[ApplyExpression](../../Assets/Scripts/15_Tachie/TachieActor.cs) 略過空欄，表中「沿用」會保留前一張圖。`None` 會隱藏該層。**Happy1 不會自行清除剛才的臉紅，卻會清掉 Above 的眼鏡。** 若眼鏡要保留，在 Expression 之後補 `TachieControl(Above, Sister, Glasses);`。

| 預設 | Eye | Mouth | Brow | Blush | Other | Above |
|---|---|---|---|---|---|---|
| Sad1 | Normal | Small2 | Sad3 | 沿用 | None | None |
| Sad2 | Half | Open2 | Angry1 | 沿用 | SweatL1 | None |
| Sad3 | Ajar | Close6 | Sad4 | 沿用 | None | None |
| Angry1 | Half | Small3 | Angry3 | 沿用 | None | None |
| Angry2 | Normal | Open3 | Angry1 | 沿用 | None | None |
| Angry3 | Close_Sad | Angry2 | Angry4 | 沿用 | None | None |
| Angry4 | Surprise | Angry2 | Angry4 | 沿用 | Glommy | None |
| Angry5 | Ajar | Loathe1 | Angry2 | 沿用 | None | None |
| ThinkShy1 | Close_Sad | Close1 | Sad4 | BlushL1 | SweatL1 | None |
| ThinkShy2 | Ajar_Lookaway | Close3 | Sad1 | BlushL2 | SweatL1 | None |
| ThinkAngry1 | Half | Close1 | Angry1 | BlushL1 | SweatL1 | None |
| ThinkAngry2 | Half_Lookaway | Close2 | Angry4 | BlushL1 | SweatL1 | None |
| Happy1 | Normal | Smile2 | Normal1 | 沿用 | None | None |
| Happy2 | Half | Smile3 | Normal2 | 沿用 | None | None |
| Happy3 | Close_Happy | Smile3 | Normal1 | 沿用 | None | None |
| Normal1 | Normal | Small1 | Normal1 | 沿用 | None | None |
| Normal2 | Normal | Close2 | Normal2 | 沿用 | None | None |
| ThinkNormal1 | Normal | Close2 | Normal1 | 沿用 | SweatL1 | None |
| ThinkNormal2 | Ajar_Lookaway | Close1 | Angry1 | 沿用 | SweatL1 | None |
| ThinkWorry1 | Normal | Small1 | Sad4 | 沿用 | SweatL1 | None |
| ThinkWorry2 | Half | Close3 | Sad1 | 沿用 | SweatL1 | None |
| WrySmile | Half | Smile3 | Sad4 | 沿用 | None | None |
| Shine1 | Shine | Small3 | Normal1 | 沿用 | None | None |
| Shine2 | Shine | Small4 | Angry3 | 沿用 | None | None |
| Troubled1 | Close_Troubled | Open2 | Sad4 | 沿用 | None | None |

**選用建議**。日常起句可從 Normal1 開始，收口聽對方說話可試 Normal2。Happy1 睜眼、Happy2 半瞇、Happy3 閉眼笑，適合讓同樣的笑意有變化。ThinkShy2 會移開目光，ThinkAngry1 保持半瞇並皺眉，ThinkWorry1 和 WrySmile 分別適合擔心與勉強帶笑。這些是選角度的參考，沒有綁定任何心情數值。實際選例見 [演出手冊](PerformanceGuide.md)。

## 局部調整

[指令解析](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandTachieControl.cs) 使用 `TachieControl(部位, 角色或群組, 素材名);`。預設名比對不分大小寫，單層素材依名稱精確匹配，保留大小寫和底線。下列是 Sister Variant 中列出的名稱。範圍如 `Close1…6` 代表 Close1 到 Close6。

| 部位 | 名稱 |
|---|---|
| Eye | Normal、Normal_Lookaway、Half、Half_Lookaway、Ajar、Ajar_Lookaway、Close、Close_Happy、Close_Sad、Close_Troubled、Shy、Shy_Lookaway、Surprise、Dizzy、Shine、Dummy、HeartbBreak1 |
| Mouth | Close1…6、Smile1…4、Angry1…3、Open1…4、Small1…4、Loathe1、Sign |
| Brow | Normal1…2、Angry1…4、Sad1…4、Question1 |
| Blush | BlushL1、BlushL2、BlushL3 |
| Other | Glommy、SweatL1、SweatL2 |
| Above | Glasses |

`Face` 按 **眼、嘴、眉、臉紅、其他、上層** 的順序讀取。省略的欄位保留，`None` 明確隱藏。想只動兩個部位時，個別指令較好檢查。以下示例會同時清除後三層。

```text
TachieControl(Face, Sister, Half, Close1, Angry1, None, None, None);
```

## 服裝與姿勢

[BodyMode](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandBodyMode.cs) 用 `BodyMode(Sister, Weekend);` 或 `BodyMode(All, Weekend);`。舊寫法 `TachieControl(Mode, Sister, Weekend);`、`TachieControl(ModeAll, Weekend);` 仍轉至服裝命令。`TachieControl(Body, Sister, Worry1);` 則只在目前服裝中找姿勢。切換服裝會重查原姿勢，找不到會退到首張。明寫 `Body, Sister, None` 隱藏身體層。

| 服裝 | Variant 內可優先使用的姿勢 |
|---|---|
| Uniform、Weekend、Cami | Normal、Worry1、Worry2、Worry3、Angry1、Angry2、Angry3、Shy1、Happy1 |
| UniformHair | 前七項到 Angry3。序列化長度是 7，另有索引 7、8 的覆寫痕跡。Shy1、Happy1 需在 Editor 檢查有效清單與實際圖片 |

試算表「動作」有 `Shy2` 範例，這份 Variant 的四組名稱未列 Shy2。`Body, Sister, Uniform` 也不是切制服的正確用法。姿勢名稱不限定情緒，325 #27 的開朗早安就用了 Angry1 配 Happy3。

## 進退場與鏡頭內位置

| 目的 | Sequence | 注意 |
|---|---|---|
| 顯示／隱藏 | `TachieControl(Show, Sister, 0.5);`、`TachieControl(Hide, Sister, 0.5);` | 也可用 `TachieControl(Visible, Sister, true, 0.5);` |
| 移動 | `TachieControl(Move, Sister, -200, 0.3);` | X 可換成已配置的位置預設。固定位置用 Left、Center、Right，例如 `TachieControl(Center, Sister, 0.3);` |
| 定位後淡入 | `TachieControl(MoveShow, Sister, -200, 0.5);` | 先瞬移，再淡入 |
| 縮放 | `TachieControl(Small, Sister, 0.25);`、`TachieControl(Normal, Sister, 0.25);` | 自訂正倍率用 `TachieControl(Scale, Sister, 0.88, 0.25);`。Normal 動作還原縮放，Body 的 Normal 換姿勢 |
| 驚跳 | `TachieControl(Shock, Sister, 0.4, 22, 10);` | 依序是秒數、強度、晃動次數。別名 Shake |
| 全體退場 | `TachieControl(Clear, 0.5);` | 淡出時移回 X=0，停止晃動並還原縮放 |
| 淡完才歸位 | `TachieControl(HideClear, Sister, 0.5, 0.1);` | 最後為緩衝秒數。全體用 `TachieControl(HideClear, 0.5, 0.1);`。別名 HideAndClear |

[控制器](../../Assets/Scripts/15_Tachie/TachieController.cs) 會在重新 Show 時取消尚未完成的歸位。Clear 與 HideClear 都沒有逐層重設表情。這些指令送出要求後結束，不會因填了秒數就自動擋住下一句。需要完整看完淡出時，設計相應的等待與可跳過行為。

## 表情動畫

[Anim](../../Assets/Scripts/MyDialogueSystem/Sequencer/SequencerCommandAnim.cs) 送出 [EmotionAnimatorTrigger](../../Assets/Scripts/Enum/EmotionAnimatorTrigger.cs)，預設控制器 Main。可用 Angry、Shy、Worried、Maternal、Relaxed、Disappointed、Think、Stop。`Anim(Relaxed);` 適合轉到輕鬆反應，`Anim(Stop);` 用於收尾或轉折。`Anim(Think, MiniGame);` 需場上有對應控制器。這是即時觸發，不能用來等動畫結束。
