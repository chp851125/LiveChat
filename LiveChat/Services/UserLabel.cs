using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>管理畫面與稽核描述中的使用者寫法：顯示名稱（帳號）。</summary>
    public static class UserLabel
    {
        public static string Of(User user) => $"{user.DisplayName}（{user.UserName}）";
    }
}
