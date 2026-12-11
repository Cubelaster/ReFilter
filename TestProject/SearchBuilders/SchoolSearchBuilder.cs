using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using ReFilter.Enums;
using ReFilter.Models;
using ReFilter.ReSearchBuilder;
using TestProject.Models;

namespace TestProject.SearchBuilders
{
    /// <summary>
    /// Searches School.Country (marked HasSpecialSearch) by Country.Name
    /// A "Country.Name" PFC only changes how the name is matched (Equals instead of the default Contains)
    /// Generic because types deriving from School (College) inherit the HasSpecialSearch property and need their own builder
    /// </summary>
    internal class SchoolSearchBuilder<T> : IReSearchBuilder<T> where T : School, new()
    {
        public List<Expression<Func<T, bool>>> BuildPredicates(string searchQuery, List<PropertyFilterConfig> propertyFilterConfigs, IQueryable<T> query = null)
        {
            var search = searchQuery.ToLower();
            var exactMatch = propertyFilterConfigs?
                .Any(pfc => pfc.PropertyName == $"{nameof(School.Country)}.{nameof(Country.Name)}" && pfc.OperatorComparer == OperatorComparer.Equals) ?? false;

            Expression<Func<T, bool>> predicate = exactMatch
                ? e => e.Country != null && e.Country.Name.ToLower() == search
                : e => e.Country != null && e.Country.Name.ToLower().Contains(search);

            return new List<Expression<Func<T, bool>>> { predicate };
        }
    }
}
