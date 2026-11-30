using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>禁言或封存狀態改變後，呼叫者在聊天室的最新狀態。SendRestriction 為 null 代表可以發送。</summary>
    public record ChatRoomStateViewModel(
        bool Succeeded, string? Error, string? SendRestriction, IReadOnlyList<ChatMessageViewModel> Messages)
    {
        public static ChatRoomStateViewModel Success(string? sendRestriction, IEnumerable<MessageEntry> entries) =>
            new(true, null, sendRestriction, entries.Select(ChatMessageViewModel.From).ToList());

        public static ChatRoomStateViewModel Failure(string error) =>
            new(false, error, null, Array.Empty<ChatMessageViewModel>());
    }
}
