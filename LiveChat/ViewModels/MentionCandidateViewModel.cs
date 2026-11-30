using LiveChat.Models;

namespace LiveChat.ViewModels
{
    /// <summary>@提及選單的一個選項。</summary>
    public record MentionCandidateViewModel(string UserName, string DisplayName)
    {
        public static MentionCandidateViewModel From(User user) => new(user.UserName, user.DisplayName);
    }
}
