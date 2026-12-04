using UnityEngine;
using System.Collections;
using System.Linq;

/// <summary>
/// 在 SceneReady 管線中，對指定的 Playmaker FSM 發送一個事件（類似 FsmTrigger 的 Task 版）。
///
/// 【運作方式】
/// Coordinator 執行到此任務時，對 targetObject 上名稱符合 fsmName 的 FSM
/// 發送 eventName（預設 "TRIGGER"）；預設發完即完成。
/// 開啟等待時，收到完成訊號或逾時後才讓 Coordinator 執行下一項任務。
///
/// 【Playmaker 端設定】
/// - 目標 FSM 保持啟用，起始 State 閒置等待，並掛上 eventName 的全域轉換（Global Transition）。
/// - 需要等待時，在準備完成的位置使用 CompleteSceneReadyTask Action 通知本元件。
/// </summary>
public class Task_RunPlaymakerFSM : SceneReadyTaskBase
{
    [Header("目標 FSM")]
    [UnityEngine.Tooltip("目標 FSM 所在的 GameObject")]
    [SerializeField] private GameObject targetObject;

    [UnityEngine.Tooltip("目標 FSM 的名稱(在 PlayMaker 編輯器 FSM 頁籤最上面可以看到)")]
    [SerializeField] private string fsmName = "FSM";

    [Header("事件")]
    [UnityEngine.Tooltip("要發送給 FSM 的事件名稱")]
    [SerializeField] private string eventName = "TRIGGER";

    [Header("等待完成")]
    [UnityEngine.Tooltip("開啟後，停在此任務等待 CompleteSceneReadyTask Action 的完成通知；關閉則發送事件後立即完成。")]
    [SerializeField] private bool waitForCompletion = false;

    [UnityEngine.Tooltip("等待完成訊號的最長秒數，不受 Time.timeScale 影響。逾時後警告並繼續下一項任務，不會直接揭幕。無效值使用 10 秒。")]
    [Min(0.1f)]
    [SerializeField] private float completionTimeout = DefaultCompletionTimeout;

    private const float DefaultCompletionTimeout = 10f;
    private bool isExecuting;
    private bool waitingForCompletion;
    private bool completionReceived;

    /// <summary>由完成 Action 回報；未等待時或重複通知不會影響下一次執行。</summary>
    public void NotifyCompleted()
    {
        if (waitingForCompletion) completionReceived = true;
    }

    public override IEnumerator ExecuteTask(string entryID)
    {
        if (isExecuting)
        {
            Debug.LogWarning($"[Task_RunPlaymakerFSM] {gameObject.name}: 任務仍在執行，忽略重複觸發。", this);
            yield break;
        }

        if (targetObject == null)
        {
            Debug.LogWarning($"[Task_RunPlaymakerFSM] {gameObject.name}: targetObject 未設定！");
            yield break;
        }

        var fsm = targetObject.GetComponents<PlayMakerFSM>()
                              .FirstOrDefault(f => f.FsmName == fsmName);
        if (fsm == null)
        {
            Debug.LogWarning($"[Task_RunPlaymakerFSM] 在 {targetObject.name} 上找不到名稱為 '{fsmName}' 的 FSM！");
            yield break;
        }

        if (string.IsNullOrEmpty(eventName))
        {
            Debug.LogWarning($"[Task_RunPlaymakerFSM] {gameObject.name}: eventName 為空，未發送。");
            yield break;
        }

        isExecuting = true;
        completionReceived = false;
        // 必須先開始接收通知，避免 SendEvent 同步執行到完成 Action 時漏接。
        waitingForCompletion = waitForCompletion;
        try
        {
            float timeout = completionTimeout;
            if (waitingForCompletion && (timeout <= 0f || float.IsNaN(timeout) || float.IsInfinity(timeout)))
            {
                timeout = DefaultCompletionTimeout;
                Debug.LogWarning($"[Task_RunPlaymakerFSM] {gameObject.name}: 等待秒數無效，改用 {timeout} 秒。", this);
            }

            double startedAt = Time.realtimeSinceStartupAsDouble;
            string targetLabel = $"{targetObject.name}/{fsm.FsmName}";
            Debug.Log($"[Task_RunPlaymakerFSM] 對 {targetLabel} 發送事件「{eventName}」");
            fsm.SendEvent(eventName);

            while (waitingForCompletion && !completionReceived)
            {
                if (Time.realtimeSinceStartupAsDouble - startedAt >= timeout)
                {
                    Debug.LogWarning($"[Task_RunPlaymakerFSM] {gameObject.name}: 等待 {targetLabel} 的事件「{eventName}」完成逾時（{timeout} 秒），繼續後續場景準備任務。", this);
                    yield break;
                }
                yield return null;
            }
        }
        finally
        {
            waitingForCompletion = false;
            completionReceived = false;
            isExecuting = false;
        }
    }
}
