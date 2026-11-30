using LiveChat.Controllers;
using LiveChat.Services;
using LiveChat.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Hubs
{
    /// <summary>聊天室即時收發與線上狀態。規則全部在 Service，這裡只呼叫與回應。</summary>
    [Authorize]
    public class ChatHub : Hub<IChatClient>
    {
        private readonly IMessageService _messageService;
        private readonly IReadMarkerService _readMarkerService;
        private readonly ChatGroupSynchronizer _groups;

        private readonly IConnectionTracker _connections;
        private readonly ITypingThrottle _typingThrottle;
        private readonly PresenceBroadcaster _presence;

        public ChatHub(
            IMessageService messageService,
            IReadMarkerService readMarkerService,
            ChatGroupSynchronizer groups,
            IConnectionTracker connections,
            ITypingThrottle typingThrottle,
            PresenceBroadcaster presence)
        {
            _connections = connections;
            _typingThrottle = typingThrottle;
            _presence = presence;
            _messageService = messageService;
            _readMarkerService = readMarkerService;
            _groups = groups;
        }

        private Guid UserId => Context.User!.GetUserId();

        public override async Task OnConnectedAsync()
        {
            if (await _groups.ConnectAsync(UserId, Context.ConnectionId))
            {
                await _presence.AnnounceAsync(UserId);
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (await _groups.DisconnectAsync(UserId, Context.ConnectionId))
            {
                await _presence.AnnounceAsync(UserId);
            }

            await base.OnDisconnectedAsync(exception);
        }

        public Task<ChatResultViewModel> SendMessage(Guid channelId, string? content) =>
            ChangeMessage(() => _messageService.Send(channelId, UserId, content ?? string.Empty));

        public Task<ChatResultViewModel> EditMessage(Guid messageId, string? content) =>
            ChangeMessage(() => _messageService.Edit(messageId, UserId, content ?? string.Empty));

        public Task<ChatResultViewModel> DeleteMessage(Guid messageId) =>
            ChangeMessage(() => _messageService.Delete(messageId, UserId));

        /// <summary>@提及選單的成員清單。非成員回傳空清單。</summary>
        public IReadOnlyList<MentionCandidateViewModel> GetMentionCandidates(Guid channelId)
        {
            try
            {
                return _messageService.GetMentionCandidates(channelId, UserId)
                    .Select(MentionCandidateViewModel.From)
                    .ToList();
            }
            catch (BusinessRuleException)
            {
                return Array.Empty<MentionCandidateViewModel>();
            }
        }

        /// <summary>取得呼叫者眼中的一則訊息（僅限頻道成員）。</summary>
        public ChatResultViewModel GetMessage(Guid messageId)
        {
            try
            {
                return ChatResultViewModel.Success(_messageService.GetMessage(messageId, UserId));
            }
            catch (BusinessRuleException ex)
            {
                return ChatResultViewModel.Failure(ex.Message);
            }
        }

        /// <summary>補抓 since（最後收到的訊息時間）之後的訊息；null 代表一則都沒收過。僅限成員。</summary>
        public ChatCatchUpViewModel GetMessagesSince(Guid channelId, DateTime? since)
        {
            try
            {
                return ChatCatchUpViewModel.Success(_messageService.GetMessagesSince(channelId, UserId, since));
            }
            catch (BusinessRuleException ex)
            {
                return ChatCatchUpViewModel.Failure(ex.Message);
            }
        }

        /// <summary>禁言或封存狀態改變後，取得呼叫者能否發送，以及畫面上訊息的最新權限。僅限成員。</summary>
        public ChatRoomStateViewModel GetChannelState(Guid channelId, Guid[]? messageIds)
        {
            try
            {
                return ChatRoomStateViewModel.Success(
                    _messageService.GetSendRestriction(channelId, UserId),
                    _messageService.GetMessagesByIds(channelId, UserId, messageIds ?? Array.Empty<Guid>()));
            }
            catch (BusinessRuleException ex)
            {
                return ChatRoomStateViewModel.Failure(ex.Message);
            }
        }

        /// <summary>聊天室開著時更新已讀時間（R10），並通知自己的其他連線。非成員不動作。</summary>
        public async Task MarkAsRead(Guid channelId)
        {
            _readMarkerService.MarkAsRead(channelId, UserId);

            var others = _connections.GetConnectionIds(UserId).Where(x => x != Context.ConnectionId).ToList();
            await Clients.Clients(others).ReadStateChanged(channelId);
        }

        /// <summary>呼叫者加入的每個頻道的未讀數。</summary>
        public IReadOnlyDictionary<Guid, int> GetUnreadCounts() => _readMarkerService.GetUnreadCounts(UserId);

        /// <summary>有「提及呼叫者的未讀訊息」的頻道。</summary>
        public IReadOnlyCollection<Guid> GetUnreadMentions() => _readMarkerService.GetUnreadMentionChannels(UserId);

        public IReadOnlyList<Guid> GetOnlineUsers() => _connections.GetOnlineUserIds();

        /// <summary>通知頻道內其他人「正在輸入」。不能在該頻道發送訊息的人不通知。</summary>
        public async Task Typing(Guid channelId)
        {
            if (!_typingThrottle.TryAcquire(UserId))
            {
                return;
            }

            try
            {
                if (_messageService.GetSendRestriction(channelId, UserId) is not null)
                {
                    return;
                }
            }
            catch (BusinessRuleException)
            {
                // 非成員或無權限：靜默忽略
                return;
            }

            // 排除自己的所有連線，其他分頁也不顯示自己
            await Clients
                .GroupExcept(ChatGroupSynchronizer.GroupName(channelId), _connections.GetConnectionIds(UserId))
                .UserTyping(channelId, UserId, Context.User!.Identity!.Name!);
        }

        // 成功：回傳結果給發送者，並通知頻道內的其他連線與被提及的人；違反規則：只回錯誤給發送者
        private async Task<ChatResultViewModel> ChangeMessage(Func<MessageWriteResult> change)
        {
            MessageWriteResult result;
            try
            {
                result = change();
            }
            catch (BusinessRuleException ex)
            {
                return ChatResultViewModel.Failure(ex.Message);
            }

            var message = result.Message;
            await Clients
                .GroupExcept(ChatGroupSynchronizer.GroupName(message.ChannelId), Context.ConnectionId)
                .MessageChanged(message.ChannelId, message.Id);

            if (result.Mention is { } mention)
            {
                // 送到對方的所有連線，不論對方正在看哪一頁
                var targets = mention.UserIds.SelectMany(_connections.GetConnectionIds).ToList();
                await Clients.Clients(targets).Mentioned(message.ChannelId, message.Id, mention.Text);
            }

            return GetMessage(message.Id);
        }
    }
}
