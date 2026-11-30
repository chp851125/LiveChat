using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>管理頁看到的頻道：只有數量，不含訊息內容。</summary>
    public record ChannelModerationStatus(Channel Channel, int MemberCount, int MessageCount, bool CanDelete);
}
