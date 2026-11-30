using System.Text.RegularExpressions;
using LiveChat.Models;

namespace LiveChat.Services
{
    /// <summary>解析內容中的 @帳號。</summary>
    public static partial class MentionParser
    {
        /// <summary>
        /// 回傳被提及的使用者 Id（依出現順序、不重複），只認 candidates 內的帳號，不分大小寫。
        /// @ 前面緊接英數字（例如電子郵件）不算。
        /// </summary>
        public static List<Guid> Parse(string content, IEnumerable<User> candidates)
        {
            var ids = candidates.ToDictionary(x => x.UserName, x => x.Id, StringComparer.OrdinalIgnoreCase);

            return Pattern().Matches(content)
                .Select(x => x.Groups[1].Value)
                .Where(ids.ContainsKey)
                .Select(x => ids[x])
                .Distinct()
                .ToList();
        }

        [GeneratedRegex("(?<![A-Za-z0-9_])@([A-Za-z0-9_]+)")]
        private static partial Regex Pattern();
    }
}
