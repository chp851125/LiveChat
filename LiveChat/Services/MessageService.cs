using LiveChat.Models;
using LiveChat.Repositories;

namespace LiveChat.Services
{
    public class MessageService : IMessageService
    {
        public const int MaxContentLength = 1000;
        public const int PageSize = 50;
        public static readonly TimeSpan EditWindow = TimeSpan.FromMinutes(5);

        // 補抓時往前多取一點：同時發送的訊息，送達順序可能與 CreatedAt 順序不同
        private static readonly TimeSpan CatchUpOverlap = TimeSpan.FromSeconds(5);

        // 編輯與刪除是「先查再寫」，避免互相覆蓋（例如編輯蓋掉剛完成的刪除）
        // ChannelService 封存、刪除頻道時也取這把鎖（順序固定：本鎖 → ChannelService 的鎖）
        internal static readonly Lock WriteLock = new();

        private readonly IRepository<Message> _messages;
        private readonly IRepository<ChannelMember> _members;
        private readonly IRepository<User> _users;
        private readonly IRepository<Mute> _mutes;
        private readonly IChannelService _channelService;
        private readonly IMessageRateLimiter _rateLimiter;
        private readonly IAuditLogService _auditLog;

        public MessageService(
            IRepository<Message> messages,
            IRepository<ChannelMember> members,
            IRepository<User> users,
            IRepository<Mute> mutes,
            IChannelService channelService,
            IMessageRateLimiter rateLimiter,
            IAuditLogService auditLog)
        {
            _auditLog = auditLog;
            _messages = messages;
            _members = members;
            _users = users;
            _mutes = mutes;
            _channelService = channelService;
            _rateLimiter = rateLimiter;
        }

        public MessagePage GetMessages(Guid channelId, Guid userId, Guid? beforeMessageId = null)
        {
            var channel = RequireMemberChannel(channelId, userId);
            var all = _messages
                .Find(x => x.ChannelId == channelId)
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .ToList();

            // 找不到指定訊息時顯示最新一頁
            var end = beforeMessageId is null ? -1 : all.FindIndex(x => x.Id == beforeMessageId);
            if (end < 0)
            {
                end = all.Count;
            }

            var start = Math.Max(0, end - PageSize);
            var entries = ToEntries(all.GetRange(start, end - start), channel, userId);

            return new MessagePage(entries, start > 0);
        }

        public IReadOnlyList<MessageEntry> GetMessagesSince(Guid channelId, Guid userId, DateTime? since)
        {
            var channel = RequireMemberChannel(channelId, userId);
            var missed = _messages
                .Find(x => x.ChannelId == channelId && (since is null || x.CreatedAt + CatchUpOverlap > since))
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id);

            return ToEntries(missed, channel, userId);
        }

        public MessageEntry GetMessage(Guid messageId, Guid userId)
        {
            var message = RequireMessage(messageId);
            var channel = RequireMemberChannel(message.ChannelId, userId);
            return ToEntries(new[] { message }, channel, userId)[0];
        }

        public IReadOnlyList<MessageEntry> GetMessagesByIds(
            Guid channelId, Guid userId, IReadOnlyCollection<Guid> messageIds)
        {
            var channel = RequireMemberChannel(channelId, userId);
            var wanted = messageIds.ToHashSet();
            var found = _messages.Find(x => x.ChannelId == channelId && wanted.Contains(x.Id));

            return ToEntries(found, channel, userId);
        }

        public Guid? GetPageCursor(Guid channelId, Guid userId, Guid messageId)
        {
            RequireMemberChannel(channelId, userId);
            var ids = _messages
                .Find(x => x.ChannelId == channelId)
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .Select(x => x.Id)
                .ToList();

            // 讓指定訊息落在該頁中間
            var index = ids.IndexOf(messageId);
            var end = index + PageSize / 2;
            return index < 0 || end >= ids.Count ? null : ids[end];
        }

        public IReadOnlyList<User> GetMentionCandidates(Guid channelId, Guid userId)
        {
            RequireMemberChannel(channelId, userId);
            return OtherMembers(channelId, userId);
        }

        public string? GetSendRestriction(Guid channelId, Guid userId)
        {
            var channel = RequireMemberChannel(channelId, userId);
            return FindSendBlock(channel, MuteService.ActiveUntil(_mutes, userId));
        }

        public MessageWriteResult Send(Guid channelId, Guid userId, string content)
        {
            lock (WriteLock)
            {
                var channel = RequireMemberChannel(channelId, userId);
                Require(FindSendBlock(channel, MuteService.ActiveUntil(_mutes, userId)));
                var normalized = NormalizeContent(content);

                // 限流放最後，被其他規則拒絕的嘗試不佔額度
                if (!_rateLimiter.TryAcquire(userId, out var retryAfter))
                {
                    throw new BusinessRuleException(
                        $"發送太頻繁：{MessageRateLimiter.Window.TotalSeconds:0} 秒內最多 {MessageRateLimiter.Limit} 則，" +
                        $"請在 {Math.Ceiling(retryAfter.TotalSeconds):0} 秒後再試。");
                }

                var message = new Message
                {
                    ChannelId = channelId,
                    SenderId = userId,
                    Content = normalized,
                    CreatedAt = DateTime.UtcNow,
                    MentionUserIds = MentionParser.Parse(normalized, OtherMembers(channelId, userId))
                };
                _messages.Add(message);
                return new MessageWriteResult(message, BuildNotice(channel, userId, message.MentionUserIds));
            }
        }

        public MessageWriteResult Edit(Guid messageId, Guid userId, string content)
        {
            lock (WriteLock)
            {
                var message = RequireMessage(messageId);
                var channel = RequireMemberChannel(message.ChannelId, userId);
                var utcNow = DateTime.UtcNow;
                Require(FindEditBlock(message, channel, userId, MuteService.ActiveUntil(_mutes, userId), utcNow));

                message.Content = NormalizeContent(content);
                message.EditedAt = utcNow;
                var previous = message.MentionUserIds;
                message.MentionUserIds = MentionParser.Parse(message.Content, OtherMembers(channel.Id, userId));
                Save(message);

                var added = message.MentionUserIds.Except(previous).ToList();
                return new MessageWriteResult(message, BuildNotice(channel, userId, added));
            }
        }

        public MessageWriteResult Delete(Guid messageId, Guid userId)
        {
            lock (WriteLock)
            {
                var message = RequireMessage(messageId);
                var channel = RequireMemberChannel(message.ChannelId, userId);
                var isAdmin = _users.GetById(userId)?.Role == UserRole.Admin;
                Require(FindDeleteBlock(message, channel, userId, isAdmin));

                message.IsDeleted = true;
                Save(message);

                if (message.SenderId != userId)
                {
                    RecordDeletion(message, channel, userId);
                }

                return new MessageWriteResult(message);
            }
        }

        private List<User> OtherMembers(Guid channelId, Guid userId)
        {
            var memberIds = _members.Find(x => x.ChannelId == channelId).Select(x => x.UserId).ToHashSet();
            return _users
                .Find(x => x.Id != userId && memberIds.Contains(x.Id))
                .OrderBy(x => x.UserName)
                .ToList();
        }

        private MentionNotice? BuildNotice(Channel channel, Guid senderId, IReadOnlyList<Guid> mentionedIds)
        {
            if (mentionedIds.Count == 0)
            {
                return null;
            }

            var sender = _users.GetById(senderId)?.DisplayName ?? "未知使用者";
            var place = channel.Type == ChannelType.Direct ? "私訊" : $"「{channel.Name}」";
            return new MentionNotice(mentionedIds, $"{sender} 在{place}提及了你。");
        }

        // 不寫入訊息內容：稽核頁的讀者不一定是該頻道成員
        private void RecordDeletion(Message message, Channel channel, Guid actorId)
        {
            var sender = _users.GetById(message.SenderId);
            var senderName = sender is null ? "未知使用者" : UserLabel.Of(sender);
            var place = channel.Type == ChannelType.Direct ? $"私訊（{channel.Name}）" : $"頻道「{channel.Name}」";
            _auditLog.Record(actorId, AuditActions.DeleteOthersMessage,
                $"{place}中 {senderName} 的訊息（Id {message.Id}）");
        }

        private List<MessageEntry> ToEntries(IEnumerable<Message> messages, Channel channel, Guid userId)
        {
            var users = _users.GetAll().ToDictionary(x => x.Id);
            var isAdmin = users.TryGetValue(userId, out var viewer) && viewer.Role == UserRole.Admin;
            var muteUntil = MuteService.ActiveUntil(_mutes, userId);
            var utcNow = DateTime.UtcNow;

            return messages
                .Select(x => new MessageEntry(
                    x.Id,
                    x.SenderId,
                    users.TryGetValue(x.SenderId, out var sender) ? sender.DisplayName : "未知使用者",
                    x.IsDeleted ? string.Empty : x.Content,
                    x.CreatedAt,
                    x.EditedAt is not null,
                    x.IsDeleted,
                    FindEditBlock(x, channel, userId, muteUntil, utcNow) is null,
                    FindDeleteBlock(x, channel, userId, isAdmin) is null,
                    !x.IsDeleted && x.MentionUserIds.Contains(userId)))
                .ToList();
        }

        /// <summary>R4：去除前後空白後 1～1000 字。換行統一為 \n，一個換行算一字。</summary>
        private static string NormalizeContent(string content)
        {
            var normalized = content.ReplaceLineEndings("\n").Trim();
            if (normalized.Length == 0)
            {
                throw new BusinessRuleException("訊息內容不能是空白。");
            }

            if (normalized.Length > MaxContentLength)
            {
                throw new BusinessRuleException(
                    $"訊息內容最多 {MaxContentLength} 字，目前 {normalized.Length} 字。");
            }

            return normalized;
        }

        /// <summary>R7、R8。</summary>
        private static string? FindSendBlock(Channel channel, DateTime? muteUntil)
        {
            if (channel.IsArchived)
            {
                return "頻道已封存，目前唯讀。";
            }

            return muteUntil is null ? null : MutedReason(muteUntil.Value, "發送訊息");
        }

        /// <summary>R5、R7、R8；回傳不能編輯的原因。</summary>
        private static string? FindEditBlock(
            Message message, Channel channel, Guid userId, DateTime? muteUntil, DateTime utcNow)
        {
            if (message.SenderId != userId)
            {
                return "只能編輯自己的訊息。";
            }

            if (message.IsDeleted)
            {
                return "已刪除的訊息不能編輯。";
            }

            if (channel.IsArchived)
            {
                return "頻道已封存，目前唯讀。";
            }

            if (muteUntil is not null)
            {
                return MutedReason(muteUntil.Value, "編輯訊息");
            }

            return utcNow - message.CreatedAt < EditWindow
                ? null
                : $"發送超過 {EditWindow.TotalMinutes:0} 分鐘的訊息不能編輯。";
        }

        /// <summary>R6、R8；回傳不能刪除的原因。禁言中仍可刪除。</summary>
        private static string? FindDeleteBlock(Message message, Channel channel, Guid userId, bool isAdmin)
        {
            if (message.SenderId != userId && !isAdmin)
            {
                return "只能刪除自己的訊息。";
            }

            if (message.IsDeleted)
            {
                return "此訊息已刪除。";
            }

            return channel.IsArchived ? "頻道已封存，目前唯讀。" : null;
        }

        private static string MutedReason(DateTime until, string action) =>
            $"你已被禁言至 {until.ToLocalTime():yyyy/MM/dd HH:mm}，期間不能{action}。";

        private static void Require(string? block)
        {
            if (block is not null)
            {
                throw new BusinessRuleException(block);
            }
        }

        /// <summary>讀寫訊息都必須是頻道成員（公開頻道也一樣，R1）。</summary>
        private Channel RequireMemberChannel(Guid channelId, Guid userId)
        {
            var channel = _channelService.GetAccessibleChannel(channelId, userId);
            if (_members.Find(x => x.ChannelId == channelId && x.UserId == userId).Count == 0)
            {
                throw new BusinessRuleException("加入頻道後才能讀寫訊息。");
            }

            return channel;
        }

        private Message RequireMessage(Guid messageId) =>
            _messages.GetById(messageId) ?? throw new BusinessRuleException("找不到訊息。");

        private void Save(Message message)
        {
            if (!_messages.Update(message))
            {
                throw new BusinessRuleException("找不到訊息。");
            }
        }
    }
}
