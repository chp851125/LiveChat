// 輸入 @ 時顯示頻道成員選單。選項只填入 @帳號，是否算提及由伺服器解析。
window.mentionMenu = (() => {
    // @ 前面不能緊接英數字（與伺服器一致）；@ 到游標之間是查詢字串
    const token = /(?:^|[^A-Za-z0-9_])@([^\s@]{0,20})$/;
    let sequence = 0;

    // loadCandidates：回傳 Promise<[{ userName, displayName }]>，每次開啟選單時取得一次
    function attach(textarea, loadCandidates) {
        const menu = document.createElement('div');
        menu.className = 'mention-menu list-group shadow-sm';
        menu.id = `mentionMenu${++sequence}`;
        menu.setAttribute('role', 'listbox');
        menu.setAttribute('aria-label', '提及頻道成員');
        menu.hidden = true;
        textarea.after(menu);

        let candidates = null; // 本次開啟期間的成員清單（Promise）
        let matches = [];
        let selected = 0;
        let version = 0;

        function query() {
            if (textarea.selectionStart !== textarea.selectionEnd) {
                return null;
            }

            return token.exec(textarea.value.slice(0, textarea.selectionStart))?.[1] ?? null;
        }

        function hide() {
            matches = [];
            menu.hidden = true;
            textarea.removeAttribute('aria-activedescendant');
        }

        function close() {
            version++;
            candidates = null;
            hide();
        }

        function highlight(index) {
            selected = (index + matches.length) % matches.length;
            Array.from(menu.children).forEach((option, i) => {
                option.classList.toggle('active', i === selected);
                option.setAttribute('aria-selected', String(i === selected));
            });
            const current = menu.children[selected];
            textarea.setAttribute('aria-activedescendant', current.id);
            current.scrollIntoView({ block: 'nearest' });
        }

        function choose(member) {
            const typed = query();
            if (typed === null) {
                close();
                return;
            }

            const caret = textarea.selectionStart;
            textarea.setRangeText(`@${member.userName} `, caret - typed.length - 1, caret, 'end');
            close();
            textarea.focus();
        }

        function render() {
            menu.replaceChildren(...matches.map((member, index) => {
                const option = document.createElement('button');
                option.type = 'button';
                option.id = `${menu.id}-${index}`;
                option.className = 'list-group-item list-group-item-action py-1 text-truncate';
                option.setAttribute('role', 'option');
                option.tabIndex = -1;
                option.textContent = `${member.displayName}（@${member.userName}）`;
                // 不讓輸入框失去焦點，否則選單會先被關掉
                option.addEventListener('mousedown', (event) => event.preventDefault());
                option.addEventListener('click', () => choose(member));
                return option;
            }));
            menu.hidden = false;
            highlight(0);
        }

        async function update() {
            if (query() === null) {
                close();
                return;
            }

            const current = ++version;
            candidates ??= loadCandidates();
            const members = await candidates;
            // 等待期間又有輸入或選單已關閉
            if (current !== version) {
                return;
            }

            // 取得失敗會是空清單，下次輸入時重新取得
            if (members.length === 0) {
                candidates = null;
            }

            const typed = query()?.toLowerCase();
            matches = typed === undefined ? [] : members.filter((x) =>
                x.userName.toLowerCase().startsWith(typed) || x.displayName.toLowerCase().includes(typed));
            if (matches.length === 0) {
                hide();
                return;
            }

            render();
        }

        textarea.addEventListener('input', update);
        textarea.addEventListener('click', update);
        textarea.addEventListener('blur', close);
        textarea.addEventListener('keyup', (event) => {
            if (['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) {
                update();
            }
        });
        textarea.addEventListener('keydown', (event) => {
            // 輸入法組字中的按鍵交給輸入法
            if (menu.hidden || event.isComposing) {
                return;
            }

            if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
                highlight(selected + (event.key === 'ArrowDown' ? 1 : -1));
            } else if (event.key === 'Enter' || event.key === 'Tab') {
                choose(matches[selected]);
            } else if (event.key === 'Escape') {
                close();
            } else {
                return;
            }

            event.preventDefault();
        });

        return { close };
    }

    return { attach };
})();
