namespace LiveChat.Services
{
    /// <summary>已讀標記與未讀數（R10）。</summary>
    public interface IReadMarkerService
    {
        /// <summary>我加入的每個頻道（含私訊與已封存）的未讀數。</summary>
        IReadOnlyDictionary<Guid, int> GetUnreadCounts(Guid userId);

        /// <summary>我加入的頻道中，有提及我的未讀訊息者（判定同未讀數）。</summary>
        IReadOnlyCollection<Guid> GetUnreadMentionChannels(Guid userId);

        /// <summary>把該頻道的已讀時間更新為現在。非成員不做任何事。</summary>
        void MarkAsRead(Guid channelId, Guid userId);

        /// <summary>刪除頻道時清掉該頻道所有已讀標記；呼叫前須先移除成員。</summary>
        void RemoveChannel(Guid channelId);
    }
}
