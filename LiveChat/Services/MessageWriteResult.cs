using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>發送、編輯、刪除的結果。Mention 是這次需要通知的提及；沒有人要通知時為 null。</summary>
    public record MessageWriteResult(Message Message, MentionNotice? Mention = null);

    /// <summary>通知被提及者用的資料；Text 是顯示給對方的說明（不含訊息內容）。</summary>
    public record MentionNotice(IReadOnlyList<Guid> UserIds, string Text);
}
