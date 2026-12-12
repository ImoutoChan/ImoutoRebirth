using System.Data;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Common.Domain.EntityFrameworkCore;
using ImoutoRebirth.Common.EntityFrameworkCore.TimeTrack;
using ImoutoRebirth.Lilin.DataAccess.Entities;
using ImoutoRebirth.Lilin.Domain.TextSourcesAggregate;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.DataAccess;

public class LilinDbContext : DbContext, IUnitOfWork
{
    private readonly IEventStorage _eventStorage;

    public required DbSet<TagTypeEntity> TagTypes { get; set; }

    public required DbSet<TagEntity> Tags { get; set; }

    public required DbSet<NoteEntity> Notes { get; set; }

    public required DbSet<FileTagEntity> FileTags { get; set; }

    public required DbSet<FileAlternativeEntity> FileAlternatives { get; set; }

    public required DbSet<AlternativeFileMetadataEntity> AlternativeFileMetadata { get; set; }

    public required DbSet<AppliedFileAlternativeEntity> AppliedFileAlternatives { get; set; }

    public required DbSet<TagAliasEntity> TagAliases { get; set; }

    public required DbSet<TagSourceEntity> TagSources { get; set; }

    public LilinDbContext(DbContextOptions<LilinDbContext> options, IEventStorage eventStorage) : base(options) 
        => _eventStorage = eventStorage;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FileAlternativeEntity>(b =>
        {
            b.HasKey(x => x.AlternativeFileId);
            b.Property(x => x.AlternativeFileId).ValueGeneratedNever();
            b.Property(x => x.Md5).HasMaxLength(32);
            b.HasIndex(x => new { x.FileId, x.Position });
        });

        modelBuilder.Entity<AlternativeFileMetadataEntity>(b =>
        {
            b.HasKey(x => new { x.AlternativeFileId, x.Source });
            b.Property(x => x.Metadata).HasColumnType("jsonb");
            b.HasOne<FileAlternativeEntity>().WithMany().HasForeignKey(x => x.AlternativeFileId);
        });

        modelBuilder.Entity<AppliedFileAlternativeEntity>(b =>
        {
            b.HasKey(x => new { x.FileId, x.Source });
            b.HasOne<AlternativeFileMetadataEntity>().WithMany()
                .HasForeignKey(x => new { x.AlternativeFileId, x.Source });
        });

        modelBuilder.Entity<FileTagEntity>(b =>
        {
            b.HasOne(x => x.Tag)
                .WithMany(x => x.FileTags)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => new {x.FileId});
            b.HasIndex(x => new {x.TagId});
            b.HasIndex(x => new {x.TagId, x.Value});
            b.HasOne(x => x.TagSource)
                .WithMany()
                .HasForeignKey(x => x.Source)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => new {x.Source, x.TagId});
            b.HasIndex(x => new {x.FileId, x.TagId, x.Source});
            b.HasIndex(x => x.AddedOn);
        });

        modelBuilder.Entity<TagEntity>(b =>
        {
            b.HasOne(x => x.Type)
                .WithMany(x => x.Tags)
                .IsRequired()
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => new {x.Name});
            b.HasIndex(x => x.Count);
            b.Property(x => x.Count).HasDefaultValue(0);

            b.HasIndex(x => new { x.TypeId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<TagAliasEntity>(b =>
        {
            b.HasKey(x => new {x.TagId, x.AliasTagId});

            b.HasOne(x => x.Tag)
                .WithMany()
                .HasForeignKey(x => x.TagId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            b.HasOne(x => x.AliasTag)
                .WithMany()
                .HasForeignKey(x => x.AliasTagId)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade);

            b.HasIndex(x => x.AliasTagId);
        });

        modelBuilder.Entity<NoteEntity>(b =>
        {
            b.HasIndex(x => x.FileId);
        });

        modelBuilder.Entity<TagSourceEntity>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(TextSources.MaxNameLength);
        });

        modelBuilder.Entity<TagTypeEntity>(b =>
        {
            b.HasIndex(x => x.Name).IsUnique();
        });
    }

    public async Task SaveEntitiesAsync(CancellationToken cancellationToken = default)
    {
        await SaveChangesAsync(cancellationToken);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.TrackImplicitTimeBeforeSaveChanges();

        return base.SaveChangesAsync(cancellationToken);
    }

    public async Task<ITransaction> CreateTransactionAsync(IsolationLevel isolationLevel)
    {
        if (Database.CurrentTransaction != null)
            return new EmptyTransaction();

        return new DbTransaction(await Database.BeginTransactionAsync(isolationLevel));
    }
}
