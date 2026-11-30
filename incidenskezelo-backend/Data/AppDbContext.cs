using incidenskezelo_backend.Models;
using incidenskezelo_backend.Models.AI;
using incidenskezelo_backend.Models.Incident;
using incidenskezelo_backend.Models.Incident.Changes;
using incidenskezelo_backend.Models.Incident.Comments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace incidenskezelo_backend.Data
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        public DbSet<Service> Services => Set<Service>();

        public DbSet<Event> Events => Set<Event>();

        public DbSet<RejectedEvent> RejectedEvents => Set<RejectedEvent>();

        public DbSet<User> Users => Set<User>();

        public DbSet<Incident> Incidents => Set<Incident>();

        public DbSet<IncidentCreation> IncidentCreations => Set<IncidentCreation>();

        public DbSet<IncidentStatusChange> IncidentStatusChanges => Set<IncidentStatusChange>();

        public DbSet<IncidentTitleChange> IncidentTitleChanges => Set<IncidentTitleChange>();

        public DbSet<IncidentDescriptionChange> IncidentDescriptionChanges => Set<IncidentDescriptionChange>();

        public DbSet<IncidentPriorityChange> IncidentPriorityChanges => Set<IncidentPriorityChange>();

        public DbSet<IncidentAssigneeChange> IncidentAssigneeChanges => Set<IncidentAssigneeChange>();

        public DbSet<IncidentEventLink> IncidentEventLinks => Set<IncidentEventLink>();

        public DbSet<IncidentComment> IncidentComments => Set<IncidentComment>();

        public DbSet<IncidentCommentCreation> IncidentCommentCreations => Set<IncidentCommentCreation>();

        public DbSet<IncidentCommentBodyChange> IncidentCommentBodyChanges => Set<IncidentCommentBodyChange>();
        public DbSet<StoredIncidentAnalysis> StoredIncidentAnalyses =>
            Set<StoredIncidentAnalysis>();

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<Enum>()
                .HaveConversion<string>()
                .HaveMaxLength(50);

            configurationBuilder.Properties<DateTime>()
                .HaveConversion(typeof(AsUtcConverter));

            configurationBuilder.Properties<DateTime>()
                .HaveConversion(typeof(AsUtcConverter));
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Service>(entity =>
            {
                entity.ToTable("Service", table =>
                    table.HasCheckConstraint("CK_Service_Kind", InList<ServiceKind>("Kind")));
                entity.Property(service => service.Code).HasMaxLength(50);
                entity.Property(service => service.Name).HasMaxLength(100);
                entity.HasIndex(service => service.Code).IsUnique();
                entity.HasData(
                    new Service { ServiceId = 1, Code = "postgres-main", Name = "Main database", Kind = ServiceKind.Database },
                    new Service { ServiceId = 2, Code = "orders-api", Name = "Orders API", Kind = ServiceKind.Api },
                    new Service { ServiceId = 3, Code = "batch-worker", Name = "Batch worker", Kind = ServiceKind.Worker },
                    new Service { ServiceId = 4, Code = "web-portal", Name = "Web portal", Kind = ServiceKind.WebApp },
                    new Service { ServiceId = 5, Code = "file-ingest", Name = "File ingest", Kind = ServiceKind.Worker },
                    new Service { ServiceId = 6, Code = "payment-gw", Name = "Payment gateway", Kind = ServiceKind.External });
            });

            modelBuilder.Entity<Event>(entity =>
            {
                entity.ToTable("Event", table =>
                {
                    table.HasCheckConstraint("CK_Event_EventType", InList<EventType>("EventType"));
                    table.HasCheckConstraint("CK_Event_Severity", InList<Severity>("Severity"));
                    table.HasCheckConstraint("CK_Event_PayloadJson", "[PayloadJson] IS NULL OR ISJSON([PayloadJson]) = 1");
                });
                entity.Property(evt => evt.SourceEventId).HasMaxLength(100);
                entity.Property(evt => evt.CorrelationKey).HasMaxLength(100).IsRequired(false);
                entity.Property(evt => evt.Summary).HasMaxLength(500);
                entity.Property(evt => evt.OccurredAtUtc).HasPrecision(3);
                entity.Property(evt => evt.ReceivedAtUtc).HasPrecision(3);
                entity.HasIndex(evt => evt.SourceEventId).IsUnique();
                entity.HasOne(evt => evt.Service).WithMany().HasForeignKey(evt => evt.ServiceId).OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<RejectedEvent>(entity =>
            {
                entity.ToTable("RejectedEvent", table =>
                {
                    table.HasCheckConstraint("CK_RejectedEvent_Source", InList<RejectedEventSource>("Source"));
                    table.HasCheckConstraint("CK_RejectedEvent_Reason", InList<RejectedEventReason>("Reason"));
                });
                entity.Property(rejected => rejected.Error).HasMaxLength(1000);
                entity.Property(rejected => rejected.RawPayload).HasColumnType("nvarchar(max)");
                entity.Property(rejected => rejected.ReceivedAtUtc).HasPrecision(3);
            });
            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("AppUser", table =>
                    table.HasCheckConstraint("CK_AppUser_Role", InList<UserRole>("Role")));
                entity.Property(user => user.Name).HasMaxLength(UserLimits.NameMaxLength);
                entity.Property(user => user.Email).HasMaxLength(UserLimits.EmailMaxLength);
                entity.Property(user => user.PasswordHash).HasMaxLength(100);
                entity.Property(user => user.Role).HasConversion<string>().HasMaxLength(20);
                entity.Property(user => user.CreatedAtUtc).HasPrecision(3);
                entity.HasIndex(user => user.Email).IsUnique();
            });

            modelBuilder.Entity<StoredIncidentAnalysis>(entity =>
            {
                entity.ToTable("IncidentAnalysis", table =>
                    table.HasCheckConstraint(
                        "CK_IncidentAnalysis_ResultJson",
                        "ISJSON([ResultJson]) = 1"));

                entity.HasKey(analysis => analysis.AnalysisId);

                entity.Property(analysis => analysis.AnalysisId)
                    .UseIdentityColumn();

                entity.Property(analysis => analysis.ResultJson)
                    .HasColumnType("nvarchar(max)");

                entity.Property(analysis => analysis.AnalyzedAtUtc)
                    .HasPrecision(3);

                entity.HasIndex(analysis => new
                {
                    analysis.IncidentId,
                    analysis.AnalyzedAtUtc,
                    analysis.AnalysisId
                });

                entity.HasOne<Incident>()
                    .WithMany()
                    .HasForeignKey(analysis => analysis.IncidentId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(analysis => analysis.RequestedByUserId)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            var incident = modelBuilder.Entity<Incident>();

            incident.Property(i => i.Title).HasMaxLength(IncidentLimits.TitleMaxLength);
            incident.Property(i => i.Description).HasMaxLength(IncidentLimits.DescriptionMaxLength);

            incident.Property(i => i.TitleRevision).IsConcurrencyToken();
            incident.Property(i => i.DescriptionRevision).IsConcurrencyToken();
            incident.Property(i => i.PriorityRevision).IsConcurrencyToken();
            incident.Property(i => i.StatusRevision).IsConcurrencyToken();
            incident.Property(i => i.AssigneeRevision).IsConcurrencyToken();

            incident.HasIndex(i => i.PublicId).IsUnique();
            incident.HasIndex(i => i.Status);
            incident.HasIndex(i => i.Priority);

            modelBuilder.Entity<IncidentCreation>().HasIndex(c => c.OccurredAtUtc);
            modelBuilder.Entity<Event>().HasIndex(evt => new { evt.IncidentId, evt.ServiceId });
            modelBuilder.Entity<Event>().Property(evt => evt.IncidentId).IsConcurrencyToken();

            incident.HasMany(i => i.Events)
                .WithOne()
                .HasForeignKey(evt => evt.IncidentId)
                .OnDelete(DeleteBehavior.NoAction);

            incident.HasOne(i => i.Creation)
                .WithOne(c => c.Incident)
                .HasForeignKey<IncidentCreation>(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            incident.HasMany(i => i.StatusHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var statusChange = modelBuilder.Entity<IncidentStatusChange>();

            statusChange.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });

            incident.HasMany(i => i.TitleHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var titleChange = modelBuilder.Entity<IncidentTitleChange>();

            titleChange.Property(c => c.OldValue).HasMaxLength(IncidentLimits.TitleMaxLength);
            titleChange.Property(c => c.NewValue).HasMaxLength(IncidentLimits.TitleMaxLength);
            titleChange.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });

            incident.HasMany(i => i.DescriptionHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var descriptionChange = modelBuilder.Entity<IncidentDescriptionChange>();

            descriptionChange.Property(c => c.OldValue).HasMaxLength(IncidentLimits.DescriptionMaxLength);
            descriptionChange.Property(c => c.NewValue).HasMaxLength(IncidentLimits.DescriptionMaxLength);
            descriptionChange.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });

            incident.HasMany(i => i.PriorityHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var priorityChange = modelBuilder.Entity<IncidentPriorityChange>();

            priorityChange.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });

            incident.HasMany(i => i.AssigneeHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var assigneeChange = modelBuilder.Entity<IncidentAssigneeChange>();

            assigneeChange.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });
            assigneeChange.HasOne<User>().WithMany().HasForeignKey(c => c.OldValue).OnDelete(DeleteBehavior.NoAction);
            assigneeChange.HasOne<User>().WithMany().HasForeignKey(c => c.NewValue).OnDelete(DeleteBehavior.NoAction);

            incident.HasMany(i => i.EventLinkHistory)
                .WithOne(c => c.Incident)
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            var eventLink = modelBuilder.Entity<IncidentEventLink>();

            eventLink.HasIndex(c => new { c.IncidentId, c.OccurredAtUtc });
            eventLink.HasOne<Event>().WithMany().HasForeignKey(c => c.EventId).OnDelete(DeleteBehavior.NoAction);

            var comment = modelBuilder.Entity<IncidentComment>();

            comment.HasKey(c => c.CommentId);
            comment.HasIndex(c => new { c.IncidentId, c.CommentIndex }).IsUnique();
            comment.Property(c => c.Body).HasMaxLength(IncidentLimits.CommentMaxLength);

            comment.HasOne(c => c.Incident)
                .WithMany()
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            comment.HasOne(c => c.Creation)
                .WithOne(creation => creation.Comment)
                .HasForeignKey<IncidentCommentCreation>(creation => creation.CommentId)
                .OnDelete(DeleteBehavior.Cascade);

            comment.HasMany(c => c.BodyHistory)
                .WithOne(change => change.Comment)
                .HasForeignKey(change => change.CommentId)
                .OnDelete(DeleteBehavior.Cascade);

            var commentCreation = modelBuilder.Entity<IncidentCommentCreation>();

            commentCreation.HasKey(creation => creation.CreationId);
            commentCreation.HasIndex(creation => creation.CommentId).IsUnique();
            commentCreation.HasOne(creation => creation.Actor)
                .WithMany()
                .HasForeignKey(creation => creation.ActorUserId)
                .OnDelete(DeleteBehavior.NoAction);

            var commentBodyChange = modelBuilder.Entity<IncidentCommentBodyChange>();

            commentBodyChange.HasKey(change => change.ChangeId);
            commentBodyChange.HasIndex(change => new { change.CommentId, change.OccurredAtUtc });
            commentBodyChange.Property(change => change.OldBody).HasMaxLength(IncidentLimits.CommentMaxLength);
            commentBodyChange.Property(change => change.NewBody).HasMaxLength(IncidentLimits.CommentMaxLength);
            commentBodyChange.HasOne(change => change.Actor)
                .WithMany()
                .HasForeignKey(change => change.ActorUserId)
                .OnDelete(DeleteBehavior.NoAction);
        }

        private sealed class AsUtcConverter() : ValueConverter<DateTime, DateTime>(
            value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

        private static string InList<TEnum>(string column) where TEnum : struct, Enum
        {
            var names = Enum.GetNames<TEnum>();
            var violating = names.Where(name => name.Length > 50).ToList();

            if (violating.Count > 0)
            {
                throw new InvalidOperationException(
                    $"{typeof(TEnum).Name} member names exceed the nvarchar(50) model convention ceiling: " +
                    $"{string.Join(", ", violating)}");
            }

            return $"[{column}] IN ({string.Join(", ", names.Select(name => $"'{name}'"))})";
        }
    }
}
