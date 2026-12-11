using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ReFilter.Enums;
using ReFilter.Models;
using ReFilter.ReFilterActions;
using ReFilter.ReFilterBuilder;
using ReFilter.ReFilterTypeMatcher;
using ReFilter.ReSearchBuilder;
using TestProject.Mappers;
using TestProject.Models;
using TestProject.RequiredImplementations;
using TestProject.TestData;

namespace TestProject.Tests
{
    /// <summary>
    /// Public ReFilterActions API not covered by the scenario tests: pagination, return flags,
    /// GetFiltered, GetBySearchQuery options and edge cases
    /// </summary>
    [TestFixture]
    [Parallelizable(ParallelScope.All)]
    class ReFilterActionsApiTest
    {
        // "School Name 1" matches Name of schools 1, 10-19 and 100; no other searchable property contains it
        private const string NameOneSearch = "School Name 1";
        private static readonly int[] NameOneIds = new[] { 1, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 100 };

        private static ReFilterActions CreateActions() => new(new ReFilterConfigBuilder(), new ReSortConfigBuilder());

        private static IQueryable<School> Schools => SchoolServiceTestData.Schools.AsQueryable();

        private static List<PropertyFilterConfig> SortById => new()
        {
            new PropertyFilterConfig { PropertyName = nameof(School.Id), SortDirection = SortDirection.ASC }
        };

        private static List<SchoolViewModel> MapSchools(List<School> schools) => SchoolMapper.MapListToViewModel(schools);

        #region GetPaged

        [Test]
        public async Task GetPaged_SecondPage_ReturnsThatPageAndCounts()
        {
            var request = new PagedRequest { PageIndex = 1, PageSize = 10, PropertyFilterConfigs = SortById, ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(Enumerable.Range(11, 10)));
            Assert.That(result.RowCount, Is.EqualTo(100));
            Assert.That(result.PageCount, Is.EqualTo(10));
            Assert.That(result.PageIndex, Is.EqualTo(1));
            Assert.That(result.PageSize, Is.EqualTo(10));
        }

        [Test]
        public async Task GetPaged_LastPartialPage_ReturnsRemainder()
        {
            var request = new PagedRequest { PageIndex = 3, PageSize = 30, PropertyFilterConfigs = SortById, ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(Enumerable.Range(91, 10)));
            Assert.That(result.PageCount, Is.EqualTo(4));
        }

        [Test]
        public async Task GetPaged_PageCountRoundsUpOverFilteredRows()
        {
            // IsActive = true → the 50 odd ids
            var request = new PagedRequest { PageIndex = 0, PageSize = 15, Where = JObject.Parse("{IsActive: true}"), ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.RowCount, Is.EqualTo(50));
            Assert.That(result.PageCount, Is.EqualTo(4));
            Assert.That(result.Results, Has.Count.EqualTo(15));
            Assert.That(result.Results, Has.All.Matches<School>(e => e.IsActive));
        }

        [Test]
        public async Task GetPaged_DefaultFlags_ReturnQueryWithoutResults()
        {
            var request = new PagedRequest { PageIndex = 0, PageSize = 10 };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results, Is.Empty);
            Assert.That(result.ResultQuery, Is.Not.Null);
            Assert.That(result.ResultQuery.Count(), Is.EqualTo(10));
        }

        [Test]
        public async Task GetPaged_ResultsOnly_DropsQuery()
        {
            var request = new PagedRequest { PageIndex = 0, PageSize = 10, ReturnQuery = false, ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results, Has.Count.EqualTo(10));
            Assert.That(result.ResultQuery, Is.Null);
        }

        [Test]
        public async Task GetPaged_MappingProjection_ReceivesPaginatedQuery()
        {
            var request = new PagedRequest { PageIndex = 1, PageSize = 10, PropertyFilterConfigs = SortById }
                .GetPagedRequest((Func<IQueryable<School>, List<SchoolViewModel>>)(q => MapSchools(q.ToList())));

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(Enumerable.Range(11, 10)));
            Assert.That(result.RowCount, Is.EqualTo(100));
            Assert.That(result.PageCount, Is.EqualTo(10));
        }

        #endregion GetPaged

        #region GetFiltered

        [Test]
        public async Task GetFiltered_ReturnsAllMatchingRowsWithoutPagination()
        {
            var request = new PagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{IsActive: true}"), ReturnResults = true };

            var result = await CreateActions().GetFiltered(Schools, request);

            Assert.That(result.RowCount, Is.EqualTo(50));
            Assert.That(result.Results, Has.Count.EqualTo(50));
            Assert.That(result.Results, Has.All.Matches<School>(e => e.IsActive));
            Assert.That(result.ResultQuery.Count(), Is.EqualTo(50));
        }

        [Test]
        public async Task GetFiltered_SearchOnly_AppliesSearch()
        {
            var request = new PagedRequest { PageSize = 10, SearchQuery = NameOneSearch, ReturnResults = true };

            var result = await CreateActions().GetFiltered(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(NameOneIds));
        }

        [Test]
        public async Task GetFiltered_MappingFunction_MapsAllMatchingRows()
        {
            var request = new PagedRequest { PageIndex = 0, PageSize = 10, Where = JObject.Parse("{IsActive: true}") }
                .GetPagedRequest((Func<List<School>, List<SchoolViewModel>>)MapSchools);

            var result = await CreateActions().GetFiltered(Schools, request);

            Assert.That(result.Results, Has.Count.EqualTo(50));
            Assert.That(result.Results, Has.All.Matches<SchoolViewModel>(e => e.Id % 2 == 1));
        }

        #endregion GetFiltered

        #region GetBySearchQuery

        [Test]
        public async Task GetBySearchQuery_ReturnsMatchingRows()
        {
            var request = new PagedRequest { PageSize = 10, SearchQuery = NameOneSearch, ReturnResults = true };

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(NameOneIds));
            Assert.That(result.RowCount, Is.EqualTo(NameOneIds.Length));
            Assert.That(result.PageIndex, Is.EqualTo(0));
        }

        [Test]
        public async Task GetBySearchQuery_ApplyPagination_ReturnsRequestedPage()
        {
            var request = new PagedRequest { PageIndex = 1, PageSize = 5, SearchQuery = NameOneSearch, PropertyFilterConfigs = SortById, ReturnResults = true };

            var result = await CreateActions().GetBySearchQuery(Schools, request, applyPagination: true);

            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(NameOneIds.OrderBy(e => e).Skip(5).Take(5)));
            Assert.That(result.RowCount, Is.EqualTo(12));
            Assert.That(result.PageCount, Is.EqualTo(3));
            Assert.That(result.PageIndex, Is.EqualTo(1));
        }

        [Test]
        public async Task GetBySearchQuery_IgnoresWhereFilters()
        {
            var request = new PagedRequest { PageSize = 10, SearchQuery = NameOneSearch, Where = JObject.Parse("{IsActive: true}") };

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.RowCount, Is.EqualTo(NameOneIds.Length));
        }

        [Test]
        public async Task GetBySearchQuery_DefaultFlags_ReturnQueryWithoutResults()
        {
            var request = new PagedRequest { PageSize = 10, SearchQuery = NameOneSearch };

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.Results, Is.Empty);
            Assert.That(result.ResultQuery.Count(), Is.EqualTo(NameOneIds.Length));
        }

        [Test]
        public async Task GetBySearchQuery_ResultsOnly_DropsQuery()
        {
            var request = new PagedRequest { PageSize = 10, SearchQuery = NameOneSearch, ReturnQuery = false, ReturnResults = true };

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.Results, Has.Count.EqualTo(NameOneIds.Length));
            Assert.That(result.ResultQuery, Is.Null);
        }

        [Test]
        public async Task GetBySearchQuery_EmptyQuery_ReturnsEmptyResultWithPaging()
        {
            var request = new PagedRequest { PageIndex = 2, PageSize = 10, SearchQuery = NameOneSearch, ReturnResults = true };

            var result = await CreateActions().GetBySearchQuery(new List<School>().AsQueryable(), request, applyPagination: true);

            Assert.That(result.Results, Is.Empty);
            Assert.That(result.RowCount, Is.EqualTo(0));
            Assert.That(result.PageCount, Is.EqualTo(0));
            Assert.That(result.PageSize, Is.EqualTo(10));
            Assert.That(result.PageIndex, Is.EqualTo(2));
        }

        [Test]
        public async Task GetBySearchQuery_Mapped_MapsMatchingRows()
        {
            var request = new BasePagedRequest { PageSize = 10, SearchQuery = NameOneSearch }
                .GetPagedRequest((Func<List<School>, List<SchoolViewModel>>)MapSchools);

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(NameOneIds));
            Assert.That(result.RowCount, Is.EqualTo(NameOneIds.Length));
        }

        #endregion GetBySearchQuery

        #region Edge cases

        // Consumer config builder that maps no filter types: GetMatchingType returns null for every type
        // School.Country is HasSpecialSearch, so search still needs the search builder
        private class NoMappingConfigBuilder : IReFilterConfigBuilder
        {
            public Type GetMatchingType<T>() where T : class, new() => null;
            public IReFilterBuilder<T> GetMatchingFilterBuilder<T>() where T : class, new() => null;
            public IReSearchBuilder<T> GetMatchingSearchBuilder<T>() where T : class, new() => new ReFilterConfigBuilder().GetMatchingSearchBuilder<T>();
        }

        [Test]
        public async Task GetPaged_SearchOnly_WorksWithoutFilterTypeMapping()
        {
            var actions = new ReFilterActions(new NoMappingConfigBuilder(), new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 20, SearchQuery = NameOneSearch, ReturnResults = true };

            var result = await actions.GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(NameOneIds));
        }

        [Test]
        public async Task Search_NoSearchableProperties_ReturnsAllRows()
        {
            // Country has no [ReFilterProperty], so nothing is searchable
            var countries = SchoolServiceTestData.Schools.Select(e => e.Country).AsQueryable();
            var request = new PagedRequest { PageSize = 10, SearchQuery = "no such text", ReturnResults = true };
            var actions = CreateActions();

            var searched = await actions.GetBySearchQuery(countries, request);
            var paged = await actions.GetPaged(countries, request);

            Assert.That(searched.RowCount, Is.EqualTo(100));
            Assert.That(paged.RowCount, Is.EqualTo(100));
        }

        #endregion Edge cases
    }
}
