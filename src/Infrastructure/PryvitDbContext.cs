using Microsoft.EntityFrameworkCore;
using Domain;

namespace Infrastructure;

public class PryvitDbContext(DbContextOptions<PryvitDbContext> options) : DbContext(options)
{
    public DbSet<Word> Words => Set<Word>();
    public DbSet<WordGroup> WordGroups => Set<WordGroup>();
    public DbSet<WordReview> WordReviews => Set<WordReview>();
    public DbSet<StressForm> StressForms => Set<StressForm>();
    public DbSet<NounForm> NounForms => Set<NounForm>();
    public DbSet<NounGender> NounGenders => Set<NounGender>();
    public DbSet<VerbForm> VerbForms => Set<VerbForm>();
    public DbSet<AdjectiveForm> AdjectiveForms => Set<AdjectiveForm>();
    public DbSet<VerbPartner> VerbPartners => Set<VerbPartner>();
    public DbSet<ImportedWord> ImportedWords => Set<ImportedWord>();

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
            word.HasIndex(w => new { w.OwnerId, w.Ukrainian, w.Translation }).IsUnique().HasFilter(null);
            word.HasMany(w => w.Groups).WithMany();
            word.HasMany(w => w.Reviews).WithOne().HasForeignKey(r => r.WordId);
        });
        modelBuilder.Entity<ImportedWord>(word =>
        {
            word.Property(w => w.Ukrainian).HasMaxLength(Word.MaxTextLength);
            word.Property(w => w.Translation).HasMaxLength(Word.MaxTextLength);
            word.HasIndex(w => new { w.OwnerId, w.Ukrainian, w.Translation }).IsUnique().HasFilter(null);
        });
        modelBuilder.Entity<StressForm>(form =>
        {
            form.HasKey(f => f.Plain);
            // The keys arrive normalized; a linguistic collation could treat two of them as one.
            form.Property(f => f.Plain).HasMaxLength(StressForm.MaxLength).UseCollation("Latin1_General_100_BIN2");
            form.Property(f => f.Stressed).HasMaxLength(StressForm.MaxLength);
        });
        modelBuilder.Entity<NounForm>(form =>
        {
            form.HasKey(f => new { f.Lemma, f.Case, f.Number, f.Form });
            // Lemma keeps the default collation: it is compared with Words.Ukrainian.
            form.Property(f => f.Lemma).HasMaxLength(NounForm.MaxLength);
            form.Property(f => f.Form).HasMaxLength(NounForm.MaxLength).UseCollation("Latin1_General_100_BIN2");
        });
        modelBuilder.Entity<NounGender>(noun =>
        {
            noun.HasKey(n => n.Lemma);
            noun.Property(n => n.Lemma).HasMaxLength(NounForm.MaxLength);
        });
        modelBuilder.Entity<VerbForm>(form =>
        {
            form.HasKey(f => new { f.Lemma, f.Tense, f.Subject, f.Form });
            // As for NounForm: Lemma is compared with Words.Ukrainian, and stress marks tell forms apart.
            form.Property(f => f.Lemma).HasMaxLength(VerbForm.MaxLemmaLength);
            form.Property(f => f.Form).HasMaxLength(VerbForm.MaxLength).UseCollation("Latin1_General_100_BIN2");
        });
        modelBuilder.Entity<AdjectiveForm>(form =>
        {
            form.HasKey(f => new { f.Lemma, f.Case, f.Gender, f.Form });
            // As for NounForm: Lemma is compared with Words.Ukrainian, and stress marks tell forms apart.
            form.Property(f => f.Lemma).HasMaxLength(AdjectiveForm.MaxLength);
            form.Property(f => f.Form).HasMaxLength(AdjectiveForm.MaxLength).UseCollation("Latin1_General_100_BIN2");
        });
        modelBuilder.Entity<VerbPartner>(partner =>
        {
            partner.HasKey(p => new { p.Lemma, p.Partner });
            partner.Property(p => p.Lemma).HasMaxLength(VerbForm.MaxLemmaLength);
            partner.Property(p => p.Partner).HasMaxLength(VerbForm.MaxLength).UseCollation("Latin1_General_100_BIN2");
        });
        modelBuilder.Entity<WordReview>().HasKey(r => new { r.WordId, r.Direction });
        modelBuilder.Entity<WordGroup>(group =>
        {
            group.Property(g => g.Name).HasMaxLength(WordGroup.MaxNameLength);
            group.HasIndex(g => new { g.OwnerId, g.Name }).IsUnique();
        });
    }
}
