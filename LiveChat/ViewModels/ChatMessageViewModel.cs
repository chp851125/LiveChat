using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>
    /// 傳給瀏覽器的一則訊息（頁面初始資料與 Hub 共用）。
    /// CreatedAt 是固定格式的 UTC 字串，供前端排序；CreatedAtText 是顯示文字。
    /// </summary>
    public record ChatMessageViewModel(
        Guid Id,
        Guid SenderId,
        string SenderName,
        string Content,
        string CreatedAt,
        string CreatedAtText,
        bool IsEdited,
        bool IsDeleted,
        bool CanEdit,
        bool CanDelete,
        bool MentionsMe)
    {
        public static ChatMessageViewModel From(MessageEntry entry) => new(
            entry.Id,
            entry.SenderId,
            entry.SenderName,
            entry.Content,
            entry.CreatedAt.ToString("o"),
            entry.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm"),
            entry.IsEdited,
            entry.IsDeleted,
            entry.CanEdit,
            entry.CanDelete,
            entry.MentionsViewer);
    }
}
