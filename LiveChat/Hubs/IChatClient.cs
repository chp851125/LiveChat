namespace LiveChat.Hubs
{
    /// <summary>伺服器推給瀏覽器的事件。</summary>
    public interface IChatClient
    {
        /// <summary>
        /// 頻道內有訊息新增、編輯或刪除。只帶 Id，收到的人再用 GetMessage 取得自己眼中的內容與權限。
        /// </summary>
        Task MessageChanged(Guid channelId, Guid messageId);
    }
}
