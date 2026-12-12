using System.Data;
using ImoutoRebirth.Common.Domain;
using ImoutoRebirth.Common.Domain.EntityFrameworkCore;
using ImoutoRebirth.Common.EntityFrameworkCore.TimeTrack;
using ImoutoRebirth.Room.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Room.Database;

public class RoomDbContext : DbContext, IUnitOfWork
{
    private readonly IEventStorage _eventStorage;

    public RoomDbContext(DbContextOptions options, IEventStorage eventStorage) : base(options)
    {
        _eventStorage = eventStorage;
    }

    public required DbSet<CollectionEntity> Collections { get; set; }

    public required DbSet<SourceFolderEntity> SourceFolders { get; set; }

    public required DbSet<DestinationFolderEntity> DestinationFolders { get; set; }

    public required DbSet<CollectionFileEntity> CollectionFiles { get; set; }

    public required DbSet<CollectionFileAlternativeEntity> CollectionFileAlternatives { get; set; }

    public required DbSet<IntegrityReportEntity> IntegrityReports { get; set; }

    public required DbSet<IntegrityReportCollectionEntity> IntegrityReportCollections { get; set; }

    public required DbSet<IntegrityReportFileStatusEntity> IntegrityReportFileStatuses { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        BuildSourceFolderEntity(modelBuilder);
        BuildDestinationFolderEntity(modelBuilder);
        BuildCollectionFileEntity(modelBuilder);
        BuildCollectionFileAlternativeEntity(modelBuilder);
        BuildIntegrityReport(modelBuilder);

        base.OnModelCreating(modelBuilder);
    }

    public async Task SaveEntitiesAsync(CancellationToken ct = default)
    {
        await SaveChangesAsync(ct);

        foreach (var domainEvent in ChangeTracker
                     .Entries()
                     .Select(x => x.Entity)
                     .OfType<Entity>()
                     .SelectMany(x => x.Events))
        {
            _eventStorage.Add(domainEvent);
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        ChangeTracker.TrackImplicitTimeBeforeSaveChanges();

        return base.SaveChangesAsync(ct);
    }

    public async Task<ITransaction> CreateTransactionAsync(IsolationLevel isolationLevel)
    {
        if (Database.CurrentTransaction != null)
            return new EmptyTransaction();

        return new DbTransaction(await Database.BeginTransactionAsync(isolationLevel));
    }

    private static void BuildDestinationFolderEntity(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<DestinationFolderEntity>()
            .Property(x => x.FormatErrorSubfolder)
            .HasDefaultValue("!FormatError");

        modelBuilder
            .Entity<DestinationFolderEntity>()
            .Property(x => x.HashErrorSubfolder)
            .HasDefaultValue("!HashError");

        modelBuilder
            .Entity<DestinationFolderEntity>()
            .Property(x => x.WithoutHashErrorSubfolder)
            .HasDefaultValue("!WithoutHashError");
    }

    private static void BuildSourceFolderEntity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SourceFolderEntity>()
            .Property<string>("_supportedExtensions")
            .HasColumnName("SupportedExtensions");
    }

    private static void BuildCollectionFileEntity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(entity => entity.Path);

        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(entity => entity.Md5);

        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(entity => entity.IsRemoved);
            
        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(entity => new
            {
                entity.CollectionId, 
                entity.Md5, 
                entity.IsRemoved
            })
            .HasFilter($"NOT \"{nameof(CollectionFileEntity.IsRemoved)}\"")
            .IsUnique();

        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(x => new { x.AddedOn, x.Id })
            .HasFilter($"NOT \"{nameof(CollectionFileEntity.IsRemoved)}\"");

        modelBuilder.Entity<CollectionFileEntity>()
            .HasIndex(x => new { x.CollectionId, x.AddedOn, x.Id })
            .HasFilter($"NOT \"{nameof(CollectionFileEntity.IsRemoved)}\"");

        modelBuilder.Entity<CollectionFileEntity>()
            .HasQueryFilter(x => !x.IsRemoved);
    }

    private static void BuildCollectionFileAlternativeEntity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CollectionFileAlternativeEntity>(builder =>
        {
            builder.Property(x => x.Md5).HasMaxLength(32);
            builder.HasIndex(x => new { x.CollectionFileId, x.Md5 }).IsUnique();
            builder.HasOne<CollectionFileEntity>().WithMany().HasForeignKey(x => x.CollectionFileId);
        });
    }

    private static void BuildIntegrityReport(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<IntegrityReportEntity>(builder =>
        {
            builder.ToTable("IntegrityReports");
            builder.HasKey(x => x.ReportId);

            builder.HasMany(x => x.Collections)
                .WithOne(x => x.Report)
                .HasForeignKey(x => x.ReportId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IntegrityReportCollectionEntity>(builder =>
        {
            builder.ToTable("IntegrityReportCollections");
            builder.HasKey(x => new { x.ReportId, x.CollectionId });

            builder.HasMany(x => x.FileStatuses)
                .WithOne(x => x.Collection)
                .HasForeignKey(x => new { x.ReportId, x.CollectionId })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IntegrityReportFileStatusEntity>(builder =>
        {
            builder.ToTable("IntegrityReportFileStatuses");
            builder.HasKey(x => new { x.ReportId, x.CollectionId, x.FileId });
        });
    }


}
