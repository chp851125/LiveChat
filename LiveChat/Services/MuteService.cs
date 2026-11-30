using LiveChat.Models;
using LiveChat.Repositories;

namespace LiveChat.Services
{
    public class MuteService : IMuteService
    {
        // 「查進行中的禁言 → 改寫」要一次做完，避免同一人出現多筆進行中的禁言
        private static readonly Lock WriteLock = new();

        private readonly IRepository<Mute> _mutes;
        private readonly IRepository<User> _users;
        private readonly IAuditLogService _auditLog;
        private readonly IModerationNotifier _notifier;

        public MuteService(
            IRepository<Mute> mutes,
            IRepository<User> users,
            IAuditLogService auditLog,
            IModerationNotifier notifier)
        {
            _mutes = mutes;
            _users = users;
            _auditLog = auditLog;
            _notifier = notifier;
        }

        /// <summary>R7：Until 大於現在才算禁言中；有多筆時取最晚的。</summary>
        public static DateTime? ActiveUntil(IRepository<Mute> mutes, Guid userId)
        {
            var utcNow = DateTime.UtcNow;
            return mutes
                .Find(x => x.UserId == userId && x.Until > utcNow)
                .Max(x => (DateTime?)x.Until);
        }

        public IReadOnlyList<UserMuteStatus> GetUserStatuses(Guid actorId)
        {
            _users.RequireAdmin(actorId);
            return _users.GetAll()
                .OrderBy(x => x.UserName)
                .Select(x => new UserMuteStatus(x, ActiveUntil(_mutes, x.Id), CanMute(x)))
                .ToList();
        }

        public async Task MuteAsync(Guid actorId, Guid targetUserId, MuteDuration duration)
        {
            var (length, lengthName) = Describe(duration);
            DateTime until;
            lock (WriteLock)
            {
                _users.RequireAdmin(actorId);
                var target = RequireUser(targetUserId);
                if (!CanMute(target))
                {
                    throw new BusinessRuleException("只能禁言一般成員。");
                }

                until = DateTime.UtcNow + length;
                RemoveActive(targetUserId);
                _mutes.Add(new Mute { UserId = targetUserId, Until = until });
                _auditLog.Record(actorId, AuditActions.Mute, $"{UserLabel.Of(target)}，{lengthName}");
            }

            await _notifier.MuteChangedAsync(targetUserId,
                $"你已被管理員禁言至 {until.ToLocalTime():yyyy/MM/dd HH:mm}，期間不能發送或編輯訊息。");
        }

        public async Task UnmuteAsync(Guid actorId, Guid targetUserId)
        {
            lock (WriteLock)
            {
                _users.RequireAdmin(actorId);
                var target = RequireUser(targetUserId);
                if (!RemoveActive(targetUserId))
                {
                    throw new BusinessRuleException("對方目前沒有被禁言。");
                }

                _auditLog.Record(actorId, AuditActions.Unmute, UserLabel.Of(target));
            }

            await _notifier.MuteChangedAsync(targetUserId, "管理員已解除你的禁言。");
        }

        private static bool CanMute(User user) => user.Role == UserRole.Member;

        private static (TimeSpan Length, string Name) Describe(MuteDuration duration) => duration switch
        {
            MuteDuration.TenMinutes => (TimeSpan.FromMinutes(10), "10 分鐘"),
            MuteDuration.OneHour => (TimeSpan.FromHours(1), "1 小時"),
            MuteDuration.OneDay => (TimeSpan.FromDays(1), "1 天"),
            _ => throw new BusinessRuleException("不支援的禁言時長。")
        };

        // 已到期的紀錄保留，只移除進行中的
        private bool RemoveActive(Guid userId)
        {
            var utcNow = DateTime.UtcNow;
            var active = _mutes.Find(x => x.UserId == userId && x.Until > utcNow);
            foreach (var mute in active)
            {
                _mutes.Delete(mute.Id);
            }

            return active.Count > 0;
        }

        private User RequireUser(Guid userId) =>
            _users.GetById(userId) ?? throw new BusinessRuleException("找不到使用者。");
    }
}
