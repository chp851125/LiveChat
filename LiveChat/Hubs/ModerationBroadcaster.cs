using LiveChat.Services;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Hubs
{
    /// <summary>把管理動作推給受影響的連線。需以 Singleton 註冊。</summary>
    public class ModerationBroadcaster : IModerationNotifier
    {
        private readonly IHubContext<ChatHub, IChatClient> _hubContext;
        private readonly IConnectionTracker _connections;

        public ModerationBroadcaster(IHubContext<ChatHub, IChatClient> hubContext, IConnectionTracker connections)
        {
            _hubContext = hubContext;
            _connections = connections;
        }

        public Task MuteChangedAsync(Guid userId, string notice) =>
            _hubContext.Clients.Clients(_connections.GetConnectionIds(userId)).MuteChanged(notice);

        public Task ChannelArchiveChangedAsync(Guid channelId, bool isArchived, string notice) =>
            _hubContext.Clients
                .Group(ChatGroupSynchronizer.GroupName(channelId))
                .ChannelArchiveChanged(channelId, isArchived, notice);
    }
}
