using LiveChat.Models;
using LiveChat.Repositories;
using LiveChat.Services;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Hubs
{
    /// <summary>
    /// 讓每條連線的 SignalR Group 與頻道成員資料一致。需以 Singleton 註冊。
    /// 僅支援單一程序（連線清單存在記憶體）。
    /// </summary>
    public class ChatGroupSynchronizer : IChannelMembershipNotifier
    {
        // 「查成員資料 → 改 Group」要一次做完，避免連線當下剛好有成員異動而漏掉
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly Dictionary<Guid, HashSet<string>> _connections = new();
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly IRepository<ChannelMember> _members;

        public ChatGroupSynchronizer(IHubContext<ChatHub> hubContext, IRepository<ChannelMember> members)
        {
            _hubContext = hubContext;
            _members = members;
        }

        public static string GroupName(Guid channelId) => $"channel-{channelId}";

        /// <summary>記錄連線，並加入使用者所屬頻道的 Group。</summary>
        public async Task ConnectAsync(Guid userId, string connectionId)
        {
            await _gate.WaitAsync();
            try
            {
                if (!_connections.TryGetValue(userId, out var ids))
                {
                    ids = new HashSet<string>();
                    _connections[userId] = ids;
                }

                ids.Add(connectionId);

                foreach (var member in _members.Find(x => x.UserId == userId))
                {
                    await _hubContext.Groups.AddToGroupAsync(connectionId, GroupName(member.ChannelId));
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>移除連線紀錄；Group 成員由 SignalR 在斷線時自動清除。</summary>
        public async Task DisconnectAsync(Guid userId, string connectionId)
        {
            await _gate.WaitAsync();
            try
            {
                if (_connections.TryGetValue(userId, out var ids) && ids.Remove(connectionId) && ids.Count == 0)
                {
                    _connections.Remove(userId);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public void MembershipChanged(Guid channelId, Guid userId)
        {
            _gate.Wait();
            try
            {
                if (!_connections.TryGetValue(userId, out var ids))
                {
                    return;
                }

                var isMember = _members.Find(x => x.ChannelId == channelId && x.UserId == userId).Count > 0;
                var group = GroupName(channelId);
                foreach (var connectionId in ids)
                {
                    // ChannelService 是同步 API；單機的 Group 操作在記憶體內完成，這裡等待不會阻塞 I/O
                    var task = isMember
                        ? _hubContext.Groups.AddToGroupAsync(connectionId, group)
                        : _hubContext.Groups.RemoveFromGroupAsync(connectionId, group);
                    task.GetAwaiter().GetResult();
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
