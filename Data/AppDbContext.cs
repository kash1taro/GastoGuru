using GastoGuru.Models;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Expense> Expenses { get; set; } = null!;
}