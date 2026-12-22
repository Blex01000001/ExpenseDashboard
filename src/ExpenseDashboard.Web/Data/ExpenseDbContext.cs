using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace ExpenseDashboard.Web.Data;

public class ExpenseDbContext(DbContextOptions<ExpenseDbContext> options) : DbContext(options)
{
    public DbSet<Transaction> Transactions => Set<Transaction>();

    public DbSet<KeywordRule> KeywordRules => Set<KeywordRule>();

    public DbSet<CategoryMapping> CategoryMappings => Set<CategoryMapping>();

    public DbSet<Budget> Budgets => Set<Budget>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasIndex(t => t.ExternalId).IsUnique();
            entity.HasIndex(t => t.Date);

            entity.Property(t => t.Category).HasMaxLength(100);
            entity.Property(t => t.MajorCategory).HasMaxLength(100);
            entity.Property(t => t.Currency).HasMaxLength(3);
            entity.Property(t => t.Member).HasMaxLength(100);
            entity.Property(t => t.Account).HasMaxLength(100);
            entity.Property(t => t.Tags).HasMaxLength(200);
            entity.Property(t => t.Type).HasConversion<string>().HasMaxLength(10);
        });

        modelBuilder.Entity<KeywordRule>(entity =>
        {
            entity.HasIndex(r => r.Name).IsUnique();
            entity.Property(r => r.Name).HasMaxLength(KeywordRule.MaxNameLength);
        });

        modelBuilder.Entity<CategoryMapping>(entity =>
        {
            entity.HasIndex(m => m.Category).IsUnique();
            entity.Property(m => m.Category).HasMaxLength(CategoryMapping.MaxNameLength);
            entity.Property(m => m.MajorCategory).HasMaxLength(CategoryMapping.MaxNameLength);
        });

        modelBuilder.Entity<Budget>(entity =>
        {
            entity.HasIndex(b => new { b.Currency, b.MajorCategory }).IsUnique();
            entity.Property(b => b.Currency).HasMaxLength(3);
            entity.Property(b => b.MajorCategory).HasMaxLength(CategoryMapping.MaxNameLength);
        });
    }
}
