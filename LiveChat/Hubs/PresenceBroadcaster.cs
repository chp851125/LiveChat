using LiveChat.Services;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Hubs
{
    /// <summary>上線、離線時通知所有連線。需以 Singleton 註冊。</summary>
    public class PresenceBroadcaster
    {
        // 依序「讀目前狀態 → 送出」，快速斷線又重連時，最後送出的一定是最新狀態
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly IHubContext<ChatHub, IChatClient> _hubContext;
        private readonly IConnectionTracker _connections;

        public PresenceBroadcaster(IHubContext<ChatHub, IChatClient> hubContext, IConnectionTracker connections)
        {
            _hubContext = hubContext;
            _connections = connections;
        }

        public async Task AnnounceAsync(Guid userId)
        {
            await _gate.WaitAsync();
            try
            {
                await _hubContext.Clients.All.PresenceChanged(userId, _connections.IsOnline(userId));
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
