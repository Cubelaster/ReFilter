using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using ReFilter.Models;

namespace ReFilter.ReSearchBuilder
{
    public interface IReSearchBuilder<T> where T : class, new()
    {
        /// <summary>
        /// Builds search predicates for the HasSpecialSearch properties of T
        /// Called once per search; every returned predicate is OR'd with the default search predicates
        /// </summary>
        /// <param name="searchQuery">The request's SearchQuery; never null or empty here</param>
        /// <param name="propertyFilterConfigs">All request PFCs, as sent; they only enrich how a property is searched, never whether it is</param>
        /// <param name="query">The query being searched; null when SearchObject was called without one</param>
        List<Expression<Func<T, bool>>> BuildPredicates(string searchQuery, List<PropertyFilterConfig> propertyFilterConfigs, IQueryable<T> query = null);
    }
}
