using LiveChat.Services;
using LiveChat.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace LiveChat.Controllers
{
    public class SearchController : Controller
    {
        private readonly IMessageSearchService _searchService;

        public SearchController(IMessageSearchService searchService)
        {
            _searchService = searchService;
        }

        [HttpGet]
        public IActionResult Index(string? q)
        {
            // 沒有帶 q 是剛進入搜尋頁；帶了空字串才提示錯誤
            if (!Request.Query.ContainsKey(nameof(q)))
            {
                return View(new SearchViewModel());
            }

            try
            {
                var result = _searchService.Search(User.GetUserId(), q ?? string.Empty);
                return View(new SearchViewModel
                {
                    Keyword = result.Keyword,
                    Results = result.Hits.Select(x => SearchHitViewModel.From(x, result.Keyword)).ToList(),
                    HasMore = result.HasMore
                });
            }
            catch (BusinessRuleException ex)
            {
                return View(new SearchViewModel { Keyword = q, Error = ex.Message });
            }
        }
    }
}
