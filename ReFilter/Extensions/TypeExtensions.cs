using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ReFilter.Attributes;

namespace ReFilter.Extensions
{
    public static class TypeExtensions
    {
        public static List<PropertyInfo> GetSearchableProperties(this Type type)
        {
            return type.GetProperties()
                .Where(p => p.GetCustomAttributes().OfType<ReFilterProperty>().Any(e => e.UsedForSearchQuery && !e.HasSpecialSearch))
                .ToList();
        }

        public static List<PropertyInfo> GetSpecialSearchProperties(this Type type)
        {
            return type.GetProperties()
                .Where(p => p.GetCustomAttributes().OfType<ReFilterProperty>().Any(e => e.UsedForSearchQuery && e.HasSpecialSearch))
                .ToList();
        }

        public static List<PropertyInfo> GetSpecialFilterProperties(this Type type)
        {
            return type.GetProperties()
                .Where(p => p.GetCustomAttributes().OfType<ReFilterProperty>().Any(e => e.HasSpecialFilter))
                .ToList();
        }

        public static List<PropertyInfo> GetSpecialSortProperties(this Type type)
        {
            return type.GetProperties()
                .Where(p => p.GetCustomAttributes().OfType<ReFilterProperty>().Any(e => e.HasSpecialSort))
                .ToList();
        }

        public static List<PropertyInfo> GetPropertiesToIgnore(this Type type)
        {
            return type.GetProperties()
                .Where(p => p.GetCustomAttributes().OfType<ReFilterProperty>().Any(e => e.Ignore))
                .ToList();
        }
    }
}
