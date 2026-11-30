// 登入後每一頁共用的即時連線：自動重連、線上狀態、未讀數。聊天室行為在 chat.js。
window.liveChat = (() => {
    const unavailable = '無法連線到伺服器，請確認網路後重試。';
    const retryDelays = [0, 2000, 5000];
    const maxRetryDelay = 10000;
    const restartDelay = 5000;
    const connectedHandlers = [];
    const disconnectedHandlers = [];
    const currentChannelId = document.getElementById('chatRoom')?.dataset.channelId;

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/chat')
        // 不放棄重連
        .withAutomaticReconnect({
            nextRetryDelayInMilliseconds: (context) => retryDelays[context.previousRetryCount] ?? maxRetryDelay
        })
        .build();

    const isConnected = () => connection.state === signalR.HubConnectionState.Connected;

    // 回傳 Hub 的 { succeeded, error, ... }；沒連線或呼叫失敗也轉成同一格式。
    // uncertain：呼叫已送出但沒收到結果，伺服器可能已執行
    async function invoke(method, ...args) {
        if (!isConnected()) {
            return { succeeded: false, error: unavailable };
        }

        try {
            return await connection.invoke(method, ...args);
        } catch (error) {
            console.error(error);
            return { succeeded: false, error: unavailable, uncertain: true };
        }
    }

    // ---- 未讀數與提及標記 ----
    let unreadCounts = null;
    let mentionedChannels = new Set();
    let refreshing = false;
    let refreshAgain = false;

    function renderUnread() {
        if (!unreadCounts) {
            return;
        }

        document.querySelectorAll('[data-unread-channel]').forEach((item) => {
            const id = item.dataset.unreadChannel;
            // 正在看的頻道一律不顯示
            const isViewing = id === currentChannelId && !document.hidden;
            const count = isViewing ? 0 : unreadCounts[id] ?? 0;
            item.querySelector('.mention-badge').hidden = isViewing || !mentionedChannels.has(id);
            const badge = item.querySelector('.unread-badge');
            badge.querySelector('[data-field="unreadCount"]').textContent = count > 99 ? '99+' : String(count);
            badge.hidden = count === 0;
        });
    }

    // 未讀數一律向伺服器取得（R10）；短時間多次觸發會合併
    async function refreshUnread() {
        if (!document.querySelector('[data-unread-channel]')) {
            return;
        }

        if (refreshing) {
            refreshAgain = true;
            return;
        }

        refreshing = true;
        try {
            do {
                refreshAgain = false;
                if (!isConnected()) {
                    break;
                }

                const [counts, mentions] = await Promise.all([
                    connection.invoke('GetUnreadCounts'),
                    connection.invoke('GetUnreadMentions')
                ]);
                unreadCounts = counts;
                mentionedChannels = new Set(mentions);
                renderUnread();
            } while (refreshAgain);
        } catch (error) {
            console.error(error);
        } finally {
            refreshing = false;
        }
    }

    async function markAsRead(channelId) {
        if (!isConnected()) {
            return;
        }

        try {
            await connection.invoke('MarkAsRead', channelId);
            await refreshUnread();
        } catch (error) {
            console.error(error);
        }
    }

    // ---- 線上狀態 ----
    const presenceBadges = () => document.querySelectorAll('[data-presence-user]');
    let changesDuringSync = null;

    function showPresence(userId, isOnline) {
        presenceBadges().forEach((badge) => {
            if (badge.dataset.presenceUser === userId) {
                badge.textContent = isOnline ? '線上' : '離線';
                badge.classList.toggle('text-bg-success', isOnline);
                badge.classList.toggle('text-bg-secondary', !isOnline);
                badge.hidden = false;
            }
        });
    }

    async function syncPresence() {
        if (presenceBadges().length === 0) {
            return;
        }

        // 查詢期間收到的異動，套用完快照後再套一次，避免被舊快照蓋掉
        changesDuringSync = [];
        try {
            const online = new Set(await connection.invoke('GetOnlineUsers'));
            presenceBadges().forEach((badge) => {
                showPresence(badge.dataset.presenceUser, online.has(badge.dataset.presenceUser));
            });
            changesDuringSync.forEach((change) => showPresence(...change));
        } catch (error) {
            console.error(error);
        } finally {
            changesDuringSync = null;
        }
    }

    connection.on('PresenceChanged', (userId, isOnline) => {
        changesDuringSync?.push([userId, isOnline]);
        showPresence(userId, isOnline);
    });
    connection.on('MessageChanged', () => refreshUnread());
    connection.on('ReadStateChanged', () => refreshUnread());
    document.addEventListener('visibilitychange', renderUnread);

    // ---- 提及通知 ----
    const mentionNotice = document.getElementById('mentionNotice');

    connection.on('Mentioned', (channelId, messageId, text) => {
        refreshUnread();
        // 正在看該頻道的最新訊息時，訊息本身就看得到
        const room = document.getElementById('chatRoom');
        if (channelId === currentChannelId && room.dataset.latest === 'true' && !document.hidden) {
            return;
        }

        document.getElementById('mentionNoticeText').textContent = text;
        document.getElementById('mentionNoticeLink').href =
            `/Channels/Details/${encodeURIComponent(channelId)}?message=${encodeURIComponent(messageId)}`;
        mentionNotice.hidden = false;
    });
    document.getElementById('mentionNoticeClose').addEventListener('click', () => { mentionNotice.hidden = true; });

    // ---- 管理動作通知（聊天室的停用狀態由 chat.js 處理） ----
    const notice = document.getElementById('liveNotice');

    function showNotice(message) {
        document.getElementById('liveNoticeText').textContent = message;
        notice.hidden = false;
    }

    document.getElementById('liveNoticeClose').addEventListener('click', () => { notice.hidden = true; });
    connection.on('MuteChanged', showNotice);
    connection.on('ChannelArchiveChanged', (channelId, isArchived, message) => {
        document.querySelectorAll(`[data-archived-channel="${channelId}"]`)
            .forEach((badge) => { badge.hidden = !isArchived; });
        showNotice(message);
    });

    // ---- 連線生命週期 ----
    function handleConnected() {
        syncPresence();
        refreshUnread();
        connectedHandlers.forEach((handler) => handler());
    }

    function handleDisconnected() {
        // 斷線期間不知道別人的狀態，先隱藏
        presenceBadges().forEach((badge) => { badge.hidden = true; });
        disconnectedHandlers.forEach((handler) => handler());
    }

    // 自動重連只處理「連上後中斷」；首次連線失敗與連線被關閉要自己重試
    async function start() {
        try {
            await connection.start();
        } catch (error) {
            console.error(error);
            handleDisconnected();
            setTimeout(start, restartDelay);
            return;
        }

        handleConnected();
    }

    connection.onreconnecting(handleDisconnected);
    connection.onreconnected(handleConnected);
    connection.onclose(() => {
        handleDisconnected();
        setTimeout(start, restartDelay);
    });

    // 等頁面腳本註冊完事件再連線
    document.addEventListener('DOMContentLoaded', start);

    return {
        connection,
        invoke,
        markAsRead,
        onConnected: (handler) => connectedHandlers.push(handler),
        onDisconnected: (handler) => disconnectedHandlers.push(handler)
    };
})();
