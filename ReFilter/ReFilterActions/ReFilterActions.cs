using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;
using LinqKit;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ReFilter.Converters;
using ReFilter.Extensions;
using ReFilter.Models;
using ReFilter.Models.Filtering.Contracts;
using ReFilter.ReFilterConfigBuilder;
using ReFilter.ReFilterTypeMatcher;

namespace ReFilter.ReFilterActions
{
    public class ReFilterActions : IReFilterActions
    {
        #region Ctors and Members

        private readonly IReFilterConfigBuilder reFilterTypeMatcher;
        private readonly IReSortConfigBuilder reSortConfigBuilder;
        private readonly JsonSerializer Serializer;

        /// <summary>
        /// Serializer used when none is supplied: Newtonsoft defaults plus DateOnly/TimeOnly converters (nullable and non-nullable)
        /// </summary>
        /// <returns>New serializer instance</returns>
        private static JsonSerializer CreateDefaultSerializer()
        {
            var serializer = new JsonSerializer();
            serializer.Converters.Add(new DateOnlyConverter());
            serializer.Converters.Add(new DateOnlyNullableConverter());
            serializer.Converters.Add(new TimeOnlyConverter());
            serializer.Converters.Add(new TimeOnlyNullableConverter());
            return serializer;
        }

        /// <summary>
        /// Creates ReFilterActions with the default serializer (see <see cref="CreateDefaultSerializer"/>)
        /// </summary>
        /// <param name="reFilterTypeMatcher">Maps entity types to filter request types and custom filter builders</param>
        /// <param name="reSortConfigBuilder">Maps entity types to sort types and custom sort builders</param>
        public ReFilterActions(IReFilterConfigBuilder reFilterTypeMatcher, IReSortConfigBuilder reSortConfigBuilder)
            : this(reFilterTypeMatcher, reSortConfigBuilder, CreateDefaultSerializer()) { }

        /// <summary>
        /// Creates ReFilterActions with a custom serializer
        /// The serializer turns Where and PFC values into filter request objects, so it needs converters for every custom value type used in filters
        /// </summary>
        /// <param name="reFilterTypeMatcher">Maps entity types to filter request types and custom filter builders</param>
        /// <param name="reSortConfigBuilder">Maps entity types to sort types and custom sort builders</param>
        /// <param name="jsonSerializer">Serializer used to build filter request objects</param>
        public ReFilterActions(IReFilterConfigBuilder reFilterTypeMatcher, IReSortConfigBuilder reSortConfigBuilder, JsonSerializer jsonSerializer)
        {
            this.reFilterTypeMatcher = reFilterTypeMatcher;
            this.reSortConfigBuilder = reSortConfigBuilder;

            Serializer = jsonSerializer;
        }

        #endregion Ctors and Members

        #region Pagination

        /// <summary>
        /// This is a basic GetPaged
        /// It has options which enable you to select either the query or the list return types
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        public async Task<PagedResult<T>> GetPaged<T>(IQueryable<T> query, PagedRequest pagedRequest) where T : class, new()
        {
            var result = SortNarrowAndCount(query, pagedRequest, q => FilterIfRequested(q, pagedRequest), applyPagination: true);
            return await Task.FromResult(result.ApplyReturnOptions(pagedRequest));
        }

        /// <summary>
        /// Advanced option of GetPaged
        /// It automatically returns mapped result and it does not return the query, since it is already resolved
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <typeparam name="U"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        public async Task<PagedResult<U>> GetPaged<T, U>(IQueryable<T> query, PagedRequest<T, U> pagedRequest) where T : class, new() where U : class, new()
        {
            var result = SortNarrowAndCount(query, pagedRequest, q => FilterIfRequested(q, pagedRequest), applyPagination: true);
            return await Task.FromResult(result.TransformResult(pagedRequest, result.ResultQuery));
        }

        /// <summary>
        /// This one just applies pagination params from PagedRequest on to query
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        public IQueryable<T> ApplyPagination<T>(IQueryable<T> query, BasePagedRequest pagedRequest) where T : class, new()
        {
            int skip = pagedRequest.PageIndex * pagedRequest.PageSize;
            return query.Skip(skip).Take(pagedRequest.PageSize);
        }

        /// <summary>
        /// Shared by all Get* methods: sort, narrow (filter or search), count, optionally paginate.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <param name="narrow"></param>
        /// <param name="applyPagination"></param>
        /// <returns></returns>
        // ResultQuery is always set; Results is left to the caller.
        private PagedResult<T> SortNarrowAndCount<T>(IQueryable<T> query, BasePagedRequest pagedRequest,
            Func<IQueryable<T>, IQueryable<T>> narrow, bool applyPagination) where T : class, new()
        {
            if (pagedRequest.PropertyFilterConfigs != null
                && pagedRequest.PropertyFilterConfigs.Any(pfc => pfc.SortDirection.HasValue))
            {
                query = SortObject(query, pagedRequest.PropertyFilterConfigs, pagedRequest.Where);
            }

            query = narrow(query);

            var rowCount = query.Count();

            return new PagedResult<T>
            {
                PageIndex = pagedRequest.PageIndex,
                PageSize = pagedRequest.PageSize,
                RowCount = rowCount,
                PageCount = (int)Math.Ceiling((double)rowCount / pagedRequest.PageSize),
                ResultQuery = applyPagination ? ApplyPagination(query, pagedRequest) : query
            };
        }

        #endregion Pagination

        #region Filtering

        /// <summary>
        /// Public implementation for getting a filtered result set over query
        /// This is equivalent to <seealso cref="GetPaged{T}(IQueryable{T}, PagedRequest)"/> without pagination
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        public async Task<PagedResult<T>> GetFiltered<T>(IQueryable<T> query, PagedRequest pagedRequest) where T : class, new()
        {
            var result = SortNarrowAndCount(query, pagedRequest, q => FilterIfRequested(q, pagedRequest), applyPagination: false);
            return await Task.FromResult(result.ApplyReturnOptions(pagedRequest));
        }

        /// <summary>
        /// Public advanced implementation for getting a filtered result set over query which automatically maps the result
        /// This is equivalent to <seealso cref="GetPaged{T, U}(IQueryable{T}, PagedRequest{T, U})"/> without pagination
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <typeparam name="U"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        public async Task<PagedResult<U>> GetFiltered<T, U>(IQueryable<T> query, PagedRequest<T, U> pagedRequest) where T : class, new() where U : class, new()
        {
            var result = SortNarrowAndCount(query, pagedRequest, q => FilterIfRequested(q, pagedRequest), applyPagination: false);
            return await Task.FromResult(result.TransformResult(pagedRequest, result.ResultQuery));
        }

        /// <summary>
        /// Skips FilterObject entirely when nothing filters, so types without a filter type match still work.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <returns></returns>
        private IQueryable<T> FilterIfRequested<T>(IQueryable<T> query, PagedRequest pagedRequest) where T : class, new()
        {
            var hasFilters = pagedRequest.Where is not null
                || (pagedRequest.PagedRequests is not null && pagedRequest.PagedRequests.Any())
                || (pagedRequest.PropertyFilterConfigs is not null && pagedRequest.PropertyFilterConfigs.Any(pfc => pfc.Value is not null || pfc.IsEmptinessFilter()));

            // FilterObject applies SearchQuery itself; without filters, search alone (no filter type match needed).
            return hasFilters ? query.Where(FilterObject(pagedRequest, query)) : SearchObject(query, pagedRequest);
        }

        /// <summary>
        /// Applies all filters from the request (Where, PFCs, SearchQuery, nested PagedRequests) on to query
        /// Query form of <see cref="FilterObject{T}(PagedRequest, IQueryable{T})"/>
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="query">Query to filter</param>
        /// <param name="request">Request carrying filter values and operators</param>
        /// <returns>Filtered query; nothing is executed</returns>
        public IQueryable<T> FilterObject<T>(IQueryable<T> query, PagedRequest request) where T : class, new()
        {
            return query.Where(FilterObject(request, query));
        }

        /// <summary>
        /// Builds the filter predicate for the request
        /// Regular properties go through the expression builder; HasSpecialFilter properties (and their "Prop.Sub" PFCs) go to the custom IReFilterBuilder
        /// SearchQuery and nested PagedRequests are combined in using request.PredicateOperator
        /// Note the parameter order: request first returns the expression, query first returns the query
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="request">Request carrying filter values and operators</param>
        /// <param name="query">Passed on to custom filter builders; not filtered here</param>
        /// <returns>Predicate; true (all rows) when the request has no filters</returns>
        public Expression<Func<T, bool>> FilterObject<T>(PagedRequest request, IQueryable<T> query) where T : class, new()
        {
            // We generally want to return everything if we don't set filters
            // true essentially resolves to Where 1=1
            var predicate = PredicateBuilder.New<T>(true);

            var filterObjectType = reFilterTypeMatcher.GetMatchingType<T>();
            var filterObject = MergeFilterObject(request.Where, request.PropertyFilterConfigs ?? new List<PropertyFilterConfig>(), filterObjectType);

            var filterValues = filterObject?.GetObjectPropertiesWithValue() ?? new Dictionary<string, object>();
            var specialFilterProperties = filterObjectType.GetSpecialFilterProperties();

            var propertiesToIgnore = filterObjectType.GetPropertiesToIgnore();

            var filterPfcs = request.PropertyFilterConfigs?
                .Where(pfc => pfc.Value is not null || pfc.IsEmptinessFilter())
                .Select(pfc => pfc.PropertyName)
                ?? new List<string>();

            var filterKeys = filterValues.Keys
                .Concat(filterPfcs)
                .Except(propertiesToIgnore.Select(e => e.Name))
                .ToHashSet();

            if (filterKeys.Any())
            {
                var expressionBuilder = new ReFilterExpressionBuilder.ReFilterExpressionBuilder();

                foreach (var filterKey in filterKeys.Where(fk => !specialFilterProperties.Any(sfp => sfp.Name == fk || fk.StartsWith(sfp.Name + "."))))
                {
                    var propertyPredicate = PredicateBuilder.New<T>(true);

                    var pfcs = request.GetPropertyFilterConfigs(filterKey, filterValues);

                    pfcs.ForEach(pfc =>
                    {
                        var pfcPredicate = PredicateBuilder.New<T>(false);

                        if (pfc.Value is not null && pfc.Value.GetType().Name == typeof(RangeFilter<>).Name)
                        {
                            // RangeFilter setup
                            Type type = pfc.Value.GetType().GetGenericArguments()[0];
                            var methodType = typeof(RangeFilterExtensions).GetMethod(nameof(RangeFilterExtensions.Unpack));
                            var methodInfo = methodType.MakeGenericMethod(type);

                            List<PropertyFilterConfig> newPropertyFilterConfigs = (List<PropertyFilterConfig>)
                                methodInfo.Invoke(this, new object[] { pfc.Value, pfc });

                            newPropertyFilterConfigs.ForEach(npfc =>
                            {
                                // false essentially resolves to Where 1=2
                                // This should generally not happen but failing the filter is better than showing incorrect data
                                var pfcPredicate = PredicateBuilder.New<T>(false);
                                var innerPredicates = expressionBuilder.BuildPredicate<T>(npfc);

                                innerPredicates.ForEach(newpfc =>
                                {
                                    pfcPredicate.And(newpfc);
                                });

                                propertyPredicate.And(pfcPredicate);
                            });
                        }
                        else if (pfc.Value?.GetType() is IReFilterRequest)
                        {
                            // Recursive build here?
                            // If we ever want to chain filtering via FilterRequests, here is where we should do it
                        }
                        else
                        {
                            var innerPredicates = expressionBuilder.BuildPredicate<T>(pfc);

                            // Inner predicates are all predicates generated to filter accordingly to a pfc
                            innerPredicates.ForEach(newpfc =>
                            {
                                pfcPredicate.And(newpfc);
                            });

                            // Different pfcs can be used as And/Or clauses
                            if (pfc.PredicateOperator == PredicateOperator.And)
                            {
                                propertyPredicate.And(pfcPredicate);
                            }
                            else
                            {
                                propertyPredicate.Or(pfcPredicate);
                            }
                        }
                    });

                    if (request.PredicateOperator == PredicateOperator.And)
                    {
                        predicate.And(propertyPredicate);
                    }
                    else
                    {
                        predicate.Or(propertyPredicate);
                    }
                }

                // Special properties: matched by exact name or sub-property prefix (e.g. "Country.Alpha2Code" routes to "Country" builder)
                if (filterKeys.Any(fk => specialFilterProperties.Any(sfp => sfp.Name == fk || fk.StartsWith(sfp.Name + "."))))
                {
                    var filterBuilder = reFilterTypeMatcher.GetMatchingFilterBuilder<T>();
                    var specialPfcs = request.PropertyFilterConfigs?.ToList() ?? new List<PropertyFilterConfig>();
                    var specialPredicates = filterBuilder.BuildPredicates(filterObject as IReFilterRequest, specialPfcs, query);

                    specialPredicates.ForEach(specialPredicate =>
                    {
                        if (request.PredicateOperator == PredicateOperator.And)
                        {
                            predicate.And(specialPredicate);
                        }
                        else
                        {
                            predicate.Or(specialPredicate);
                        }
                    });
                }
            }

            if (!string.IsNullOrEmpty(request.SearchQuery))
            {
                var searchPredicate = SearchObject<T>(request);

                if (request.PredicateOperator == PredicateOperator.And)
                {
                    predicate.And(searchPredicate);
                }
                else
                {
                    predicate.Or(searchPredicate);
                }
            }

            if (request.PagedRequests is not null && request.PagedRequests.Count > 0)
            {
                request.PagedRequests.ForEach(pagedRequest =>
                {
                    var subPredicate = FilterObject(pagedRequest, query);

                    if (request.PredicateOperator == PredicateOperator.And)
                    {
                        predicate.And(subPredicate);
                    }
                    else
                    {
                        predicate.Or(subPredicate);
                    }
                });
            }

            return predicate;
        }

        /// <summary>
        /// Merges PFC values and Where into one filter request object
        /// PFC values form the base; Where is merged on top so Where values take precedence on conflict
        /// Dotted PFC names ("Country.Alpha2Code") become nested objects
        /// </summary>
        /// <param name="whereJObject">Request Where; may be null</param>
        /// <param name="pfcs">Request PFCs; only those with a Value are used</param>
        /// <param name="filterObjectType">Filter request type to deserialize into</param>
        /// <returns>Filter request object, or null when neither Where nor PFC values gave anything</returns>
        private object MergeFilterObject(JObject whereJObject, List<PropertyFilterConfig> pfcs, Type filterObjectType)
        {
            var merged = new JObject();

            foreach (var pfc in pfcs.Where(p => p.Value != null))
            {
                var parts = pfc.PropertyName.Split('.');
                var current = merged;

                for (int i = 0; i < parts.Length - 1; i++)
                {
                    if (current[parts[i]] == null)
                        current[parts[i]] = new JObject();
                    current = (JObject)current[parts[i]];
                }

                current[parts[^1]] = JToken.FromObject(pfc.Value, Serializer);
            }

            if (whereJObject != null)
                merged.Merge(whereJObject, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });

            return merged.HasValues ? merged.ToObject(filterObjectType, Serializer) : null;
        }

        #endregion Filtering

        #region SearchQueries

        /// <summary>
        /// Sorts and applies SearchQuery only; Where, PFC values and nested PagedRequests are ignored
        /// For search combined with filters use <see cref="GetPaged{T}(IQueryable{T}, PagedRequest)"/> or <see cref="GetFiltered{T}(IQueryable{T}, PagedRequest)"/>
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="query">Query to search</param>
        /// <param name="pagedRequest">Request carrying SearchQuery, sorts and paging</param>
        /// <param name="applyPagination">Apply PageIndex/PageSize; when false, PageIndex in the result is 0</param>
        /// <param name="returnQueryOnly">Leave Results empty and don't execute the query</param>
        /// <param name="returnResultsOnly">Set ResultQuery to null</param>
        /// <returns>Search result</returns>
        public async Task<PagedResult<T>> GetBySearchQuery<T>(IQueryable<T> query, BasePagedRequest pagedRequest,
            bool applyPagination = false, bool returnQueryOnly = false, bool returnResultsOnly = false) where T : class, new()
        {
            var result = SortNarrowAndSearch(query, pagedRequest, applyPagination);
            result.Results = returnQueryOnly ? new List<T>() : await Task.FromResult(result.ResultQuery.ToList());
            result.ResultQuery = returnResultsOnly ? null : result.ResultQuery;
            return result;
        }

        /// <summary>
        /// returnQueryOnly/returnResultsOnly don't apply here: the mapped result has no query and is always materialized.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <typeparam name="U"></typeparam>
        /// <param name="query"></param>
        /// <param name="pagedRequest"></param>
        /// <param name="applyPagination"></param>
        /// <param name="returnQueryOnly"></param>
        /// <param name="returnResultsOnly"></param>
        /// <returns></returns>
        public async Task<PagedResult<U>> GetBySearchQuery<T, U>(IQueryable<T> query, PagedRequest<T, U> pagedRequest,
            bool applyPagination = false, bool returnQueryOnly = false, bool returnResultsOnly = false) where T : class, new() where U : class, new()
        {
            var result = SortNarrowAndSearch(query, pagedRequest, applyPagination);
            return await Task.FromResult(result.TransformResult(pagedRequest, result.ResultQuery));
        }

        /// <summary>
        /// <see cref="SortNarrowAndCount"/> with search as the narrowing step, shared by both GetBySearchQuery overloads
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="query">Query to search</param>
        /// <param name="pagedRequest">Request carrying SearchQuery, sorts and paging</param>
        /// <param name="applyPagination">Apply PageIndex/PageSize</param>
        /// <returns>Result with ResultQuery set and Results not filled</returns>
        private PagedResult<T> SortNarrowAndSearch<T>(IQueryable<T> query, BasePagedRequest pagedRequest, bool applyPagination) where T : class, new()
        {
            var result = SortNarrowAndCount(query, pagedRequest, q => SearchObject(q, pagedRequest), applyPagination);
            // Unlike GetFiltered, an unpaginated search result reports page index 0.
            result.PageIndex = applyPagination ? pagedRequest.PageIndex : default;
            return result;
        }

        /// <summary>
        /// Applies SearchQuery on to query
        /// Query form of <see cref="SearchObject{T}(BasePagedRequest)"/>
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="query">Query to search</param>
        /// <param name="request">Request carrying SearchQuery</param>
        /// <returns>Searched query, or query unchanged when SearchQuery is empty</returns>
        public IQueryable<T> SearchObject<T>(IQueryable<T> query, BasePagedRequest request) where T : class, new()
        {
            return string.IsNullOrEmpty(request.SearchQuery) ? query : query.Where(SearchObject<T>(request));
        }

        /// <summary>
        /// Builds the search predicate: SearchQuery matched against every searchable property of T, combined with OR
        /// Searchable properties come from GetSearchableProperties (ReFilterProperty UsedForSearchQuery)
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="request">Request carrying SearchQuery</param>
        /// <returns>Predicate; true (all rows) when SearchQuery is empty or T has no searchable properties</returns>
        public Expression<Func<T, bool>> SearchObject<T>(BasePagedRequest request) where T : class, new()
        {
            var predicate = PredicateBuilder.New<T>(true);

            List<PropertyInfo> searchableProperties;
            if (!string.IsNullOrEmpty(request.SearchQuery))
            {
                searchableProperties = typeof(T).GetSearchableProperties();

                if (searchableProperties.Any())
                {
                    var expressionBuilder = new ReFilterExpressionBuilder.ReFilterExpressionBuilder();
                    foreach (var property in searchableProperties)
                    {
                        var propertyFilterConfig = expressionBuilder.BuildSearchPropertyFilterConfig(property, request.SearchQuery);
                        var searchExpressions = expressionBuilder.BuildPredicate<T>(propertyFilterConfig);

                        searchExpressions.ForEach(searchExpression => predicate.Or(searchExpression));
                    }
                }
            }

            return predicate;
        }

        #endregion SearchQueries

        #region Sorts

        /// <summary>
        /// Calls a Queryable ordering method by name on a property given by name
        /// Used for both first and subsequent sorts: methodName picks OrderBy/OrderByDescending or ThenBy/ThenByDescending
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="source">Query to sort; must already be ordered when methodName is ThenBy/ThenByDescending</param>
        /// <param name="propertyName">Top-level property of T to sort by</param>
        /// <param name="methodName">Queryable method name, from SortDirection.GetOrderByNames</param>
        /// <returns>Ordered query</returns>
        private IOrderedQueryable<T> OrderBy<T>(IQueryable<T> source, string propertyName, string methodName) where T : class, new()
        {
            // LAMBDA: x => x.[PropertyName]
            var parameter = Expression.Parameter(typeof(T), "x");
            Expression property = Expression.Property(parameter, propertyName);
            var lambda = Expression.Lambda(property, parameter);

            // REFLECTION: source.OrderBy(x => x.Property)
            var orderByMethod = typeof(Queryable).GetMethods().First(x => x.Name == methodName && x.GetParameters().Length == 2);
            var orderByGeneric = orderByMethod.MakeGenericMethod(typeof(T), property.Type);
            var result = orderByGeneric.Invoke(null, new object[] { source, lambda });

            return (IOrderedQueryable<T>)result;
        }

        /// <summary>
        /// Sorts query by every PFC with a SortDirection, in list order (first one OrderBy, the rest ThenBy)
        /// HasSpecialSort properties (exact name or "Prop.Sub" prefix) go to the custom IReSortBuilder; the rest are sorted by property name
        /// </summary>
        /// <typeparam name="T">Entity type</typeparam>
        /// <param name="query">Query to sort</param>
        /// <param name="propertyFilterConfigs">PFCs; at least one must have a SortDirection</param>
        /// <param name="where">Request Where; merged with PFC values into the filter request passed to custom sort builders</param>
        /// <returns>Sorted query</returns>
        public IQueryable<T> SortObject<T>(IQueryable<T> query, List<PropertyFilterConfig> propertyFilterConfigs, JObject where = null) where T : class, new()
        {
            // Built lazily - only special sorts need it, and types without them shouldn't require a filter type match.
            // Built the same way as in FilterObject so sort and filter builders see the same object.
            IReFilterRequest filterRequest = null;
            var filterRequestBuilt = false;
            IReFilterRequest GetFilterRequest()
            {
                if (!filterRequestBuilt)
                {
                    filterRequest = MergeFilterObject(where, propertyFilterConfigs ?? new List<PropertyFilterConfig>(),
                        reFilterTypeMatcher.GetMatchingType<T>()) as IReFilterRequest;
                    filterRequestBuilt = true;
                }
                return filterRequest;
            }

            var sortObjectType = reSortConfigBuilder.GetMatchingType<T>();
            var specialSortProperties = sortObjectType.GetSpecialSortProperties();

            var realSorts = propertyFilterConfigs
                .Where(pfc => pfc.SortDirection.HasValue)
                .ToList();

            var firstSort = realSorts.First();

            IOrderedQueryable<T> orderedQuery;
            string methodName = "";

            if (specialSortProperties.Any(ssp => ssp.Name.Equals(firstSort.PropertyName) || firstSort.PropertyName.StartsWith(ssp.Name + ".")))
            {
                var sortBuilder = reSortConfigBuilder.GetMatchingSortBuilder<T>();
                orderedQuery = sortBuilder.BuildSortedQuery(query, firstSort, realSorts, GetFilterRequest(), true);
            }
            else
            {
                methodName = firstSort.SortDirection.Value.GetOrderByNames();
                orderedQuery = OrderBy(query, firstSort.PropertyName, methodName);
            }

            foreach (var sort in realSorts.Skip(1))
            {
                if (specialSortProperties.Any(ssp => ssp.Name.Equals(sort.PropertyName) || sort.PropertyName.StartsWith(ssp.Name + ".")))
                {
                    var sortBuilder = reSortConfigBuilder.GetMatchingSortBuilder<T>();
                    orderedQuery = sortBuilder.BuildSortedQuery(orderedQuery, sort, realSorts, GetFilterRequest());
                }
                else
                {
                    methodName = sort.SortDirection.Value.GetOrderByNames(true);
                    orderedQuery = OrderBy(orderedQuery, sort.PropertyName, methodName);
                }
            }

            return orderedQuery;
        }

        #endregion Sorts
    }
}
