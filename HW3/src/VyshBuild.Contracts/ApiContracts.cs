namespace VyshBuild.Contracts;

public static class UploadLimits
{
    public const long MaxFileBytes = 20 * 1024 * 1024;
    public const long MaxRequestBytes = MaxFileBytes + 1024 * 1024;
    public const int MaxIdentifierLength = 100;
}

public static class AssignmentIdRules
{
    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= UploadLimits.MaxIdentifierLength &&
        value is not "." and not ".." &&
        !value.Any(character => char.IsControl(character) || character is '/' or '\\' or '%');
}

public sealed record StoredArtifact(Guid ArtifactId);

public sealed record AnalyzeRequest(string StudentId, string AssignmentId, Guid ArtifactId);

public sealed record BuildReport(string Status, bool Success, string[] Details);

public sealed record SubmissionResponse(
    Guid SubmissionId,
    string StudentId,
    string AssignmentId,
    DateTimeOffset SubmittedAt,
    Guid ArtifactId,
    BuildReport Report);

public sealed record AssignmentReportSummary(string AssignmentId, int Total, int Passed, int Failed);
