using System;

/// <summary>單一共用限時選擇；不持有 Unity 物件、不存檔。所有提交均核對本輪識別。</summary>
public sealed class ChoiceCountdownModel
{
    public enum CountdownPhase { Idle, Shoot, WaitingForMenu, Dialogue, ShootMenuOpening, ShootMenu }

    public CountdownPhase Phase { get; private set; }
    public long SessionId { get; private set; }
    public double Remaining { get; private set; }
    public double Duration { get; private set; }
    public bool IsActive => Phase != CountdownPhase.Idle;
    public bool IsExpired => IsActive && Remaining <= 0d;
    public bool DisplayRequested { get; private set; }
    public bool MenuRequested { get; private set; }
    public string MenuKey { get; private set; }
    public long ConversationId { get; private set; }
    public long CurrentConversationId { get; private set; }
    public bool IsBlocked { get; private set; }
    public bool IsShootPhase => Phase == CountdownPhase.Shoot
        || Phase == CountdownPhase.ShootMenuOpening || Phase == CountdownPhase.ShootMenu;
    private double shootMenuDelay;
    private long conversationSerial;

    public bool TryStartShoot(double seconds, out long session)
        => TryStart(seconds, CountdownPhase.Shoot, 0, out session);

    public bool TryStartDialogue(double seconds, out long session)
    {
        session = 0;
        return CurrentConversationId != 0
            && TryStart(seconds, CountdownPhase.Dialogue, CurrentConversationId, out session);
    }

    private bool TryStart(double seconds, CountdownPhase phase, long conversation, out long session)
    {
        session = 0;
        if (IsBlocked || IsActive || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0d)
            return false;
        SessionId++;
        session = SessionId;
        Duration = Remaining = seconds;
        Phase = phase;
        ConversationId = conversation;
        MenuRequested = false;
        MenuKey = null;
        return true;
    }

    public void Tick(double seconds)
    {
        if (!IsActive || IsBlocked || seconds <= 0d || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
        // 比較實際到達時間；同幀跨過開啟與到期時，仍依先後決定逾時路徑。
        if (Phase == CountdownPhase.ShootMenuOpening)
        {
            if (shootMenuDelay < Remaining && seconds >= shootMenuDelay)
                Phase = CountdownPhase.ShootMenu;
            shootMenuDelay = Math.Max(0d, shootMenuDelay - seconds);
        }
        Remaining = Math.Max(0d, Remaining - seconds);
    }

    /// <summary>開啟本地清單，延遲與總倒數都由此 Model 管理；不重置剩餘時間。</summary>
    public bool TryOpenShootMenu(long session, double delay)
    {
        if (!Owns(session) || Phase != CountdownPhase.Shoot || IsExpired
            || double.IsNaN(delay) || double.IsInfinity(delay) || delay < 0d) return false;
        shootMenuDelay = delay;
        Phase = delay > 0d ? CountdownPhase.ShootMenuOpening : CountdownPhase.ShootMenu;
        return true;
    }

    public bool TryCompleteShootMenu(long session)
    {
        if (!Owns(session) || Phase != CountdownPhase.ShootMenu || IsExpired) return false;
        Cancel();
        return true;
    }

    public bool TryTakeShootMenuTimeout(long session)
    {
        if (!Owns(session) || Phase != CountdownPhase.ShootMenu || !IsExpired) return false;
        Cancel();
        return true;
    }

    public bool Owns(long session) => IsActive && session != 0 && SessionId == session;

    /// <summary>點擊先交接，再呼叫外部 UnityEvent；到期後不能再搶回點擊。</summary>
    public bool TryHandoff(long session)
    {
        if (!Owns(session) || Phase != CountdownPhase.Shoot || IsExpired) return false;
        Phase = CountdownPhase.WaitingForMenu;
        ConversationId = 0;
        return true;
    }

    public bool TryTakeShootTimeout(long session)
    {
        if (!Owns(session) || (Phase != CountdownPhase.Shoot && Phase != CountdownPhase.ShootMenuOpening) || !IsExpired) return false;
        Cancel();
        return true;
    }

    public bool CancelShoot(long session)
    {
        if (!Owns(session) || !IsShootPhase) return false;
        Cancel();
        return true;
    }

    public long OpenConversation()
    {
        // 新對話不可接到上一段已綁定的倒數；Shoot 點擊後尚未綁定者則可接手。
        if (IsActive && !IsShootPhase && ConversationId != 0) Cancel();
        CurrentConversationId = ++conversationSerial;
        if (IsActive && Phase == CountdownPhase.WaitingForMenu && ConversationId == 0)
            ConversationId = CurrentConversationId;
        return CurrentConversationId;
    }

    public void EndConversation(long conversation)
    {
        if (conversation == 0 || CurrentConversationId != conversation) return;
        if (IsActive && !IsShootPhase && ConversationId == conversation) Cancel();
        DisplayRequested = false;
        CurrentConversationId = 0;
    }

    public bool RequestMenu()
    {
        if (!IsActive || IsShootPhase || CurrentConversationId == 0) return false;
        if (ConversationId != 0 && ConversationId != CurrentConversationId) return false;
        ConversationId = CurrentConversationId;
        MenuRequested = true;
        return true;
    }

    public bool TryBindMenu(long conversation, string key, out long session)
    {
        session = 0;
        if (!IsActive || !MenuRequested || string.IsNullOrEmpty(key)
            || conversation == 0 || ConversationId != conversation || CurrentConversationId != conversation
            || (MenuKey != null && MenuKey != key)) return false;
        MenuKey = key;
        Phase = CountdownPhase.Dialogue;
        session = SessionId;
        return true;
    }

    public bool OwnsMenu(long session, string key) => Owns(session) && MenuKey != null && MenuKey == key;

    public bool TryCompleteMenu(long session, string key)
    {
        if (!OwnsMenu(session, key)) return false;
        Cancel();
        return true;
    }

    public void Show() => DisplayRequested = true;
    public void Hide() => DisplayRequested = false;

    public void Cancel()
    {
        Phase = CountdownPhase.Idle;
        Remaining = Duration = 0d;
        shootMenuDelay = 0d;
        ConversationId = 0;
        MenuRequested = false;
        MenuKey = null;
        DisplayRequested = false;
    }

    /// <summary>轉場開始即清理並阻擋啟動，載入完成後才開放新場景使用。</summary>
    public void Reset(bool blocked = false)
    {
        Cancel();
        CurrentConversationId = 0;
        IsBlocked = blocked;
    }
}
