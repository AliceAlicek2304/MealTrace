namespace MealTrace.Domain.Entities;

public sealed class PortionAmendmentResolution
{
    public static class Outcomes
    {
        public const string Approved = "APPROVED";
        public const string Rejected = "REJECTED";
        public const string Expired = "EXPIRED";
    }

    public Guid AmendmentId { get; set; }
    public PortionAmendment Amendment { get; set; } = null!;
    public bool Approved { get; set; }
    public string Outcome { get; set; } = Outcomes.Rejected;
    public Guid? AppliedSettlementId { get; set; }
    public PortionSettlement? AppliedSettlement { get; set; }
    public required string Reason { get; set; }
    public Guid ReviewedBy { get; set; }
    public required string ReviewedByName { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}
