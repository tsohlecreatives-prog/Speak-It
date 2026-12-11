using EnglishSchool.Modules.Learning.Domain;
using EnglishSchool.SharedKernel.Outbox;
using EnglishSchool.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EnglishSchool.Modules.Learning.Infrastructure;

/// <summary>
/// Learning's data, in the <c>learning</c> schema. Progress is account data, so it is filtered to the caller's account
/// by default (fail closed). Other modules' lookups lift the filter with <c>IgnoreQueryFilters()</c>.
/// </summary>
public sealed class LearningModuleDbContext(DbContextOptions<LearningModuleDbContext> options, ICurrentAccount currentAccount)
    : DbContext(options)
{
    public const string Schema = "learning";

    public DbSet<ItemProgress> Progress => Set<ItemProgress>();

    public DbSet<Note> Notes => Set<Note>();

    private Guid? CurrentAccountId => currentAccount.AccountId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<ItemProgress>(b =>
        {
            b.ToTable("item_progress");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id).ValueGeneratedNever();
            b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            b.Ignore(p => p.DomainEvents);

            b.HasIndex(p => new { p.LearnerId, p.LessonItemId }).IsUnique().HasDatabaseName("ux_item_progress_learner_item");
            b.HasIndex(p => p.AccountId);
            b.HasIndex(p => p.EnrolmentId);

            b.HasQueryFilter(p => CurrentAccountId != null && p.AccountId == CurrentAccountId);
        });

        modelBuilder.Entity<Note>(b =>
        {
            b.ToTable("notes");
            b.HasKey(n => n.Id);
            b.Property(n => n.Id).ValueGeneratedNever();
            b.Property(n => n.Body).HasMaxLength(Note.MaxLength);
            b.HasIndex(n => new { n.LearnerId, n.LessonItemId });
            b.HasIndex(n => n.AccountId);

            b.HasQueryFilter(n => CurrentAccountId != null && n.AccountId == CurrentAccountId);
        });

                modelBuilder.AddOutbox();
    }
}

internal static class LearningDbOptions
{
    public static DbContextOptionsBuilder UseLearningDatabase(this DbContextOptionsBuilder builder, string connectionString) =>
        builder
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", LearningModuleDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}

/// <summary>Lets <c>dotnet ef</c> build the context without the app (migrations only; never connects).</summary>
internal sealed class LearningDesignTimeFactory : IDesignTimeDbContextFactory<LearningModuleDbContext>
{
    public LearningModuleDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<LearningModuleDbContext>();
        builder.UseLearningDatabase("Host=localhost;Database=englishschool_design_time");
        return new LearningModuleDbContext(builder.Options, new NoAccount());
    }

    private sealed class NoAccount : ICurrentAccount
    {
        public Guid? UserId => null;

        public Guid? AccountId => null;
    }
}
