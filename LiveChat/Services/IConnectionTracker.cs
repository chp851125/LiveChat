namespace LiveChat.Services
{
    /// <summary>誰目前在線上。同一人可有多條連線（多分頁、多裝置），全部中斷才算離線。</summary>
    public interface IConnectionTracker
    {
        /// <summary>記錄連線；此人因此由離線變成線上時回傳 true。</summary>
        bool Add(Guid userId, string connectionId);

        /// <summary>移除連線；此人因此由線上變成離線時回傳 true。</summary>
        bool Remove(Guid userId, string connectionId);

        bool IsOnline(Guid userId);

        IReadOnlyList<Guid> GetOnlineUserIds();

        /// <summary>此人目前的所有連線 Id；離線時為空。</summary>
        IReadOnlyList<string> GetConnectionIds(Guid userId);
    }
}
