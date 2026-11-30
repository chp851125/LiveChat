using LiveChat.Models;
using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>稽核紀錄頁；ActorUserId、ActionName 是目前的篩選條件。</summary>
    public class AuditLogsViewModel
    {
        public IReadOnlyList<AuditEntry> Entries { get; init; } = Array.Empty<AuditEntry>();

        public IReadOnlyList<User> Actors { get; init; } = Array.Empty<User>();

        public Guid? ActorUserId { get; init; }

        public string? ActionName { get; init; }
    }
}
