using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace CampusTix.Api.Data
{
    /// <summary>
    /// Generic data access for one entity type. Controllers depend on this interface instead of
    /// the DbContext, so they can be unit-tested with Moq (a fake repository).
    /// </summary>
    public interface IRepository<T> where T : class
    {
        Task<List<T>> ListAsync(QueryOptions<T> options);
        Task<T?> GetAsync(int id);
        Task<T?> GetAsync(QueryOptions<T> options);
        Task<bool> AnyAsync(Expression<Func<T, bool>> where);
        void Insert(T entity);
        void Update(T entity);
        void Delete(T entity);
        Task SaveAsync();
    }

    /// <summary>EF Core implementation of <see cref="IRepository{T}"/>.</summary>
    public class Repository<T> : IRepository<T> where T : class
    {
        protected AppDbContext context { get; set; }
        private DbSet<T> dbset { get; set; }

        public Repository(AppDbContext ctx)
        {
            context = ctx;
            dbset = context.Set<T>();
        }

        public virtual Task<List<T>> ListAsync(QueryOptions<T> options) => BuildQuery(options).ToListAsync();

        public virtual async Task<T?> GetAsync(int id) => await dbset.FindAsync(id);

        public virtual Task<T?> GetAsync(QueryOptions<T> options) => BuildQuery(options).FirstOrDefaultAsync();

        public virtual Task<bool> AnyAsync(Expression<Func<T, bool>> where) => dbset.AnyAsync(where);

        public virtual void Insert(T entity) => dbset.Add(entity);

        public virtual void Update(T entity) => dbset.Update(entity);

        public virtual void Delete(T entity) => dbset.Remove(entity);

        public virtual Task SaveAsync() => context.SaveChangesAsync();

        private IQueryable<T> BuildQuery(QueryOptions<T> options)
        {
            IQueryable<T> query = dbset;
            foreach (string include in options.GetIncludes())
            {
                query = query.Include(include);
            }
            if (options.HasWhere)
            {
                query = query.Where(options.Where!);
            }
            if (options.HasOrderBy)
            {
                query = options.OrderByDescending
                    ? query.OrderByDescending(options.OrderBy!)
                    : query.OrderBy(options.OrderBy!);
            }
            return query;
        }
    }
}
