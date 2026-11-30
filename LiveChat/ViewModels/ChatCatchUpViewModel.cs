using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>Hub 補抓訊息的回傳值（舊到新）。失敗時 Error 是可直接顯示的訊息。</summary>
    public record ChatCatchUpViewModel(bool Succeeded, string? Error, IReadOnlyList<ChatMessageViewModel> Messages)
    {
        public static ChatCatchUpViewModel Success(IEnumerable<MessageEntry> entries) =>
            new(true, null, entries.Select(ChatMessageViewModel.From).ToList());

        public static ChatCatchUpViewModel Failure(string error) =>
            new(false, error, Array.Empty<ChatMessageViewModel>());
    }
}
