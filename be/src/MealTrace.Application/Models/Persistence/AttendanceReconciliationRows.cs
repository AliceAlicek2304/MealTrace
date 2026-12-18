namespace MealTrace.Application.Models.Persistence;

public sealed record AttendanceClassInfoRow(Guid ClassId, string ClassName, string SchoolYear);

public sealed record AttendanceSettlementRow(
    Guid SettlementId,
    Guid MealDayId,
    Guid? ClassId,
    int Version,
    int Count,
    int KitchenAdjustment,
    HashSet<Guid> StudentIds);
