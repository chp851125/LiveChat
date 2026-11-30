# CONVENTIONS — LiveChat

命名與結構規則。每階段結尾更新；要改規則，先改本文件再改程式。

## 資料夾（位於 `LiveChat/`）

| 資料夾 | 內容 |
| --- | --- |
| `Controllers/` | MVC Controller |
| `Services/` | 商業規則 |
| `Repositories/` | 資料存取 |
| `Models/` | 實體與列舉 |
| `ViewModels/` | 畫面用模型 |
| `ViewComponents/` | View Component |
| `DevTools/` | 僅 Development 使用的工具（測試資料產生、驗證、重置） |
| `Hubs/` | SignalR Hub |
| `Views/` | Razor 畫面 |
| `SeedData/` | 初始 JSON（進版控） |
| `App_Data/` | 執行期資料（首次啟動產生，不進版控） |

尚無內容的資料夾，等有檔案時再建立。
範本原有的 `Models/ErrorViewModel.cs` 維持原位；之後新增的畫面用模型一律放 `ViewModels/`。
`App_Data/` 已在 `.gitignore` 排除，並在 `LiveChat.csproj` 排除於建置與發佈輸出之外。

## 分層規則

- Service 介面 `IXxxService`，實作 `XxxService`，放 `Services/`。
- 規則一律寫在 Service，Controller 與 Hub 只負責呼叫與回應。Service 不相依 `Hubs/`；需要通知 Hub 時在 `Services/` 定義介面，由 `Hubs/` 實作。
- 錯誤訊息用繁體中文，統一由 Service 丟出 `BusinessRuleException`（含訊息）。
- 所有時間存 UTC，顯示時才轉本地。
- `BusinessRuleException` 位於 `Services/`；Controller 接住後把 `Message` 顯示給使用者。

## 程式風格

- namespace 對應資料夾（`LiveChat.Models`、`LiveChat.Repositories`），沿用範本的區塊式 `namespace X { }`。
- DI 在 `Program.cs` 註冊；Service 註冊在「Service 註冊區」。

## 資料模型（`Models/`）

- 每個實體一個檔案，實作 `IEntity`（`Guid Id`）。
- 外鍵命名 `XxxId`（`Guid`）；時間欄位型別 `DateTime`，程式內一律用 `DateTime.UtcNow`。
- 實體：`User`、`Channel`、`ChannelMember`、`Message`、`ReadMarker`、`Mute`、`AuditLog`。
- 列舉：`UserRole`（`Admin` / `Member`）、`ChannelType`（`Public` / `Private` / `Direct`）。

## 資料層（`Repositories/`）

- `IRepository<T>`：`GetAll`、`GetById`、`Add`、`Update`、`Delete`、`Find(predicate)`，皆為同步方法。
  - `ReplaceAll`：整批覆蓋，目前供重置測試資料使用。
  - `Add`：`Id` 為 `Guid.Empty` 時自動產生；`Id` 重複丟 `InvalidOperationException`。
  - `Update`、`Delete`：找不到回傳 `false`。
  - 每次讀取都回傳新物件，修改後要呼叫 `Update` 才會寫入。
- `JsonFileRepository<T>`：以 Singleton 註冊；每個 JSON 檔一把 `SemaphoreSlim`，讀寫都鎖；先寫 `.tmp` 再覆蓋。
  - 單次方法呼叫是執行緒安全的；「先查再寫」這類多步驟規則（例如 R3、R9），由 Service 自行加鎖。
  - 僅支援單一程序存取同一份 `App_Data/`。
- `JsonDataFile`：檔名規則、JSON 格式與讀寫的唯一來源；本身不上鎖。執行期資料一律經 `IRepository<T>`，不直接呼叫它寫 `App_Data/`。
- 檔名：實體名稱轉 camelCase 加 `s`（`User` → `users.json`、`ChannelMember` → `channelMembers.json`）。
- `SeedDataInitializer`：啟動時把 `App_Data/` 缺少的檔案從 `SeedData/` 複製過去，既有檔案不覆蓋。
- 新增實體時，要同時新增對應的 `SeedData/xxx.json`。

## JSON 格式

- 屬性名稱 camelCase；列舉存字串；中文不跳脫。
- 時間用 ISO 8601 並帶 `Z`（例：`2026-01-01T08:00:00Z`），手寫 SeedData 時也一樣。

## 登入與授權

- Cookie 驗證；Mock 帳號共用密碼定義在 `AuthService`，並記載於 README。沒有註冊功能。
- Fallback Policy 要求所有端點登入；免登入的端點要明確標 `[AllowAnonymous]`。
- Claims：`NameIdentifier` = 使用者 Id、`Name` = DisplayName、`Role` = `Admin` / `Member`。
- 建立 `ClaimsPrincipal` 一律用 `IAuthService.CreatePrincipal`。
- 全域啟用 `AutoValidateAntiforgeryTokenAttribute`；POST 表單用 form tag helper 產生權杖。
- 權限不足（已登入）一律回 403 純文字，不導向其他頁面（`Program.cs` 的 `OnRedirectToAccessDenied`）；未登入仍導向登入頁。

## 管理功能（`AdminController`）

- 管理頁路徑 `/Admin/...`，整個 Controller 標 `[Authorize(Roles = nameof(UserRole.Admin))]`；管理用的 Service 方法另以 `RequireAdmin(actorId)`（`AdminGuard`）再檢查一次。
- 需求未明訂、已確認的規則：
  - 只能禁言 Member；解除禁言不限對象（含測試資料中被禁言的 Admin）。
  - 禁言中再次禁言：以新的期限取代進行中的紀錄，已到期的紀錄保留。
  - 管理頻道範圍是全部公開與私人頻道（不論是否加入，只顯示成員數與訊息數），不含私訊。
  - 空頻道＝沒有任何訊息（含軟刪除）且成員最多只有建立者；封存與否都可刪。刪除時一併移除成員與已讀標記。
  - 刪除空頻道也寫稽核紀錄。
- 禁言規則集中在 `IMuteService`；判斷是否禁言中一律用 `MuteService.ActiveUntil`。時長為列舉 `MuteDuration`。
- 封存、解除封存、刪除頻道在 `ChannelService`，同時持有 `MessageService.WriteLock`（順序固定：訊息鎖 → 頻道鎖）。
- 稽核紀錄只經 `IAuditLogService.Record` 寫入，由 Service 在動作成功後呼叫；`Action` 用 `AuditActions` 的常數，新增動作要同時補顯示名稱。
- `TargetDescription` 不寫訊息內容（讀者不一定是頻道成員），也不寫時間。
- 管理動作的即時通知介面 `IModerationNotifier`，由 `Hubs/ModerationBroadcaster`（Singleton）實作。
- 使用者寫法「顯示名稱（帳號）」用 `UserLabel.Of`。

## 頻道規則（`ChannelService`）

- 需求未明訂、已確認的規則：
  - 名稱去前後空白後 1～50 字（`ChannelService.MaxNameLength`）；只有公開頻道之間不分大小寫不可重名（含已封存）。
  - 已封存頻道不能加入、離開、邀請、移除；仍列在「我加入的頻道」，不列入可加入清單。
  - 私人頻道成員不能自行退出；建立者不能被移除。
- 私訊 `Channel.Name` 存 `帳號, 帳號`，畫面一律顯示對方的 DisplayName；不能和自己私訊。
- 讀取頻道內容前一律呼叫 `GetAccessibleChannel`（公開頻道任何人可取得，私人與私訊限成員）。訊息內容另需確認是成員（R1）。
- `ChannelAccessDeniedException`（繼承 `BusinessRuleException`）：不存在與無權限用同一訊息；Controller 一律導回頻道清單。
- 多步驟寫入規則共用 `ChannelService` 的靜態鎖；異動 `Channel` / `ChannelMember` 要經由此 Service。

## 訊息規則（`MessageService`、`ReadMarkerService`）

- 發送、編輯、刪除（R4～R9）一律呼叫 `IMessageService`；Controller 與 Hub 不得重寫或預先判斷規則。
- 需求未明訂、已確認的規則：
  - 讀取、發送、編輯、刪除都要求操作者目前是頻道成員，Admin 也一樣。
  - 封存頻道完全唯讀，包含刪除。
  - 禁言中不可發送、不可編輯，但可刪除（依 R6 的權限）。
  - 未讀數不計入已刪除訊息；沒有 `ReadMarker` 的頻道，別人的訊息全部算未讀。
- R4：換行先統一為 `\n` 再去前後空白，一個換行算一字；長度以 `string.Length` 計（部分表情符號算 2 字以上）。
- R5：發送未滿 5 分鐘（`MessageService.EditWindow`）才可編輯。
- R9：`IMessageRateLimiter`（Singleton，記憶體滑動視窗，重啟歸零）；通過其他檢查的發送才佔額度，跨頻道合併計算，不含編輯與刪除。
- 畫面是否顯示編輯、刪除、停用原因，取自 `MessagePage` / `MessageEntry` / `GetSendRestriction`，View 不自行判斷。
- `MessageEntry` 已刪除時 `Content` 為空字串；刪除是軟刪除，JSON 保留原內容。
- 分頁：每頁 `MessageService.PageSize`（50）則，游標為訊息 Id（網址 `?before=`）。
- 未讀判定唯一來源：`ReadMarkerService.IsUnread`；進入聊天室（成員）呼叫 `MarkAsRead`。
- 異動 `Message` 經由 `MessageService`、異動 `ReadMarker` 經由 `ReadMarkerService`（各自的靜態鎖）。
- `Send`、`Edit`、`Delete` 回傳 `MessageWriteResult`（`Message`、需要通知時的 `Mention`）。

## @提及

- 需求未明訂、已確認的規則：
  - 發送與編輯都解析 `@帳號` 寫入 `MentionUserIds`，只認目前的頻道成員，不含自己；編輯只通知新增的人。
  - 提及標記＝該頻道有「提及我的未讀訊息」（`GetUnreadMentionChannels`，未讀判定同 R10），讀過即消失；因此編輯舊的已讀訊息加上提及只有即時通知，沒有標記。
- 解析唯一來源 `MentionParser`：不分大小寫；`@` 前面緊接英數字或底線（例如電子郵件）不算，後面可直接接中文。
- 輸入選單 `wwwroot/js/mention.js`（`window.mentionMenu.attach(textarea, loadCandidates)`），輸入框與編輯框共用；成員清單向 `GetMentionCandidates` 取得，不寫在頁面上。
- 通知文字由 `MessageService` 產生且不含訊息內容；`ChatHub` 送 `Mentioned` 到對方所有連線，`realtime.js` 顯示在 `#mentionNotice`（正在看該頻道最新頁時不顯示）。離線期間的通知不補送。
- 清單項目放 `_MentionBadge`（放在 `_UnreadBadge` 前；`data-unread-channel` 內兩者都要有）。聊天室中提及自己的訊息以 `.is-mentioned` 與「提及你」標示。

## 訊息搜尋

- `IMessageSearchService` / `SearchController`（`GET /Search?q=`）。
- 需求未明訂、已確認的規則：範圍是目前是成員的頻道與私訊（含已封存），不含已刪除訊息，Admin 也一樣。
- 比對訊息內容、不分大小寫；關鍵字去前後空白後 1～100 字；新到舊最多 50 筆（`MaxResults`）。
- 摘要切成 `TextSegment`，符合處用 `<mark>`；組 HTML 時文字一律編碼。
- 跳到訊息的網址 `/Channels/Details/{頻道Id}?message={訊息Id}`（搜尋結果與提及通知共用）：分頁游標由 `GetPageCursor` 決定，頁面以 `data-focus-message` 捲動並加 `.is-focused`。

## 錯誤頁與空狀態

- 未處理例外（非 Development）與沒有內容的錯誤狀態都重新執行到 `Home/Error`（`statusCode` 查詢參數）；403 維持純文字。
- 清單沒有資料時顯示 `<p class="text-muted">` 說明，可以行動時附上下一步。
- 範本的 Privacy 頁已移除。

## 即時通訊（`Hubs/`）

- `ChatHub`（路徑 `/hubs/chat`，需登入，沿用 Cookie）是全站唯一的 Hub，也是訊息發送、編輯、刪除的唯一入口，沒有對應的 POST 端點。
- Hub 方法：`SendMessage`、`EditMessage`、`DeleteMessage`、`GetMessage`、`GetMessagesSince`、`MarkAsRead`、`GetUnreadCounts`、`GetUnreadMentions`、`GetMentionCandidates`、`GetOnlineUsers`、`Typing`、`GetChannelState`（回 `ChatRoomStateViewModel`：`SendRestriction` 與畫面上訊息的最新權限）。回傳訊息結果的方法回 `ChatResultViewModel`（`Succeeded`、`Error`、`Message`），補抓回 `ChatCatchUpViewModel`（`Succeeded`、`Error`、`Messages`）；接住 `BusinessRuleException` 回給呼叫者，不丟 `HubException`。
- 伺服器事件定義在 `IChatClient`。`MessageChanged(channelId, messageId)` 只帶 Id（新增、編輯、刪除共用），收到的人呼叫 `GetMessage` 取得自己眼中的內容與權限；不把訊息內容或權限廣播給整個 Group。
- 廣播對象是頻道 Group 扣掉發送者連線；發送者由方法回傳值更新畫面。
- Group 名稱用 `ChatGroupSynchronizer.GroupName`（`channel-{id}`）；加入與移除只由 `ChatGroupSynchronizer`（Singleton）處理。
- `ChannelService` 寫入 `ChannelMember` 一律經 `AddMember` / `RemoveMember`，它們呼叫 `IChannelMembershipNotifier` 同步 Group。
- 連線清單存在記憶體，僅支援單一程序。直接改資料檔（含重置測試資料）不會同步已開啟連線的 Group，重新整理頁面即可。
- 單則傳入上限 128KB（`Program.cs`）；超過會斷線。
- 提及事件：`Mentioned(channelId, messageId, text)`（被提及者的所有連線）。
- 其他事件：`UserTyping`（排除輸入者的所有連線）、`PresenceChanged`（全部連線）、`ReadStateChanged`（自己的其他連線）。
- 管理事件：`MuteChanged(notice)`（當事人的所有連線）、`ChannelArchiveChanged(channelId, isArchived, notice)`（頻道 Group）。通知文字由 Service 產生，`realtime.js` 顯示在 `#liveNotice`；`chat.js` 收到後與每次連線成功時呼叫 `GetChannelState` 更新輸入框與按鈕。禁言到期沒有事件，需重新整理或重連才恢復。
- 線上狀態唯一來源：`IConnectionTracker`（Singleton，記憶體，不寫 JSON）；同一人所有連線中斷才算離線，沒有緩衝時間（換頁時可能短暫閃一下離線）。連線的加入與移除只由 `ChatGroupSynchronizer` 呼叫；狀態改變時由 `PresenceBroadcaster` 廣播。
- 正在輸入：`ITypingThrottle`（Singleton）限制同一人 2 秒一次（跨分頁、頻道合併計算）；非成員或不能發送的人不廣播。用戶端送出間隔 2.2 秒，收到後 3 秒沒有新事件或收到該人的新訊息即消失。
- 補抓：`IMessageService.GetMessagesSince` 回傳基準時間（往前重疊 5 秒）之後的訊息，用戶端依 Id 去重。只補新訊息；斷線期間舊訊息的編輯、刪除要重新整理才會更新。
- 前端套件：`@microsoft/signalr` 10.0.11，放 `wwwroot/lib/signalr/`（進版控，不用 CDN）。

## 畫面

- 聊天室是 `Channels/Details`，收發走 SignalR（`wwwroot/js/chat.js`）；需要 JavaScript。
- 連線只由 `wwwroot/js/realtime.js` 建立（登入後每一頁載入），頁面腳本經 `window.liveChat`（`connection`、`invoke`、`markAsRead`、`onConnected`、`onDisconnected`）使用，不另建連線。
- 即時未讀數：清單項目標 `data-unread-channel="頻道Id"` 並放 `_UnreadBadge`；數字一律向伺服器取得，前端不自行累加。清單上沒有的新頻道（例如剛建立的私訊）要重新整理才出現。
- 線上狀態標籤：放 `<span class="badge" data-presence-user="使用者Id" hidden>`（目前用於成員頁）。
- 訊息畫面只有一套：`_MessageList` 的 `<template>` 由 `chat.js` 填入，頁面初始資料（JSON）與即時更新共用 `ChatMessageViewModel`。使用者內容只用 `textContent` 寫入。
- 腳本操作的元素：訊息範本內用 `data-field="xxx"`，頁面上唯一的元素用 camelCase 的 `id`。顯示或隱藏用 `hidden` 屬性。
- 發送中的訊息放 `#pendingMessages`：「傳送中…」→ 成功移到清單；失敗顯示原因、「重試」、「移回輸入框」。編輯、刪除失敗的原因顯示在該則訊息下方。
- 較早訊息分頁（`?before=`）只更新畫面上已有的訊息；在該頁發送成功後回到最新頁。
- 聊天室開著且分頁可見時，收到新訊息（含較早訊息分頁）呼叫 `MarkAsRead`。
- 斷線自動重連（不放棄）；聊天室顯示 `#chatConnectionError`，重連後以斷線時「最後收到的訊息時間」補抓。傳送途中斷線的訊息若補抓到同內容，移除「傳送失敗」項目。
- 聊天室元件：`_MessageList`、`_MessageComposer`、View Component `ChannelSidebar`；手機版（小於 `md`）清單收進 `#channelDrawer`（Bootstrap `offcanvas-md`）。
- 未讀數標籤用 `_UnreadBadge`（0 時輸出但隱藏，超過 99 顯示 `99+`）。
- 首頁 `Home/Index` 導向頻道清單 `Channels/Index`。
- 提示訊息：Controller 寫 `TempData["StatusMessage"]`（成功）或 `TempData["ErrorMessage"]`（失敗），由版面的 `_StatusMessages` 顯示。
- 共用 Partial `_Xxx.cshtml` 放 `Views/Shared/`；頻道類型與封存標籤用 `_ChannelBadges`。
- 目前登入者 Id：`User.GetUserId()`（`Controllers/ClaimsPrincipalExtensions`）。
- RWD 用 Bootstrap 格線；清單項目的長名稱用 `flex-grow-1 text-truncate`。
- 共用版面 `Views/Shared/_Layout.cshtml`：頂部導覽、登入者名稱與角色、登出；Development 時其下顯示工具列（View Component `DevToolbar`）。
- View Component：類別 `XxxViewComponent`，畫面 `Views/Shared/Components/Xxx/Default.cshtml`。
- 畫面用模型命名 `XxxViewModel`。
- 欄位值改變即送出表單：加 `data-auto-submit`（處理在 `wwwroot/js/site.js`）。
- 送出前要確認的表單：加 `data-confirm="詢問文字"`（同上）。
- 管理頁畫面放 `Views/Admin/`，標題下方放 `_AdminNav`（分頁切換；Development 時含「重置測試資料」，呼叫與工具列相同的 `Dev/Reset`）。RWD 以可閱讀為準：清單用 `list-group` 換行，表格包 `table-responsive`。
- `_ChannelBadges` 的「已封存」一律輸出（`data-archived-channel`），以 `hidden` 控制。
- `#sendRestriction` 一律輸出，以 `hidden` 控制。

## Development 工具

- 只給 Development 的 Controller 標 `[DevelopmentOnly]`，其他環境由 `DevelopmentOnlyConvention` 移除路由；對應服務只在 Development 註冊。
- 畫面上的工具以 `IsDevelopment()` 判斷是否輸出。

## 測試資料

- 由 `SeedGenerator` 產生，不手改 `SeedData/*.json`。時間一律相對產生當下的 `DateTime.UtcNow`，不寫死日期。
- Id 固定：`00000000-0000-0000-<實體種類 4 碼>-<流水號 12 碼>`（1 User、2 Channel、3 ChannelMember、4 Message、5 ReadMarker、6 Mute）。
- 重置：`SeedResetService.Reset()`（工具列按鈕或 `dotnet run -- --seed`），產生 → 寫入 → 讀回驗證 → 通過才覆蓋 `App_Data/`。
- 每種情況 3 筆，改資料時要同步更新 `SeedValidator`。計數定義：
  - 頻道 Public / Private / Direct 只算未封存者；已封存另計。
  - 訊息四類互斥：已刪除 > 含 @提及 > 依發送是否滿 5 分鐘分為可編輯 / 不可編輯。
  - @提及寫法為 `@帳號`（UserName）。
