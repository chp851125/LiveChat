using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>
    /// 訊息規則（R4～R9）。Controller 與 Hub 共用。
    /// 規則不成立丟 BusinessRuleException；無權進入頻道丟 ChannelAccessDeniedException。
    /// </summary>
    public interface IMessageService
    {
        /// <summary>
        /// 取得最近一頁訊息（舊到新）；指定 beforeMessageId 時取該則之前的一頁。僅限成員。
        /// </summary>
        MessagePage GetMessages(Guid channelId, Guid userId, Guid? beforeMessageId = null);

        /// <summary>
        /// 重連後補抓：取得 since 之後的訊息（舊到新，含少量重疊，呼叫端依 Id 去重）；
        /// since 為 null 時取全部。僅限成員。
        /// </summary>
        IReadOnlyList<MessageEntry> GetMessagesSince(Guid channelId, Guid userId, DateTime? since);

        /// <summary>取得某人眼中的一則訊息。僅限成員。</summary>
        MessageEntry GetMessage(Guid messageId, Guid userId);

        /// <summary>取得某人眼中的指定訊息（不屬於該頻道的 Id 忽略）。僅限成員。</summary>
        IReadOnlyList<MessageEntry> GetMessagesByIds(Guid channelId, Guid userId, IReadOnlyCollection<Guid> messageIds);

        /// <summary>目前不能在此頻道發送的原因（封存、禁言）；可以發送回傳 null。不含限流與內容檢查。</summary>
        string? GetSendRestriction(Guid channelId, Guid userId);

        /// <summary>讓指定訊息出現在畫面上的分頁游標（給 GetMessages）；最新一頁或找不到回傳 null。僅限成員。</summary>
        Guid? GetPageCursor(Guid channelId, Guid userId, Guid messageId);

        /// <summary>可在此頻道 @提及的人：自己以外的成員。僅限成員。</summary>
        IReadOnlyList<User> GetMentionCandidates(Guid channelId, Guid userId);

        /// <summary>發送，並依內容寫入 MentionUserIds。</summary>
        MessageWriteResult Send(Guid channelId, Guid userId, string content);

        /// <summary>編輯，並重新解析 MentionUserIds；只回報這次新增的提及。</summary>
        MessageWriteResult Edit(Guid messageId, Guid userId, string content);

        /// <summary>軟刪除。刪除他人訊息會寫入稽核紀錄。</summary>
        MessageWriteResult Delete(Guid messageId, Guid userId);
    }
}
