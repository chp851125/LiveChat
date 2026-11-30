using LiveChat.Models;
using LiveChat.Repositories;

namespace LiveChat.Services
{
    public static class AdminGuard
    {
        /// <summary>管理操作的共同檢查：以資料檔中目前的角色為準。</summary>
        public static void RequireAdmin(this IRepository<User> users, Guid actorId)
        {
            if (users.GetById(actorId)?.Role != UserRole.Admin)
            {
                throw new BusinessRuleException("只有管理員可以執行這個操作。");
            }
        }
    }
}
