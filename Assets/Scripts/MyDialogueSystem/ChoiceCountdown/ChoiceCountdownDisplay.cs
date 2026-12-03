using System;
using TMPro;
using UnityEngine;

/// <summary>Dialogue UI 共用倒數顯示；Show/Hide 不影響倒數或 menu 接管。</summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Dialogue/Choice Countdown Display")]
public sealed class ChoiceCountdownDisplay : MonoBehaviour
{
    [Tooltip("獨立的倒數背景與文字根物件；不可包含此元件所在物件。")]
    [SerializeField] private GameObject countdownRoot;
    [SerializeField] private TMP_Text countdownText;
    private bool warned;

    private void OnEnable() => Render();
    private void LateUpdate() => Render();
    private void OnDisable() => SetDisplay(false, 0d);

    private void Render()
    {
        var model = GameStatusService.Instance != null ? GameStatusService.Instance.ChoiceCountdown : null;
        bool shown = model != null && model.IsActive && !model.IsShootPhase && model.DisplayRequested;
        SetDisplay(shown, shown ? model.Remaining : 0d);
    }

    private void SetDisplay(bool shown, double remaining)
    {
        if (countdownText != null)
        {
            countdownText.enabled = shown;
            countdownText.text = shown ? Math.Ceiling(remaining).ToString("0") : string.Empty;
        }
        var root = countdownRoot != null ? countdownRoot : countdownText != null ? countdownText.gameObject : null;
        if (root == null) return;
        if (transform.IsChildOf(root.transform))
        {
            if (!warned) Debug.LogError("[ChoiceCountdownDisplay] 倒數 Root 不可包含顯示控制元件，請使用獨立子物件。", this);
            warned = true;
            return;
        }
        if (root.activeSelf != shown) root.SetActive(shown);
    }
}
