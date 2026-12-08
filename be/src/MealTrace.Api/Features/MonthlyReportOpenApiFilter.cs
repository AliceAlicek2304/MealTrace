using MealTrace.Application.Features.Reports.Draft;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace MealTrace.Api.Features;

internal sealed class MonthlyReportOpenApiFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.RelativePath?.Split('?')[0].TrimEnd('/') != "api/admin/reports/{id}")
            return;
        if (context.ApiDescription.HttpMethod != "GET") return;
        var response = operation.Responses["200"].Content["application/json"];
        response.Schema = new OpenApiSchema
        {
            OneOf =
            [
                context.SchemaGenerator.GenerateSchema(typeof(MonthlyReportView), context.SchemaRepository),
                context.SchemaGenerator.GenerateSchema(typeof(MonthlyReportApprovedView), context.SchemaRepository)
            ]
        };
    }
}
