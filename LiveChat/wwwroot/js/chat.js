// 聊天室即時收發（Channels/Details）。規則一律由伺服器判斷，這裡只顯示回傳結果。
(() => {
    const room = document.getElementById('chatRoom');
    const channelId = room.dataset.channelId;
    const isLatestPage = room.dataset.latest === 'true';
    const list = document.getElementById('messageList');
    const pendingList = document.getElementById('pendingMessages');
    const noMessages = document.getElementById('noMessages');
    const form = document.getElementById('messageForm');
    const input = document.getElementById('messageInput');
    const sendButton = form.querySelector('[type="submit"]');
    const connectionError = document.getElementById('chatConnectionError');
    const messageTemplate = document.getElementById('messageTemplate');
    const pendingTemplate = document.getElementById('pendingTemplate');
    const unavailable = '無法連線到伺服器，請確認網路後重試。';

    const connection = new signalR.HubConnectionBuilder().withUrl('/hubs/chat').build();
    let starting = null;
    let hasUnseen = false;

    const field = (element, name) => element.querySelector(`[data-field="${name}"]`);
    const cloneTemplate = (template) => template.content.firstElementChild.cloneNode(true);
    const isNearBottom = () => room.scrollHeight - room.scrollTop - room.clientHeight < 80;
    const scrollToBottom = () => { room.scrollTop = room.scrollHeight; };

    function showConnectionError(message) {
        connectionError.textContent = message ?? '';
        connectionError.hidden = !message;
    }

    function ensureConnected() {
        if (connection.state === signalR.HubConnectionState.Connected) {
            return Promise.resolve();
        }

        starting ??= connection.start()
            // 本階段不補抓訊息：手動重試重新連上後，仍要提醒重新整理
            .then(() => {
                if (!connectionError.hidden) {
                    showConnectionError('已重新連線，但斷線期間的訊息不會自動補上，請重新整理頁面。');
                }
            })
            .finally(() => { starting = null; });
        return starting;
    }

    // 回傳 Hub 的 { succeeded, error, message }；連線或伺服器錯誤也轉成同一格式
    async function invoke(method, ...args) {
        try {
            await ensureConnected();
            return await connection.invoke(method, ...args);
        } catch (error) {
            console.error(error);
            return { succeeded: false, error: unavailable };
        }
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
        connection.invoke('MarkAsRead', channelId).catch((error) => console.error(error));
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
            markAsRead();
        }

        if (stickToBottom) {
            scrollToBottom();
        }
    });

    connection.onclose(() => {
        showConnectionError('即時連線已中斷，期間的新訊息不會顯示，請重新整理頁面。');
    });

    async function sendPending(item, content) {
        field(item, 'failure').hidden = true;
        field(item, 'status').hidden = false;
        item.classList.remove('is-failed');

        const result = await invoke('SendMessage', channelId, content);
        if (!result.succeeded) {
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

    JSON.parse(document.getElementById('initialMessages').textContent).forEach(upsert);
    scrollToBottom();

    ensureConnected()
        .then(() => { sendButton.disabled = sendButton.dataset.restricted === 'true'; })
        .catch((error) => {
            console.error(error);
            showConnectionError('無法建立即時連線，請重新整理頁面。');
        });
})();
