using LiveChat.Models;
using LiveChat.Repositories;

namespace LiveChat.Services
{
    public class MessageSearchService : IMessageSearchService
    {
        public const int MaxKeywordLength = 100;
        public const int MaxResults = 50;

        private readonly IRepository<Message> _messages;
        private readonly IRepository<User> _users;
        private readonly IChannelService _channelService;

        public MessageSearchService(
            IRepository<Message> messages,
            IRepository<User> users,
            IChannelService channelService)
        {
            _messages = messages;
            _users = users;
            _channelService = channelService;
        }

        public MessageSearchResult Search(Guid userId, string keyword)
        {
            var trimmed = keyword.Trim();
            if (trimmed.Length is < 1 or > MaxKeywordLength)
            {
                throw new BusinessRuleException($"搜尋關鍵字需為 1～{MaxKeywordLength} 字。");
            }

            // 兩個清單合起來就是目前是成員的頻道；非成員的公開頻道看不到內容（R1），不列入
            var channels = _channelService.GetJoinedChannels(userId)
                .Select(x => (Channel: x, Title: x.Name))
                .Concat(_channelService.GetDirectConversations(userId)
                    .Select(x => (x.Channel, Title: x.OtherUser.DisplayName)))
                .ToDictionary(x => x.Channel.Id);

            var found = _messages
                .Find(x => !x.IsDeleted
                    && channels.ContainsKey(x.ChannelId)
                    && x.Content.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .Take(MaxResults + 1)
                .ToList();

            var users = _users.GetAll().ToDictionary(x => x.Id);
            var hits = found
                .Take(MaxResults)
                .Select(x => new MessageSearchHit(
                    channels[x.ChannelId].Channel,
                    channels[x.ChannelId].Title,
                    x.Id,
                    users.TryGetValue(x.SenderId, out var sender) ? sender.DisplayName : "未知使用者",
                    x.Content,
                    x.CreatedAt))
                .ToList();

            return new MessageSearchResult(trimmed, hits, found.Count > MaxResults);
        }
    }
}
