// 聊天室即時收發（Channels/Details）。規則一律由伺服器判斷，這裡只顯示回傳結果。
// 連線由 realtime.js 管理。
(() => {
    const room = document.getElementById('chatRoom');
    const channelId = room.dataset.channelId;
    const isLatestPage = room.dataset.latest === 'true';
    const list = document.getElementById('messageList');
    const pendingList = document.getElementById('pendingMessages');
    const noMessages = document.getElementById('noMessages');
    const form = document.getElementById('messageForm');
    const input = document.getElementById('messageInput');
    const restriction = document.getElementById('sendRestriction');
    const sendButton = form.querySelector('[type="submit"]');
    const connectionError = document.getElementById('chatConnectionError');
    const messageTemplate = document.getElementById('messageTemplate');
    const pendingTemplate = document.getElementById('pendingTemplate');
    const typingIndicator = document.getElementById('typingIndicator');
    const userId = room.dataset.userId;
    const { connection, invoke } = window.liveChat;

    // 用戶端間隔略大於伺服器的 2 秒，避免網路抖動讓事件被伺服器丟掉
    const typingSendInterval = 2200;
    const typingTimeout = 3000;
    const typers = new Map(); // userId → { name, timer }
    let lastTypingSentAt = 0;
    let hasUnseen = false;
    let lastReceivedAt = null; // 畫面收過的訊息中最晚的 CreatedAt
    // 需要補抓時的基準時間；undefined 代表目前沒有缺口。斷線當下固定住，之後收到的訊息不會讓基準往後移
    let catchUpSince;

    const loadMentionCandidates = async () => {
        if (connection.state !== signalR.HubConnectionState.Connected) {
            return [];
        }

        try {
            return await connection.invoke('GetMentionCandidates', channelId);
        } catch (error) {
            console.error(error);
            return [];
        }
    };

    const field = (element, name) => element.querySelector(`[data-field="${name}"]`);
    const cloneTemplate = (template) => template.content.firstElementChild.cloneNode(true);
    const isNearBottom = () => room.scrollHeight - room.scrollTop - room.clientHeight < 80;
    const scrollToBottom = () => { room.scrollTop = room.scrollHeight; };

    function showConnectionError(message) {
        connectionError.textContent = message ?? '';
        connectionError.hidden = !message;
    }

    function showError(item, message) {
        const error = field(item, 'error');
        error.textContent = message ?? '';
        error.hidden = !message;
    }

    function createItem(message) {
        const item = cloneTemplate(messageTemplate);
        item.id = `message-${message.id}`;
        item.dataset.createdAt = message.createdAt;
        field(item, 'sender').textContent = message.senderName;
        field(item, 'time').textContent = message.createdAtText;
        field(item, 'time').dateTime = message.createdAt;

        const edit = field(item, 'edit');
        const editForm = field(item, 'editForm');
        const textarea = editForm.querySelector('textarea');
        const saveButton = editForm.querySelector('button');

        window.mentionMenu.attach(textarea, loadMentionCandidates);

        // 開啟編輯框時帶入目前內容；失敗後保持開啟，保留使用者輸入
        edit.addEventListener('toggle', () => {
            if (edit.open) {
                textarea.value = field(item, 'content').textContent;
            } else {
                showError(item, null);
            }
        });

        editForm.addEventListener('submit', async (event) => {
            event.preventDefault();
            showError(item, null);
            saveButton.disabled = true;
            const result = await invoke('EditMessage', message.id, textarea.value);
            saveButton.disabled = false;
            if (result.succeeded) {
                edit.open = false;
                upsert(result.message);
            } else {
                showError(item, result.error);
            }
        });

        const deleteButton = field(item, 'delete');
        deleteButton.addEventListener('click', async () => {
            if (!window.confirm('確定要刪除這則訊息嗎？')) {
                return;
            }

            showError(item, null);
            deleteButton.disabled = true;
            const result = await invoke('DeleteMessage', message.id);
            deleteButton.disabled = false;
            if (result.succeeded) {
                upsert(result.message);
            } else {
                showError(item, result.error);
            }
        });

        return item;
    }

    function fillItem(item, message) {
        field(item, 'content').textContent = message.content;
        field(item, 'content').hidden = message.isDeleted;
        field(item, 'deleted').hidden = !message.isDeleted;
        field(item, 'edited').hidden = !message.isEdited || message.isDeleted;
        field(item, 'mentioned').hidden = !message.mentionsMe;
        item.classList.toggle('is-mentioned', message.mentionsMe);
        field(item, 'edit').hidden = !message.canEdit;
        field(item, 'delete').hidden = !message.canDelete;
        field(item, 'actions').hidden = !message.canEdit && !message.canDelete;
        if (message.isDeleted) {
            field(item, 'edit').open = false;
            showError(item, null);
        }
    }

    // 已在畫面上就原地更新（不打斷編輯中的輸入），否則依發送時間插入
    function upsert(message) {
        if (lastReceivedAt === null || message.createdAt > lastReceivedAt) {
            lastReceivedAt = message.createdAt;
        }

        let item = document.getElementById(`message-${message.id}`);
        if (item) {
            fillItem(item, message);
            return;
        }

        item = createItem(message);
        fillItem(item, message);
        const next = Array.from(list.children).find((x) => x.dataset.createdAt > message.createdAt);
        list.insertBefore(item, next ?? null);
        noMessages.hidden = true;
    }

    function markAsRead() {
        if (document.hidden) {
            hasUnseen = true;
            return;
        }

        hasUnseen = false;
        window.liveChat.markAsRead(channelId);
    }

    function renderTypers() {
        const names = Array.from(typers.values(), (x) => x.name);
        typingIndicator.textContent = names.length > 0 ? `${names.join('、')} 正在輸入…` : '';
    }

    function removeTyper(typerId) {
        clearTimeout(typers.get(typerId)?.timer);
        if (typers.delete(typerId)) {
            renderTypers();
        }
    }

    // 傳送途中斷線時，伺服器可能其實已收到：補抓到同內容的自己訊息，就移除那筆「傳送失敗」避免重複
    function dropDeliveredPending(message) {
        const normalize = (text) => text.replace(/\r\n?/g, '\n').trim();
        const pending = Array.from(pendingList.querySelectorAll('[data-uncertain="true"]'))
            .find((x) => normalize(field(x, 'content').textContent) === message.content);
        pending?.remove();
    }

    async function catchUp() {
        // 較早訊息的分頁不插入新訊息
        if (!isLatestPage || catchUpSince === undefined) {
            markAsRead();
            return;
        }

        const result = await invoke('GetMessagesSince', channelId, catchUpSince);
        if (!result.succeeded) {
            // 又斷線的話，下次重連會再補抓；仍連線中才需要提示
            if (connection.state === signalR.HubConnectionState.Connected) {
                showConnectionError(`無法補抓遺漏的訊息：${result.error} 請重新整理頁面。`);
            }

            return;
        }

        const stickToBottom = isNearBottom();
        result.messages.forEach((message) => {
            const isNew = document.getElementById(`message-${message.id}`) === null;
            upsert(message);
            if (isNew && message.senderId === userId) {
                dropDeliveredPending(message);
            }
        });
        catchUpSince = undefined;
        noMessages.hidden = list.children.length > 0 || pendingList.children.length > 0;
        markAsRead();
        if (stickToBottom) {
            scrollToBottom();
        }
    }

    connection.on('MessageChanged', async (changedChannelId, messageId) => {
        if (changedChannelId !== channelId) {
            return;
        }

        // 較早訊息的分頁只更新畫面上已有的訊息
        const isShown = document.getElementById(`message-${messageId}`) !== null;
        if (!isShown && !isLatestPage) {
            return;
        }

        const result = await invoke('GetMessage', messageId);
        if (!result.succeeded) {
            return;
        }

        const stickToBottom = isNearBottom();
        const isNew = document.getElementById(`message-${messageId}`) === null;
        upsert(result.message);
        if (isNew) {
            removeTyper(result.message.senderId);
            markAsRead();
        }

        if (stickToBottom) {
            scrollToBottom();
        }
    });

    // 較早訊息的分頁不顯示新訊息，但人仍在這個頻道，一樣標已讀
    connection.on('MessageChanged', (changedChannelId, messageId) => {
        if (changedChannelId === channelId && !isLatestPage
            && document.getElementById(`message-${messageId}`) === null) {
            markAsRead();
        }
    });

    connection.on('UserTyping', (typingChannelId, typerId, name) => {
        if (typingChannelId !== channelId || typerId === userId) {
            return;
        }

        clearTimeout(typers.get(typerId)?.timer);
        typers.set(typerId, { name, timer: setTimeout(() => removeTyper(typerId), typingTimeout) });
        renderTypers();
    });

    input.addEventListener('input', () => {
        const now = Date.now();
        if (!input.value.trim() || now - lastTypingSentAt < typingSendInterval
            || connection.state !== signalR.HubConnectionState.Connected) {
            return;
        }

        lastTypingSentAt = now;
        connection.send('Typing', channelId).catch((error) => console.error(error));
    });

    function applyRestriction(reason) {
        const restricted = Boolean(reason);
        restriction.textContent = reason ?? '';
        restriction.hidden = !restricted;
        input.disabled = restricted;
        input.placeholder = restricted ? input.dataset.disabledPlaceholder : input.dataset.enabledPlaceholder;
        sendButton.dataset.restricted = String(restricted);
        sendButton.disabled = restricted || connection.state !== signalR.HubConnectionState.Connected;
    }

    // 禁言或封存改變後，向伺服器取得能否發送，以及畫面上訊息可否編輯、刪除
    async function refreshState() {
        const shownIds = Array.from(list.children, (x) => x.id.replace('message-', ''));
        const result = await invoke('GetChannelState', channelId, shownIds);
        if (!result.succeeded) {
            return;
        }

        const stickToBottom = isNearBottom();
        applyRestriction(result.sendRestriction);
        result.messages.forEach(upsert);
        if (stickToBottom) {
            scrollToBottom();
        }
    }

    connection.on('MuteChanged', () => refreshState());
    connection.on('ChannelArchiveChanged', (changedChannelId) => {
        if (changedChannelId === channelId) {
            refreshState();
        }
    });

    window.liveChat.onDisconnected(() => {
        if (catchUpSince === undefined) {
            catchUpSince = lastReceivedAt;
        }

        Array.from(typers.keys()).forEach(removeTyper);
        showConnectionError('即時連線已中斷，正在重新連線…');
    });

    window.liveChat.onConnected(() => {
        showConnectionError(null);
        sendButton.disabled = sendButton.dataset.restricted === 'true';
        // 斷線期間可能錯過禁言或封存通知
        refreshState();
        catchUp();
    });

    async function sendPending(item, content) {
        field(item, 'failure').hidden = true;
        field(item, 'status').hidden = false;
        item.classList.remove('is-failed');
        delete item.dataset.uncertain;

        const result = await invoke('SendMessage', channelId, content);
        // 重連補抓已確認送達並移除了這筆
        if (!item.isConnected) {
            return;
        }

        if (!result.succeeded) {
            item.dataset.uncertain = String(result.uncertain === true);
            field(item, 'status').hidden = true;
            field(item, 'failure').hidden = false;
            showError(item, `傳送失敗：${result.error}`);
            item.classList.add('is-failed');
            scrollToBottom();
            return;
        }

        item.remove();
        if (!isLatestPage) {
            window.location.assign(room.dataset.latestUrl);
            return;
        }

        upsert(result.message);
        scrollToBottom();
    }

    form.addEventListener('submit', (event) => {
        event.preventDefault();
        const content = input.value;
        const item = cloneTemplate(pendingTemplate);
        field(item, 'content').textContent = content;
        field(item, 'retry').addEventListener('click', () => sendPending(item, content));
        field(item, 'restore').addEventListener('click', () => {
            input.value = input.value ? `${content}\n${input.value}` : content;
            item.remove();
            noMessages.hidden = list.children.length > 0 || pendingList.children.length > 0;
            input.focus();
        });

        pendingList.appendChild(item);
        noMessages.hidden = true;
        input.value = '';
        input.focus();
        scrollToBottom();
        sendPending(item, content);
    });

    document.addEventListener('visibilitychange', () => {
        if (!document.hidden && hasUnseen) {
            markAsRead();
        }
    });

    // 從搜尋結果或提及通知進入時，捲到該則訊息；找不到就停在底部
    function showInitialPosition() {
        const focusId = room.dataset.focusMessage;
        const target = focusId ? document.getElementById(`message-${focusId}`) : null;
        if (!target) {
            scrollToBottom();
            return;
        }

        target.classList.add('is-focused');
        const offset = target.getBoundingClientRect().top - room.getBoundingClientRect().top;
        room.scrollTop += offset - Math.max(0, (room.clientHeight - target.offsetHeight) / 2);
        room.scrollIntoView({ block: 'nearest' });
    }

    window.mentionMenu.attach(input, loadMentionCandidates);
    JSON.parse(document.getElementById('initialMessages').textContent).forEach(upsert);
    showInitialPosition();
    // 頁面產生後到連線建立前的訊息，也靠第一次連線後的補抓取得
    catchUpSince = lastReceivedAt;
})();
