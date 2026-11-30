namespace LiveChat.Models
{
    /// <summary>AuditLog.Action 的固定值與顯示名稱。</summary>
    public static class AuditActions
    {
        public const string Mute = "Mute";
        public const string Unmute = "Unmute";
        public const string ArchiveChannel = "ArchiveChannel";
        public const string UnarchiveChannel = "UnarchiveChannel";
        public const string DeleteChannel = "DeleteChannel";
        public const string DeleteOthersMessage = "DeleteOthersMessage";

        public static IReadOnlyDictionary<string, string> DisplayNames { get; } = new Dictionary<string, string>
        {
            [Mute] = "禁言",
            [Unmute] = "解除禁言",
            [ArchiveChannel] = "封存頻道",
            [UnarchiveChannel] = "解除封存",
            [DeleteChannel] = "刪除空頻道",
            [DeleteOthersMessage] = "刪除他人訊息"
        };

        public static string DisplayName(string action) => DisplayNames.GetValueOrDefault(action, action);
    }
}
