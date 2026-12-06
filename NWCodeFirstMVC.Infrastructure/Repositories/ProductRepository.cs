using Microsoft.EntityFrameworkCore;
using NWCodeFirstMVC.Infrastructure.PgModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NWCodeFirstMVC.Infrastructure.Repositories
{
    public class ProductRepository : GenericRepository<Product>
    {
        public ProductRepository(PgNwContext dc) : base(dc) { }

        /// <summary>
        /// WHAT: products whose name CONTAINS the text, ignoring case ("cho" finds "Chocolade").
        /// WHY:  lets the search box ask the database instead of downloading every product.
        /// HOW:  ILike is Postgres's case-insensitive LIKE. EF sends `name` as a PARAMETER,
        ///       never glued into the SQL, so typing SQL into the box can't hurt the database.
        /// </summary>
        public async Task<List<Product>> SearchByNameAsync(string name)
        {
            return await _dc.Set<Product>()
                .Where(p => !p.IsDeleted && EF.Functions.ILike(p.ProductName, $"%{name}%"))
                .OrderBy(p => p.ProductName)
                .ToListAsync();
        }
    }
}
