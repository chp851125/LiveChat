using LiveChat.Models;
using LiveChat.Repositories;

namespace LiveChat.Services
{
    public class AuditLogService : IAuditLogService
    {
        private readonly IRepository<AuditLog> _auditLogs;
        private readonly IRepository<User> _users;

        public AuditLogService(IRepository<AuditLog> auditLogs, IRepository<User> users)
        {
            _auditLogs = auditLogs;
            _users = users;
        }

        public void Record(Guid actorUserId, string action, string targetDescription) =>
            _auditLogs.Add(new AuditLog
            {
                ActorUserId = actorUserId,
                Action = action,
                TargetDescription = targetDescription,
                CreatedAt = DateTime.UtcNow
            });

        public IReadOnlyList<AuditEntry> GetEntries(Guid actorId, Guid? actorUserId = null, string? action = null)
        {
            _users.RequireAdmin(actorId);
            var names = _users.GetAll().ToDictionary(x => x.Id, UserLabel.Of);

            return _auditLogs
                .Find(x => (actorUserId is null || x.ActorUserId == actorUserId)
                    && (string.IsNullOrEmpty(action) || x.Action == action))
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new AuditEntry(
                    x.CreatedAt,
                    names.GetValueOrDefault(x.ActorUserId, "未知使用者"),
                    x.Action,
                    x.TargetDescription))
                .ToList();
        }

        public IReadOnlyList<User> GetActors(Guid actorId)
        {
            _users.RequireAdmin(actorId);
            var actorIds = _auditLogs.GetAll().Select(x => x.ActorUserId).ToHashSet();
            return _users.Find(x => actorIds.Contains(x.Id)).OrderBy(x => x.UserName).ToList();
        }
    }
}
