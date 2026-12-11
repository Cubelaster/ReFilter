using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ReFilter.Enums;
using ReFilter.Models;
using ReFilter.Models.Filtering.Contracts;
using ReFilter.ReFilterActions;
using ReFilter.ReFilterBuilder;
using ReFilter.ReFilterConfigBuilder;
using ReFilter.ReFilterTypeMatcher;
using ReFilter.ReSearchBuilder;
using ReFilter.ReSortBuilder;
using TestProject.Models;
using TestProject.RequiredImplementations;
using TestProject.TestData;

namespace TestProject.Tests
{
    /// <summary>
    /// Missing builders, filter types and properties fail with a clear InvalidOperationException instead of a NullReferenceException
    /// </summary>
    [TestFixture]
    [Parallelizable(ParallelScope.All)]
    class MissingConfigurationTest
    {
        // The test config builder with the filter type and/or filter builder switched off, or its builders replaced (School only)
        private class PartialFilterConfig : IReFilterConfigBuilder
        {
            private readonly ReFilterConfigBuilder inner = new();
            private readonly bool withType;
            private readonly bool withFilterBuilder;

            public PartialFilterConfig(bool withType = true, bool withFilterBuilder = true)
            {
                this.withType = withType;
                this.withFilterBuilder = withFilterBuilder;
            }

            public IReFilterBuilder<School> FilterBuilder { get; init; }
            public IReSearchBuilder<School> SearchBuilder { get; init; }

            public Type GetMatchingType<T>() where T : class, new() => withType ? inner.GetMatchingType<T>() : null;
            public IReFilterBuilder<T> GetMatchingFilterBuilder<T>() where T : class, new() =>
                !withFilterBuilder ? null : (IReFilterBuilder<T>)FilterBuilder ?? inner.GetMatchingFilterBuilder<T>();
            public IReSearchBuilder<T> GetMatchingSearchBuilder<T>() where T : class, new() =>
                (IReSearchBuilder<T>)SearchBuilder ?? inner.GetMatchingSearchBuilder<T>();
        }

        // The test sort config builder with the sort type and/or sort builder switched off, or its builder replaced (School only)
        private class PartialSortConfig : IReSortConfigBuilder
        {
            private readonly ReSortConfigBuilder inner = new();
            private readonly bool withType;
            private readonly bool withSortBuilder;

            public PartialSortConfig(bool withType = true, bool withSortBuilder = true)
            {
                this.withType = withType;
                this.withSortBuilder = withSortBuilder;
            }

            public IReSortBuilder<School> SortBuilder { get; init; }

            public Type GetMatchingType<T>() where T : class, new() => withType ? inner.GetMatchingType<T>() : null;
            public IReSortBuilder<T> GetMatchingSortBuilder<T>() where T : class, new() =>
                !withSortBuilder ? null : (IReSortBuilder<T>)SortBuilder ?? inner.GetMatchingSortBuilder<T>();
        }

        // Custom builder that breaks the contract: returns null, or a list holding a null predicate
        private class NullResultBuilder : IReFilterBuilder<School>, IReSearchBuilder<School>, IReSortBuilder<School>
        {
            private readonly bool nullItem;

            public NullResultBuilder(bool nullItem = false) => this.nullItem = nullItem;

            private List<Expression<Func<School, bool>>> Predicates() => nullItem ? new() { null } : null;

            public List<Expression<Func<School, bool>>> BuildPredicates(IReFilterRequest filterRequest, List<PropertyFilterConfig> propertyFilterConfigs, IQueryable<School> query = null) => Predicates();
            public List<Expression<Func<School, bool>>> BuildPredicates(string searchQuery, List<PropertyFilterConfig> propertyFilterConfigs, IQueryable<School> query = null) => Predicates();
            public IOrderedQueryable<School> BuildSortedQuery(IQueryable<School> query, PropertyFilterConfig propertyFilterConfig, List<PropertyFilterConfig> propertyFilterConfigs, IReFilterRequest filterRequest, bool isFirst = false) => null;
        }

        private static readonly JObject StudentNamesWhere = JObject.Parse("{StudentNames: [\"Student Name School Name 1\"]}");

        private static List<PropertyFilterConfig> SortBy(string propertyName, SortDirection direction = SortDirection.ASC) =>
            new() { new PropertyFilterConfig { PropertyName = propertyName, SortDirection = direction } };

        private static IQueryable<School> Schools => SchoolServiceTestData.Schools.AsQueryable();

        [Test]
        public void SpecialFilter_WithoutFilterBuilder_Throws()
        {
            var actions = new ReFilterActions(new PartialFilterConfig(withType: true, withFilterBuilder: false), new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 10, Where = StudentNamesWhere };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("GetMatchingFilterBuilder"));
        }

        [Test]
        public void SpecialSort_WithoutSortBuilder_Throws()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new PartialSortConfig(withSortBuilder: false));
            var request = new PagedRequest { PageSize = 10, PropertyFilterConfigs = SortBy("Country.Name") };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("GetMatchingSortBuilder"));
        }

        [Test]
        public void FilterValues_WithoutFilterType_Throws()
        {
            var actions = new ReFilterActions(new PartialFilterConfig(withType: false, withFilterBuilder: true), new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 10, Where = JObject.Parse("{IsActive: true}") };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("GetMatchingType"));
        }

        [Test]
        public async Task EmptinessFilter_WithoutFilterType_StillWorks()
        {
            // No values, so nothing needs the filter type
            var actions = new ReFilterActions(new PartialFilterConfig(withType: false, withFilterBuilder: true), new ReSortConfigBuilder());
            var request = new PagedRequest
            {
                PageSize = 10,
                PropertyFilterConfigs = new List<PropertyFilterConfig>
                {
                    new PropertyFilterConfig { PropertyName = nameof(School.Name), OperatorComparer = OperatorComparer.IsNotEmpty }
                }
            };

            var result = await actions.GetPaged(Schools, request);

            Assert.That(result.RowCount, Is.EqualTo(100));
        }

        [Test]
        public void Filter_OnUnknownProperty_Throws()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new ReSortConfigBuilder());
            var request = new PagedRequest
            {
                PageSize = 10,
                PropertyFilterConfigs = new List<PropertyFilterConfig>
                {
                    new PropertyFilterConfig { PropertyName = "Nmae", OperatorComparer = OperatorComparer.Equals, Value = "School Name 1" }
                }
            };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("'Nmae'").And.Contain(nameof(School)));
        }

        #region Sorting

        [Test]
        public async Task PlainSort_WithoutSortType_StillWorks()
        {
            // No sort type only means no special sorts
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new PartialSortConfig(withType: false));
            var request = new PagedRequest { PageSize = 10, PropertyFilterConfigs = SortBy(nameof(School.Id), SortDirection.DESC), ReturnResults = true };

            var result = await actions.GetPaged(Schools, request);

            Assert.That(result.Results.First().Id, Is.EqualTo(100));
        }

        [Test]
        public void Sort_OnUnknownProperty_Throws()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 10, PropertyFilterConfigs = SortBy("Nmae") };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("'Nmae'").And.Contain(nameof(School)));
        }

        [Test]
        public void SortObject_WithoutSortPfcs_ReturnsQueryUnchanged()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new ReSortConfigBuilder());
            var query = Schools;
            var filterOnly = new List<PropertyFilterConfig> { new PropertyFilterConfig { PropertyName = nameof(School.Name), Value = "x" } };

            Assert.That(actions.SortObject(query, filterOnly), Is.SameAs(query));
            Assert.That(actions.SortObject(query, null), Is.SameAs(query));
        }

        #endregion Sorting

        #region Custom builders returning null

        [TestCase(false, TestName = "FilterBuilder_ReturningNull_Throws")]
        [TestCase(true, TestName = "FilterBuilder_ReturningNullPredicate_Throws")]
        public void FilterBuilder_ReturningNull_Throws(bool nullItem)
        {
            var actions = new ReFilterActions(new PartialFilterConfig { FilterBuilder = new NullResultBuilder(nullItem) }, new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 10, Where = StudentNamesWhere };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain(nameof(NullResultBuilder)));
        }

        [TestCase(false, TestName = "SearchBuilder_ReturningNull_Throws")]
        [TestCase(true, TestName = "SearchBuilder_ReturningNullPredicate_Throws")]
        public void SearchBuilder_ReturningNull_Throws(bool nullItem)
        {
            var actions = new ReFilterActions(new PartialFilterConfig { SearchBuilder = new NullResultBuilder(nullItem) }, new ReSortConfigBuilder());
            var request = new PagedRequest { PageSize = 10, SearchQuery = "Country Name 7" };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain(nameof(NullResultBuilder)));
        }

        [Test]
        public void SortBuilder_ReturningNull_Throws()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new PartialSortConfig { SortBuilder = new NullResultBuilder() });
            var request = new PagedRequest { PageSize = 10, PropertyFilterConfigs = SortBy("Country.Name") };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain(nameof(NullResultBuilder)).And.Contain("'Country.Name'"));
        }

        #endregion Custom builders returning null

        [Test]
        public void MappedRequest_WithoutMapping_Throws()
        {
            var actions = new ReFilterActions(new ReFilterConfigBuilder(), new ReSortConfigBuilder());
            var request = new BasePagedRequest { PageSize = 10 }.GetPagedRequest<School, SchoolViewModel>(returnQuery: true, returnResults: false);

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() => actions.GetPaged(Schools, request));

            Assert.That(exception.Message, Does.Contain("MappingFunction").And.Contain("MappingProjection"));
        }
    }
}
