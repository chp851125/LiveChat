using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>搜尋結果。Keyword 是去前後空白後實際使用的關鍵字；HasMore 代表超過顯示上限。</summary>
    public record MessageSearchResult(string Keyword, IReadOnlyList<MessageSearchHit> Hits, bool HasMore);

    /// <summary>一筆符合的訊息。ChannelTitle 在私訊時為對方名稱。</summary>
    public record MessageSearchHit(
        Channel Channel,
        string ChannelTitle,
        Guid MessageId,
        string SenderName,
        string Content,
        DateTime CreatedAt);
}
