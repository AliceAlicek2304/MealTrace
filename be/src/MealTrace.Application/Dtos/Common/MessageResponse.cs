using System.Text.Json.Serialization;

namespace MealTrace.Application.Dtos.Common;

public sealed record MessageResponse(
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null);
