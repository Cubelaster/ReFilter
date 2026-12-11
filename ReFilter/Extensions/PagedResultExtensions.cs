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
            return pagedResult.ApplyReturnOptions(pagedRequest.ReturnResults, pagedRequest.ReturnQuery);
        }

        public static PagedResult<T> ApplyReturnOptions<T>(this PagedResult<T> pagedResult, bool returnResults, bool returnQuery) where T : class, new()
        {
            pagedResult.Results = returnResults ? [.. pagedResult.ResultQuery] : [];
            pagedResult.ResultQuery = returnQuery ? pagedResult.ResultQuery : null;
            return pagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, Func<List<T>, List<U>> mapFunction) where T : new() where U : new()
        {
            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount,
                Results = mapFunction(pagedResult.Results ?? new List<T>())
            };

            return newPagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, Func<IQueryable<T>, List<U>> mapFunction) where T : new() where U : new()
        {
            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount,
                Results = mapFunction(pagedResult.ResultQuery)
            };

            return newPagedResult;
        }

        public static PagedResult<U> TransformResult<U, T>(this PagedResult<T> pagedResult, PagedRequest<T, U> pagedRequest, IQueryable<T> query) where T : class, new() where U : class, new()
        {
            if (pagedRequest.MappingFunction is null && pagedRequest.MappingProjection is null)
            {
                throw new InvalidOperationException(
                    $"PagedRequest<{typeof(T).Name}, {typeof(U).Name}> has neither MappingFunction nor MappingProjection set; set one of them to map the results.");
            }

            var newPagedResult = new PagedResult<U>
            {
                PageCount = pagedResult.PageCount,
                PageIndex = pagedResult.PageIndex,
                PageSize = pagedResult.PageSize,
                RowCount = pagedResult.RowCount,
                Results = pagedRequest.MappingFunction != null ?
                    pagedRequest.MappingFunction([.. query])
                    : pagedRequest.MappingProjection(query)
            };

            return newPagedResult;
        }
    }
}
