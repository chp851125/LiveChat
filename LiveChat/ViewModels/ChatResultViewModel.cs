using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>Hub 方法的回傳值。失敗時 Error 是可直接顯示的訊息。</summary>
    public record ChatResultViewModel(bool Succeeded, string? Error, ChatMessageViewModel? Message)
    {
        public static ChatResultViewModel Success(MessageEntry entry) =>
            new(true, null, ChatMessageViewModel.From(entry));

        public static ChatResultViewModel Failure(string error) => new(false, error, null);
    }
}
