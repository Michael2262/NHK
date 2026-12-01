using UnityEngine;

/// <summary>放在 Resources/InsertCGRefreshSettings 時，所有插圖演出共用這份刷新設定。</summary>
[CreateAssetMenu(menuName = "NHK/InsertCG/共用刷新設定", fileName = "InsertCGRefreshSettings")]
public sealed class InsertCGRefreshSettings : ScriptableObject
{
    internal const float DefaultRefreshTime = 1.5f;

    [Tooltip("開啟時按固定間隔顯示進度，最後滿格也等待下一個刷新點；關閉時每幀更新。顯示滿格後停留 0.8 秒，再歸零並通知完成。跑條秒數為 0 時仍立即滿格，清圖與歸零不等待刷新。")]
    public bool nonRealtimeRefresh = true;
    [Min(0.01f)] public float refreshTime = DefaultRefreshTime;
}
