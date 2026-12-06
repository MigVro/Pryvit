using Microsoft.EntityFrameworkCore;
using Pryvit.Domain;

namespace Pryvit.Infrastructure;

public class PryvitDbContext(DbContextOptions<PryvitDbContext> options) : DbContext(options)
{
    public DbSet<Word> Words => Set<Word>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Word>(word =>
        {
            word.Property(w => w.Ukrainian).HasMaxLength(Word.MaxTextLength);
            word.Property(w => w.Translation).HasMaxLength(Word.MaxTextLength);
            word.HasIndex(w => new { w.OwnerId, w.Ukrainian }).IsUnique();
        });
    }
}
