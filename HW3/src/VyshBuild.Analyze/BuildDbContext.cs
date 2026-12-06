using Microsoft.EntityFrameworkCore;
using VyshBuild.Contracts;

namespace VyshBuild.Analyze;

public sealed class BuildDbContext(DbContextOptions<BuildDbContext> options) : DbContext(options)
{
    internal DbSet<Submission> Submissions => Set<Submission>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Submission>(entity =>
        {
            entity.ToTable("submissions");
            entity.HasKey(submission => submission.Id);
            entity.HasIndex(submission => new { submission.AssignmentId, submission.SubmittedAt });
            entity.Property(submission => submission.StudentId).HasMaxLength(UploadLimits.MaxIdentifierLength);
            entity.Property(submission => submission.AssignmentId).HasMaxLength(UploadLimits.MaxIdentifierLength);
            entity.HasOne(submission => submission.Report)
                .WithOne()
                .HasForeignKey<StoredBuildReport>(report => report.SubmissionId);
        });

        model.Entity<StoredBuildReport>(entity =>
        {
            entity.ToTable("build_reports");
            entity.HasKey(report => report.SubmissionId);
        });
    }
}

internal sealed class Submission
{
    public Guid Id { get; init; }
    public string StudentId { get; init; } = null!;
    public string AssignmentId { get; init; } = null!;
    public Guid ArtifactId { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public StoredBuildReport Report { get; init; } = null!;

    public SubmissionResponse ToResponse() => new(
        Id, StudentId, AssignmentId, SubmittedAt, ArtifactId,
        new BuildReport(Report.Success ? "passed" : "failed", Report.Success, Report.Details));
}

internal sealed class StoredBuildReport
{
    public Guid SubmissionId { get; init; }
    public bool Success { get; init; }
    public string[] Details { get; init; } = [];
}
