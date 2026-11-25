using CivicSense.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.DataAccess
{
    internal static class IssueModerationModelConfiguration
    {
        public static void Configure(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<IssueModerationStatusLookup>(
                entity =>
                {
                    entity.ToTable("IssueModerationStatuses");

                    entity.HasKey(x => x.Id);

                    entity.Property(x => x.Id)
                        .ValueGeneratedNever();

                    entity.Property(x => x.Name)
                        .HasMaxLength(50)
                        .IsRequired();

                    entity.HasData(
                        new IssueModerationStatusLookup
                        {
                            Id = IssueModerationStatusLookup.Pending,
                            Name = "Pending Approval"
                        },
                        new IssueModerationStatusLookup
                        {
                            Id = IssueModerationStatusLookup.Approved,
                            Name = "Approved"
                        },
                        new IssueModerationStatusLookup
                        {
                            Id = IssueModerationStatusLookup.Rejected,
                            Name = "Rejected"
                        });
                });

            modelBuilder.Entity<Issue>(entity =>
            {
                entity.Property(x => x.ModerationStatus)
                    .HasColumnType("tinyint");

                entity.Property(x => x.ModerationReason)
                    .HasMaxLength(1000);

                entity.HasOne<IssueModerationStatusLookup>()
                    .WithMany()
                    .HasForeignKey(x => x.ModerationStatus)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(x => x.ModeratedById)
                    .OnDelete(DeleteBehavior.NoAction);

                // A public issue cannot enter the normal
                // workflow before submission approval.
                entity.ToTable(table =>
                    table.HasCheckConstraint(
                        "CK_Issues_ApprovalBeforeWork",
                        "[IssueType] <> 1 OR " +
                        "[ModerationStatus] = 1 OR " +
                        "[Status] = 1"));
            });

            modelBuilder.Entity<IssueModerationAudit>(entity =>
            {
                entity.ToTable("IssueModerationAudits");

                entity.HasKey(x => x.Id);

                entity.Property(x => x.Note)
                    .HasMaxLength(1000);

                entity.HasOne(x => x.Issue)
                    .WithMany(x => x.ModerationAudits)
                    .HasForeignKey(x => x.IssueId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(x => x.ChangedById)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasIndex(x => new
                {
                    x.IssueId,
                    x.ChangedAt
                });
            });
        }
    }
}