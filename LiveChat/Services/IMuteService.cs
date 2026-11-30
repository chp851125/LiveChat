using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>禁言管理（R7）。僅限 Admin；規則不成立丟 BusinessRuleException。</summary>
    public interface IMuteService
    {
        /// <summary>所有使用者與目前的禁言狀態。</summary>
        IReadOnlyList<UserMuteStatus> GetUserStatuses(Guid actorId);

        /// <summary>只能禁言 Member；已在禁言中時以這次的期限取代。</summary>
        Task MuteAsync(Guid actorId, Guid targetUserId, MuteDuration duration);

        /// <summary>解除進行中的禁言，不限對象角色。</summary>
        Task UnmuteAsync(Guid actorId, Guid targetUserId);
    }

    /// <summary>MutedUntil 為 null 代表目前未被禁言。</summary>
    public record UserMuteStatus(User User, DateTime? MutedUntil, bool CanMute);
}
