using LiveChat.Models;
using LiveChat.Services;
using LiveChat.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LiveChat.Controllers
{
    /// <summary>管理頁。非 Admin 一律回 403。</summary>
    [Authorize(Roles = nameof(UserRole.Admin))]
    public class AdminController : Controller
    {
        private readonly IMuteService _muteService;
        private readonly IChannelService _channelService;
        private readonly IAuditLogService _auditLogService;

        public AdminController(
            IMuteService muteService,
            IChannelService channelService,
            IAuditLogService auditLogService)
        {
            _muteService = muteService;
            _channelService = channelService;
            _auditLogService = auditLogService;
        }

        [HttpGet]
        public IActionResult Index() => RedirectToAction(nameof(Users));

        [HttpGet]
        public IActionResult Users() => View(_muteService.GetUserStatuses(User.GetUserId()));

        [HttpPost]
        public Task<IActionResult> Mute(Guid userId, MuteDuration? duration) =>
            Execute(
                () => _muteService.MuteAsync(User.GetUserId(), userId,
                    duration ?? throw new BusinessRuleException("請選擇禁言時長。")),
                "已禁言。", nameof(Users));

        [HttpPost]
        public Task<IActionResult> Unmute(Guid userId) =>
            Execute(() => _muteService.UnmuteAsync(User.GetUserId(), userId), "已解除禁言。", nameof(Users));

        [HttpGet]
        public IActionResult Channels() => View(_channelService.GetModerationList(User.GetUserId()));

        [HttpPost]
        public Task<IActionResult> Archive(Guid id) =>
            Execute(() => _channelService.SetArchivedAsync(id, User.GetUserId(), true),
                "已封存頻道。", nameof(Channels));

        [HttpPost]
        public Task<IActionResult> Unarchive(Guid id) =>
            Execute(() => _channelService.SetArchivedAsync(id, User.GetUserId(), false),
                "已解除封存。", nameof(Channels));

        [HttpPost]
        public Task<IActionResult> DeleteChannel(Guid id) =>
            Execute(
                () =>
                {
                    _channelService.DeleteEmpty(id, User.GetUserId());
                    return Task.CompletedTask;
                },
                "已刪除頻道。", nameof(Channels));

        // 查詢參數不用 action：那是路由保留字
        [HttpGet]
        public IActionResult AuditLogs(Guid? actorUserId, string? actionName)
        {
            var userId = User.GetUserId();
            return View(new AuditLogsViewModel
            {
                Entries = _auditLogService.GetEntries(userId, actorUserId, actionName),
                Actors = _auditLogService.GetActors(userId),
                ActorUserId = actorUserId,
                ActionName = actionName
            });
        }

        private async Task<IActionResult> Execute(Func<Task> action, string successMessage, string nextAction)
        {
            try
            {
                await action();
                TempData["StatusMessage"] = successMessage;
            }
            catch (BusinessRuleException ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }

            return RedirectToAction(nextAction);
        }
    }
}
