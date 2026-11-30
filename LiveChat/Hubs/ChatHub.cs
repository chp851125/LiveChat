using LiveChat.Controllers;
using LiveChat.Models;
using LiveChat.Services;
using LiveChat.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LiveChat.Hubs
{
    /// <summary>聊天室即時收發。訊息規則全部在 MessageService，這裡只呼叫與回應。</summary>
    [Authorize]
    public class ChatHub : Hub<IChatClient>
    {
        private readonly IMessageService _messageService;
        private readonly IReadMarkerService _readMarkerService;
        private readonly ChatGroupSynchronizer _groups;

        public ChatHub(
            IMessageService messageService,
            IReadMarkerService readMarkerService,
            ChatGroupSynchronizer groups)
        {
            _messageService = messageService;
            _readMarkerService = readMarkerService;
            _groups = groups;
        }

        private Guid UserId => Context.User!.GetUserId();

        public override async Task OnConnectedAsync()
        {
            await _groups.ConnectAsync(UserId, Context.ConnectionId);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await _groups.DisconnectAsync(UserId, Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }

        public Task<ChatResultViewModel> SendMessage(Guid channelId, string? content) =>
            ChangeMessage(() => _messageService.Send(channelId, UserId, content ?? string.Empty));

        public Task<ChatResultViewModel> EditMessage(Guid messageId, string? content) =>
            ChangeMessage(() => _messageService.Edit(messageId, UserId, content ?? string.Empty));

        public Task<ChatResultViewModel> DeleteMessage(Guid messageId) =>
            ChangeMessage(() => _messageService.Delete(messageId, UserId));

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

        /// <summary>聊天室開著時收到新訊息，更新已讀時間（R10）。非成員不動作。</summary>
        public void MarkAsRead(Guid channelId) => _readMarkerService.MarkAsRead(channelId, UserId);

        // 成功：回傳結果給發送者，並通知頻道內的其他連線；違反規則：只回錯誤給發送者
        private async Task<ChatResultViewModel> ChangeMessage(Func<Message> change)
        {
            Message message;
            try
            {
                message = change();
            }
            catch (BusinessRuleException ex)
            {
                return ChatResultViewModel.Failure(ex.Message);
            }

            await Clients
                .GroupExcept(ChatGroupSynchronizer.GroupName(message.ChannelId), Context.ConnectionId)
                .MessageChanged(message.ChannelId, message.Id);

            return GetMessage(message.Id);
        }
    }
}
