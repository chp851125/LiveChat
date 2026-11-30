using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>稽核紀錄的唯一寫入與查詢入口。</summary>
    public interface IAuditLogService
    {
        /// <summary>寫入一筆紀錄。action 使用 AuditActions 的值；呼叫端在動作成功後呼叫。</summary>
        void Record(Guid actorUserId, string action, string targetDescription);

        /// <summary>由新到舊；篩選條件為 null 或空字串代表不限。僅限 Admin。</summary>
        IReadOnlyList<AuditEntry> GetEntries(Guid actorId, Guid? actorUserId = null, string? action = null);

        /// <summary>出現在紀錄中的操作者（篩選選單用）。僅限 Admin。</summary>
        IReadOnlyList<User> GetActors(Guid actorId);
    }

    public record AuditEntry(DateTime CreatedAt, string ActorName, string Action, string TargetDescription);
}
