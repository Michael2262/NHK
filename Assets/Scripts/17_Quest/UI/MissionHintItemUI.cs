using System;
using PixelCrushers.DialogueSystem;
using TMPro;
using UnityEngine;

/// <summary>掛在任務清單內的提示 Prefab。用同一個文字欄位顯示一或兩行提示。</summary>
[DisallowMultipleComponent]
[AddComponentMenu("NHK/Quest/Mission Hint Item UI")]
public sealed class MissionHintItemUI : MonoBehaviour
{
    [Tooltip("顯示提示文字。請讓排版能容納兩行，並由本元件負責多語系。")]
    [SerializeField] private TMP_Text hintTMP;

    [Header("Mission 提示（Text Table Key）")]
    [InspectorName("等待兌換獎勵")]
    [Tooltip("貼紙達標且任務已結算，兌換獎勵前只顯示此句。")]
    [SerializeField] private string rewardReadyTextKey = "Mission.RewardReady";
    [InspectorName("信任度不足 Trust")]
    [Tooltip("{0} 目標值、{1} 目前值、{2} 尚差數值。")]
    [SerializeField] private string requireTrustTextKey = "Mission.RequireTrust";
    [InspectorName("性興味不足 Interest")]
    [Tooltip("{0} 目標值、{1} 目前值、{2} 尚差數值。")]
    [SerializeField] private string requireInterestTextKey = "Mission.RequireInterest";
    [InspectorName("可發放下一輪 Mission")]
    [SerializeField] private string missionReadyTextKey = "Mission.Ready";

    private TMP_Text _colorTarget;
    private Color _normalColor;

    public bool Render(MissionHintState hint)
    {
        if (hintTMP == null)
        {
            Debug.LogWarning("[MissionHintItemUI] 請指定提示文字 TMP。", this);
            return false;
        }

        string text = "";
        switch (hint.Kind)
        {
            case MissionHintKind.RewardReady:
                text = Localize(rewardReadyTextKey);
                break;
            case MissionHintKind.Ready:
                text = Localize(missionReadyTextKey);
                break;
            case MissionHintKind.Requirements:
                if (hint.ShowTrust) text = FormatRequirement(requireTrustTextKey, hint.RequiredTrust, hint.Trust);
                if (hint.ShowInterest)
                {
                    string interest = FormatRequirement(requireInterestTextKey, hint.RequiredInterest, hint.Interest);
                    if (text.Length > 0 && interest.Length > 0) text += "\n";
                    text += interest;
                }
                break;
        }
        // 同一個提示物件會重複使用，兌換後需還原 Prefab 設定的文字顏色。
        if (_colorTarget != hintTMP)
        {
            _colorTarget = hintTMP;
            _normalColor = hintTMP.color;
        }
        hintTMP.color = hint.Kind == MissionHintKind.RewardReady ? UIColorPalette.Green : _normalColor;
        hintTMP.text = text;
        return !string.IsNullOrWhiteSpace(text);
    }

    private string FormatRequirement(string key, int required, int current)
    {
        string template = Localize(key);
        try { return string.Format(template, required, current, required - current); }
        catch (FormatException)
        {
            Debug.LogWarning($"[MissionHintItemUI] {key} 格式錯誤，請使用 {{0}} 目標、{{1}} 目前值、{{2}} 差額。", this);
            return key;
        }
    }

    private string Localize(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "";
        string text = DialogueManager.GetLocalizedText(key);
        if (!string.IsNullOrEmpty(text)) return text;
        Debug.LogWarning($"[MissionHintItemUI] Text Table 找不到 Key：{key}", this);
        return key;
    }
}
