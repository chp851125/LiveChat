namespace LiveChat.Models
{
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        /// <summary>HTTP 狀態碼；未處理的例外為 null。</summary>
        public int? StatusCode { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
