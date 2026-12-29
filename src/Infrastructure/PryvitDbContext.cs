using Microsoft.EntityFrameworkCore;
using Domain;

namespace Infrastructure;

public class PryvitDbContext(DbContextOptions<PryvitDbContext> options) : DbContext(options)
{
    public DbSet<Word> Words => Set<Word>();
    public DbSet<WordGroup> WordGroups => Set<WordGroup>();
    public DbSet<WordReview> WordReviews => Set<WordReview>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Word>(word =>
        {
            word.Property(w => w.Ukrainian).HasMaxLength(Word.MaxTextLength);
            word.Property(w => w.Translation).HasMaxLength(Word.MaxTextLength);
            word.Property(w => w.AudioBlobName).HasMaxLength(100);
            word.Property(w => w.Sentence).HasMaxLength(Word.MaxSentenceLength);
            word.Property(w => w.SentenceTranslation).HasMaxLength(Word.MaxSentenceLength);
            word.Property(w => w.SentenceForm).HasMaxLength(Word.MaxTextLength);
            word.Property(w => w.SentenceAudioBlobName).HasMaxLength(100);
            word.HasIndex(w => new { w.OwnerId, w.Ukrainian }).IsUnique();
            word.HasMany(w => w.Groups).WithMany();
            word.HasMany(w => w.Reviews).WithOne().HasForeignKey(r => r.WordId);
        });
        modelBuilder.Entity<WordReview>().HasKey(r => new { r.WordId, r.Direction });
        modelBuilder.Entity<WordGroup>(group =>
        {
            group.Property(g => g.Name).HasMaxLength(WordGroup.MaxNameLength);
            group.HasIndex(g => new { g.OwnerId, g.Name }).IsUnique();
        });
    }
}
