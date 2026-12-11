using System;
using ReFilter.ReFilterBuilder;
using ReFilter.ReSearchBuilder;

namespace ReFilter.ReFilterTypeMatcher
{
    public interface IReFilterConfigBuilder
    {
        Type GetMatchingType<T>() where T : class, new();
        IReFilterBuilder<T> GetMatchingFilterBuilder<T>() where T : class, new();

        /// <summary>
        /// Custom search builder for T; required only when T has HasSpecialSearch properties
        /// Default implementation keeps existing config builders compiling
        /// </summary>
        IReSearchBuilder<T> GetMatchingSearchBuilder<T>() where T : class, new() => null;
    }
}
