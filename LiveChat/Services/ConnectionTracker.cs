namespace LiveChat.Services
{
    /// <summary>需以 Singleton 註冊。只存在記憶體（重啟歸零），僅支援單一程序。</summary>
    public class ConnectionTracker : IConnectionTracker
    {
        private readonly Lock _lock = new();

        // 只保留至少有一條連線的使用者
        private readonly Dictionary<Guid, HashSet<string>> _connections = new();

        public bool Add(Guid userId, string connectionId)
        {
            lock (_lock)
            {
                if (_connections.TryGetValue(userId, out var ids))
                {
                    ids.Add(connectionId);
                    return false;
                }

                _connections[userId] = new HashSet<string> { connectionId };
                return true;
            }
        }

        public bool Remove(Guid userId, string connectionId)
        {
            lock (_lock)
            {
                if (!_connections.TryGetValue(userId, out var ids) || !ids.Remove(connectionId) || ids.Count > 0)
                {
                    return false;
                }

                _connections.Remove(userId);
                return true;
            }
        }

        public bool IsOnline(Guid userId)
        {
            lock (_lock)
            {
                return _connections.ContainsKey(userId);
            }
        }

        public IReadOnlyList<Guid> GetOnlineUserIds()
        {
            lock (_lock)
            {
                return _connections.Keys.ToList();
            }
        }

        public IReadOnlyList<string> GetConnectionIds(Guid userId)
        {
            lock (_lock)
            {
                return _connections.TryGetValue(userId, out var ids) ? ids.ToList() : Array.Empty<string>();
            }
        }
    }
}
