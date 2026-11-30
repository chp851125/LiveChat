namespace LiveChat.Services
{
    /// <summary>訊息搜尋（R1～R3：只搜尋目前是成員的頻道）。</summary>
    public interface IMessageSearchService
    {
        /// <summary>搜尋未刪除訊息的內容（不分大小寫），新到舊。關鍵字不合規定丟 BusinessRuleException。</summary>
        MessageSearchResult Search(Guid userId, string keyword);
    }
}
