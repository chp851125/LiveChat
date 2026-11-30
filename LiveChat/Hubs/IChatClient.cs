namespace LiveChat.Hubs
{
    /// <summary>伺服器推給瀏覽器的事件。</summary>
    public interface IChatClient
    {
        /// <summary>
        /// 頻道內有訊息新增、編輯或刪除。只帶 Id，收到的人再用 GetMessage 取得自己眼中的內容與權限。
        /// </summary>
        Task MessageChanged(Guid channelId, Guid messageId);

        /// <summary>頻道內有其他人正在輸入。</summary>
        Task UserTyping(Guid channelId, Guid userId, string displayName);

        /// <summary>某人上線或離線。</summary>
        Task PresenceChanged(Guid userId, bool isOnline);

        /// <summary>自己在另一條連線讀了某頻道，需重新取得未讀數。</summary>
        Task ReadStateChanged(Guid channelId);
    }
}
