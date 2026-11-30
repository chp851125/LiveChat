using LiveChat.Models;
using LiveChat.Services;

namespace LiveChat.ViewModels
{
    /// <summary>搜尋頁。Results 為 null 代表尚未搜尋（或關鍵字不合規定）。</summary>
    public record SearchViewModel
    {
        public string? Keyword { get; init; }

        public string? Error { get; init; }

        public IReadOnlyList<SearchHitViewModel>? Results { get; init; }

        public bool HasMore { get; init; }
    }

    /// <summary>搜尋結果的一列。Snippet 是切成片段的摘要，供畫面標示符合的部分。</summary>
    public record SearchHitViewModel(
        Channel Channel,
        string ChannelTitle,
        Guid MessageId,
        string SenderName,
        string CreatedAtText,
        IReadOnlyList<TextSegment> Snippet)
    {
        // 摘要範圍：第一個符合處的前後字數
        private const int CharsBefore = 30;
        private const int CharsAfter = 90;

        public static SearchHitViewModel From(MessageSearchHit hit, string keyword) => new(
            hit.Channel,
            hit.ChannelTitle,
            hit.MessageId,
            hit.SenderName,
            hit.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm"),
            BuildSnippet(hit.Content, keyword));

        private static List<TextSegment> BuildSnippet(string content, string keyword)
        {
            var text = content.Replace('\n', ' ');
            var first = Math.Max(0, text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase));
            var start = Math.Max(0, first - CharsBefore);
            var end = Math.Min(text.Length, first + keyword.Length + CharsAfter);

            // 不從代理對中間切開（表情符號）
            if (start > 0 && char.IsLowSurrogate(text[start]))
            {
                start--;
            }

            if (end < text.Length && char.IsLowSurrogate(text[end]))
            {
                end++;
            }

            var snippet = text[start..end];
            var segments = new List<TextSegment>();
            if (start > 0)
            {
                segments.Add(new TextSegment("…", false));
            }

            var position = 0;
            int match;
            while ((match = snippet.IndexOf(keyword, position, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                segments.Add(new TextSegment(snippet[position..match], false));
                segments.Add(new TextSegment(snippet.Substring(match, keyword.Length), true));
                position = match + keyword.Length;
            }

            segments.Add(new TextSegment(snippet[position..], false));
            if (end < text.Length)
            {
                segments.Add(new TextSegment("…", false));
            }

            return segments;
        }
    }

    public record TextSegment(string Text, bool IsMatch);
}
