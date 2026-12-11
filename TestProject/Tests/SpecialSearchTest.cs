using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using LinqKit;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ReFilter.Enums;
using ReFilter.Models;
using ReFilter.ReFilterActions;
using ReFilter.ReFilterBuilder;
using ReFilter.ReFilterTypeMatcher;
using ReFilter.ReSearchBuilder;
using TestProject.Models;
using TestProject.RequiredImplementations;
using TestProject.SearchBuilders;
using TestProject.TestData;

namespace TestProject.Tests
{
    /// <summary>
    /// SearchQuery on School.Country, which is marked HasSpecialSearch and searched by SchoolSearchBuilder
    /// </summary>
    [TestFixture]
    [Parallelizable(ParallelScope.All)]
    class SpecialSearchTest
    {
        // Only Country.Name contains "Country Name 7": schools 7 and 70-79
        private const string CountrySevenSearch = "Country Name 7";
        private static readonly int[] CountrySevenIds = new[] { 7, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79 };

        // Uses the test ReFilterConfigBuilder, but with the given search builder (null = none configured)
        private class SearchBuilderConfig : IReFilterConfigBuilder
        {
            private readonly ReFilterConfigBuilder inner = new();
            private readonly IReSearchBuilder<School> searchBuilder;

            public SearchBuilderConfig(IReSearchBuilder<School> searchBuilder) => this.searchBuilder = searchBuilder;

            public Type GetMatchingType<T>() where T : class, new() => inner.GetMatchingType<T>();
            public IReFilterBuilder<T> GetMatchingFilterBuilder<T>() where T : class, new() => inner.GetMatchingFilterBuilder<T>();
            public IReSearchBuilder<T> GetMatchingSearchBuilder<T>() where T : class, new() => (IReSearchBuilder<T>)searchBuilder;
        }

        // Wraps SchoolSearchBuilder and records what it receives
        private class CapturingSearchBuilder : IReSearchBuilder<School>
        {
            private readonly SchoolSearchBuilder<School> inner = new();

            public string ReceivedSearchQuery { get; private set; }
            public List<PropertyFilterConfig> ReceivedPfcs { get; private set; }
            public IQueryable<School> ReceivedQuery { get; private set; }

            public List<Expression<Func<School, bool>>> BuildPredicates(string searchQuery, List<PropertyFilterConfig> propertyFilterConfigs, IQueryable<School> query = null)
            {
                ReceivedSearchQuery = searchQuery;
                ReceivedPfcs = propertyFilterConfigs;
                ReceivedQuery = query;
                return inner.BuildPredicates(searchQuery, propertyFilterConfigs, query);
            }
        }

        private static ReFilterActions CreateActions() => new(new ReFilterConfigBuilder(), new ReSortConfigBuilder());

        private static IQueryable<School> Schools => SchoolServiceTestData.Schools.AsQueryable();

        [Test]
        public async Task SearchOnly_MatchesSpecialSearchProperty()
        {
            var request = new PagedRequest { PageSize = 100, SearchQuery = CountrySevenSearch, ReturnResults = true };

            var result = await CreateActions().GetBySearchQuery(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(CountrySevenIds));
        }

        [Test]
        public async Task SpecialSearch_IsOredWithRegularSearch()
        {
            // Matches School.Address only; the special Country predicate must not narrow it
            var request = new PagedRequest { PageSize = 100, SearchQuery = "School Address 5", ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(new[] { 5, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59 }));
        }

        [Test]
        public async Task Pfc_EnrichesSpecialSearch()
        {
            var request = new PagedRequest
            {
                PageSize = 100,
                SearchQuery = CountrySevenSearch,
                PropertyFilterConfigs = new List<PropertyFilterConfig>
                {
                    new PropertyFilterConfig { PropertyName = "Country.Name", OperatorComparer = OperatorComparer.Equals }
                },
                ReturnResults = true
            };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EqualTo(new[] { 7 }));
        }

        [Test]
        public async Task FilterObject_And_CombinesSearchWithFilters()
        {
            var request = new PagedRequest { PageSize = 100, SearchQuery = CountrySevenSearch, Where = JObject.Parse("{IsActive: true}"), ReturnResults = true };

            var result = await CreateActions().GetPaged(Schools, request);

            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(CountrySevenIds.Where(id => id % 2 == 1)));
        }

        [Test]
        public async Task FilterObject_Or_CombinesSearchWithFilters()
        {
            var request = new PagedRequest
            {
                PageSize = 100,
                SearchQuery = CountrySevenSearch,
                Where = JObject.Parse("{IsActive: true}"),
                PredicateOperator = PredicateOperator.Or,
                ReturnResults = true
            };

            var result = await CreateActions().GetPaged(Schools, request);

            var expected = Enumerable.Range(1, 100).Where(id => id % 2 == 1).Union(CountrySevenIds);
            Assert.That(result.Results.Select(e => e.Id), Is.EquivalentTo(expected));
        }

        [Test]
        public void SearchBuilder_ReceivesSearchQueryPfcsAndQuery()
        {
            var builder = new CapturingSearchBuilder();
            var actions = new ReFilterActions(new SearchBuilderConfig(builder), new ReSortConfigBuilder());
            var pfcs = new List<PropertyFilterConfig> { new PropertyFilterConfig { PropertyName = nameof(School.Id), SortDirection = SortDirection.ASC } };
            var request = new PagedRequest { SearchQuery = CountrySevenSearch, PropertyFilterConfigs = pfcs };
            var query = Schools;

            actions.SearchObject(query, request);

            Assert.That(builder.ReceivedSearchQuery, Is.EqualTo(CountrySevenSearch));
            Assert.That(builder.ReceivedPfcs, Is.SameAs(pfcs));
            Assert.That(builder.ReceivedQuery, Is.SameAs(query));
        }

        [Test]
        public void SpecialSearchProperty_WithoutSearchBuilder_Throws()
        {
            var actions = new ReFilterActions(new SearchBuilderConfig(null), new ReSortConfigBuilder());

            Assert.Throws<InvalidOperationException>(() => actions.SearchObject<School>(new PagedRequest { SearchQuery = CountrySevenSearch }));
        }

        [Test]
        public void EmptySearchQuery_DoesNotCallSearchBuilder()
        {
            var builder = new CapturingSearchBuilder();
            var actions = new ReFilterActions(new SearchBuilderConfig(builder), new ReSortConfigBuilder());

            var result = actions.SearchObject(Schools, new PagedRequest()).ToList();

            Assert.That(result, Has.Count.EqualTo(100));
            Assert.That(builder.ReceivedSearchQuery, Is.Null);
        }
    }
}
