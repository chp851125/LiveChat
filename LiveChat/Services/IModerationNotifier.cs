namespace LiveChat.Services
{
    /// <summary>管理動作的即時通知。資料寫入完成後呼叫。</summary>
    public interface IModerationNotifier
    {
        /// <summary>某人被禁言或解除禁言；notice 是給當事人看的說明。</summary>
        Task MuteChangedAsync(Guid userId, string notice);

        /// <summary>頻道封存狀態改變；notice 是給頻道成員看的說明。</summary>
        Task ChannelArchiveChangedAsync(Guid channelId, bool isArchived, string notice);
    }
}
