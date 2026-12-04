namespace MealTrace.Domain.Entities;

public sealed class MonthlyReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ClientRequestId { get; set; }
    public string ScopeJson { get; set; } = "{}";
    public string ScopeHash { get; set; } = "";
    public int CurrentVersion { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CreatedByUserId { get; set; } = "";
    public List<MonthlyReportDraftVersion> Versions { get; set; } = [];
    public List<MonthlyReportDraftEvent> Events { get; set; } = [];
}

public sealed class MonthlyReportApproval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonthlyReportId { get; set; }
    public int DraftVersion { get; set; }
    public Guid DraftVersionId { get; set; }
    public string InputsHash { get; set; } = "";
    public string AlgorithmVersion { get; set; } = "";
    public string RoundingVersion { get; set; } = "";
    public string CanonicalPayloadJson { get; set; } = "{}";
    public string ApprovedHash { get; set; } = "";
    public string Reason { get; set; } = "";
    public string ApprovedByUserId { get; set; } = "";
    public DateTimeOffset ApprovedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class MonthlyReportRecomputation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonthlyReportId { get; set; }
    public Guid ApprovalId { get; set; }
    public string ApprovedHash { get; set; } = "";
    public DateTimeOffset ValidAt { get; set; }
    public DateTimeOffset KnownAt { get; set; }
    public string Reason { get; set; } = "";
    public string ActorUserId { get; set; } = "";
    public DateTimeOffset RecomputedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CanonicalPayloadJson { get; set; } = "{}";
    public string PayloadHash { get; set; } = "";
}

public sealed class MonthlyReportInspectorScope
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid MonthlyReportId { get; set; }
    public Guid ClassId { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ThroughDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid GrantedById { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class MonthlyReportDraftVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonthlyReportId { get; set; }
    public MonthlyReport MonthlyReport { get; set; } = null!;
    public int Version { get; set; }
    public Guid? PriorVersionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CreatedByUserId { get; set; } = "";
    public string CanonicalPayloadJson { get; set; } = "{}";
    public string PayloadHash { get; set; } = "";
    public string InputsHash { get; set; } = "";
    public string NutritionStatus { get; set; } = "INCOMPLETE";
    public string CompletenessStatus { get; set; } = "INCOMPLETE";
}

public sealed class MonthlyReportDraftEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonthlyReportId { get; set; }
    public MonthlyReport MonthlyReport { get; set; } = null!;
    public int Version { get; set; }
    public string Kind { get; set; } = "REJECTED";
    public string Reason { get; set; } = "";
    public string ActorUserId { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
}
