namespace LiveChat.Services
{
    /// <summary>頻道成員異動通知。ChannelService 每次寫入 ChannelMember 後呼叫。</summary>
    public interface IChannelMembershipNotifier
    {
        /// <summary>某人在某頻道的成員身分有異動；實作端自行查詢目前是否仍為成員。</summary>
        void MembershipChanged(Guid channelId, Guid userId);
    }
}
