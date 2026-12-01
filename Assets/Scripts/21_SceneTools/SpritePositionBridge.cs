using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// 將 UnityEvent 轉接為 Sprite 物件的位置演出；不修改 SpriteRenderer 或遊戲資料。
/// 同一目標的位置請交由單一控制器管理，避免與 Animator 或其他移動工具互相覆寫。
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Scene Tools/Sprite Position Bridge")]
public sealed class SpritePositionBridge : MonoBehaviour
{
    public enum PositionSpace
    {
        [InspectorName("本地座標（相對父物件）")] Local,
        [InspectorName("世界座標")] World
    }

    [Serializable]
    public sealed class PositionEntry
    {
        [Tooltip("唯一 ID，區分大小寫；供 MoveTo 呼叫。")]
        public string id;
        [Tooltip("指定座標模式下的絕對位置，不是位移量。保留 Z 時只使用 X、Y。")]
        public Vector3 position;
        [Tooltip("關閉立即切換後才使用：0 表示瞬移，大於 0 表示平滑移動秒數。")]
        [Min(0f)] public float duration = 0.2f;
    }

    [Header("移動目標")]
    [Tooltip("拖入 SpriteRenderer 所在物件的 Transform；也可指定其容器。")]
    [SerializeField] private Transform target;
    [SerializeField] private PositionSpace positionSpace = PositionSpace.Local;
    [Tooltip("移動及回原位時只修改 X、Y，保留目標當下的 Z。")]
    [SerializeField] private bool preserveZ = true;

    [Header("位置清單")]
    [SerializeField] private List<PositionEntry> positions = new List<PositionEntry>();

    [Header("移動方式")]
    [InspectorName("立即切換（不補間）")]
    [Tooltip("預設開啟，MoveTo 直接切到目標位置；關閉後依各位置的 Duration 補間移動。")]
    [SerializeField] private bool instantMove = true;

    [Header("平滑移動（關閉立即切換時使用）")]
    [SerializeField] private Ease ease = Ease.OutCubic;
    [Tooltip("勾選後不受 Time.timeScale 影響。")]
    [SerializeField] private bool useUnscaledTime = true;

    private Transform capturedTarget;
    private Vector3 initialLocalPosition;
    private Vector3 initialWorldPosition;
    private Tween moveTween;

    private void Awake()
    {
        if (target != null) CaptureInitialPosition();
    }

    private void OnDisable() => StopMove();
    private void OnDestroy() => StopMove();

    /// <summary>移到指定 ID 的位置；驗證成功後才取代上一段移動。</summary>
    public void MoveTo(string id)
    {
        if (!CanMove() || !TryFindPosition(id, out PositionEntry entry)) return;
        CaptureInitialPosition();
        StopMove();

        Transform movingTarget = target;
        PositionSpace space = positionSpace;
        bool keepZ = preserveZ;
        Vector3 destination = entry.position;
        if (instantMove || entry.duration == 0f)
        {
            WritePosition(movingTarget, destination, space, keepZ);
            return;
        }

        // 捕捉本輪設定；只保留自己的 Tween，不中止目標上的旋轉或縮放動畫。
        moveTween = DOTween.To(
            () => movingTarget != null ? ReadPosition(movingTarget, space) : destination,
            value =>
            {
                if (movingTarget != null) WritePosition(movingTarget, value, space, keepZ);
            },
            destination, entry.duration)
            .SetEase(ease)
            .SetUpdate(useUnscaledTime)
            .OnKill(() => moveTween = null);
    }

    /// <summary>停止移動並立即回到初始位置；依目前座標模式及保留 Z 設定套用。</summary>
    public void ResetPosition()
    {
        if (!CanMove()) return;
        CaptureInitialPosition();
        StopMove();
        Vector3 initial = positionSpace == PositionSpace.Local ? initialLocalPosition : initialWorldPosition;
        WritePosition(target, initial, positionSpace, preserveZ);
    }

    /// <summary>停止本元件的移動，停在目前位置，不跳到終點。</summary>
    public void StopMove()
    {
        moveTween?.Kill(false);
        moveTween = null;
    }

    private bool CanMove()
    {
        if (!isActiveAndEnabled)
        {
            Debug.LogWarning("[SpritePositionBridge] 控制器未啟用，無法移動。", this);
            return false;
        }
        if (target != null) return true;
        Debug.LogWarning("[SpritePositionBridge] 請先指定要移動的 Target。", this);
        return false;
    }

    private void CaptureInitialPosition()
    {
        if (capturedTarget == target) return;
        StopMove();
        capturedTarget = target;
        initialLocalPosition = target.localPosition;
        initialWorldPosition = target.position;
    }

    private bool TryFindPosition(string id, out PositionEntry result)
    {
        result = null;
        if (!string.IsNullOrWhiteSpace(id) && positions != null)
        {
            foreach (PositionEntry entry in positions)
            {
                if (entry == null || !string.Equals(entry.id, id, StringComparison.Ordinal)) continue;
                if (result != null)
                {
                    Debug.LogWarning($"[SpritePositionBridge] 位置 ID「{id}」重複，保留目前移動。", this);
                    return false;
                }
                result = entry;
            }
        }
        if (result == null)
        {
            Debug.LogWarning($"[SpritePositionBridge] 找不到位置 ID「{id}」，保留目前移動。", this);
            return false;
        }
        if (!IsFinite(result.duration) || result.duration < 0f ||
            !IsFinite(result.position.x) || !IsFinite(result.position.y) || !IsFinite(result.position.z))
        {
            Debug.LogWarning($"[SpritePositionBridge] 位置「{id}」的座標或秒數無效，保留目前移動。", this);
            return false;
        }
        return true;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    private static Vector3 ReadPosition(Transform item, PositionSpace space)
        => space == PositionSpace.Local ? item.localPosition : item.position;

    private static void WritePosition(Transform item, Vector3 value, PositionSpace space, bool keepZ)
    {
        if (keepZ) value.z = ReadPosition(item, space).z;
        if (space == PositionSpace.Local) item.localPosition = value;
        else item.position = value;
    }
}
