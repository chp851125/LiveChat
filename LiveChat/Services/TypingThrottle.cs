namespace LiveChat.Services
{
    /// <summary>同一人（跨分頁與頻道合併計算）2 秒內最多一次。需以 Singleton 註冊。</summary>
    public class TypingThrottle : ITypingThrottle
    {
        public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

        private readonly Lock _lock = new();
        private readonly Dictionary<Guid, long> _lastAcquired = new();

        public bool TryAcquire(Guid userId)
        {
            lock (_lock)
            {
                // 用單調時鐘，不受系統時間調整影響
                var now = Environment.TickCount64;
                if (_lastAcquired.TryGetValue(userId, out var last) && now - last < Interval.TotalMilliseconds)
                {
                    return false;
                }

                _lastAcquired[userId] = now;
                return true;
            }
        }
    }
}
