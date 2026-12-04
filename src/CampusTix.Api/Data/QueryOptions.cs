using System.Linq.Expressions;

namespace CampusTix.Api.Data
{
    /// <summary>
    /// Describes a query for <see cref="IRepository{T}"/>: which related entities to load,
    /// how to filter and how to sort.
    /// </summary>
    public class QueryOptions<T>
    {
        private string[] includes = Array.Empty<string>();

        /// <summary>Filter, e.g. <c>b =&gt; b.UserId == id</c>.</summary>
        public Expression<Func<T, bool>>? Where { get; set; }

        /// <summary>Sort key, e.g. <c>e =&gt; e.StartsAt</c>.</summary>
        public Expression<Func<T, object>>? OrderBy { get; set; }

        public bool OrderByDescending { get; set; }

        /// <summary>Related entities to load, comma separated, e.g. "Event.Hall, Hall".</summary>
        public string Includes
        {
            set => includes = value.Replace(" ", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        }

        public string[] GetIncludes() => includes;

        public bool HasWhere => Where != null;

        public bool HasOrderBy => OrderBy != null;
    }
}
