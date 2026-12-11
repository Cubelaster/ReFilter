using System;
using System.Collections.Generic;
using System.Linq;
using ReFilter.Models;

namespace ReFilter.Extensions
{
    public static class PagedResultExtensions
    {
        public static PagedResult<T> ApplyReturnOptions<T>(this PagedResult<T> pagedResult, PagedRequest pagedRequest) where T : class, new()
        {
            pagedResult.Results = pagedRequest.ReturnResults ? pagedResult.ResultQuery.ToList() : new List<T>();
            pagedResult.ResultQuery = pagedRequest.ReturnQuery ? pagedResult.ResultQuery : null;
            return pagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, Func<List<T>, List<U>> mapFunction) where T : new() where U : new()
        {
            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount
            };

            newPagedResult.Results = mapFunction(pagedResult.Results ?? new List<T>());

            return newPagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, Func<IQueryable<T>, List<U>> mapFunction) where T : new() where U : new()
        {
            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount
            };

            newPagedResult.Results = mapFunction(pagedResult.ResultQuery);

            return newPagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, PagedRequest<T, U> pagedRequest, IQueryable<T> query) where T : class, new() where U : class, new()
        {
            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount
            };

            newPagedResult.Results = pagedRequest.MappingFunction != null ?
                pagedRequest.MappingFunction(query.ToList())
                : pagedRequest.MappingProjection(query);

            return newPagedResult;
        }
    }
}
