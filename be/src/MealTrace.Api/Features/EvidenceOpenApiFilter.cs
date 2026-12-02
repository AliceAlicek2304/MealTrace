using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace MealTrace.Api.Features;

internal sealed class EvidenceOpenApiFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var path = context.ApiDescription.RelativePath?.Split('?')[0].TrimEnd('/');
        if (path is null)
        {
            return;
        }

        var isUpload = path.StartsWith("api/kitchen/servings/", StringComparison.Ordinal) && path.EndsWith("/photos", StringComparison.Ordinal);
        var isKitchenDetail = path.StartsWith("api/kitchen/photos/", StringComparison.Ordinal);
        var isAdminReview = path.StartsWith("api/admin/photos/", StringComparison.Ordinal) && path.EndsWith("/review", StringComparison.Ordinal);
        var isAdminList = path == "api/admin/photos";
        var isAdminContent = path.StartsWith("api/admin/photos/", StringComparison.Ordinal) && path.EndsWith("/content", StringComparison.Ordinal);
        var isParentList = path.StartsWith("api/parent/students/", StringComparison.Ordinal) && path.EndsWith("/photos", StringComparison.Ordinal);
        var isParentContent = path.StartsWith("api/parent/students/", StringComparison.Ordinal) && path.EndsWith("/content", StringComparison.Ordinal);

        if (!isUpload && !isKitchenDetail && !isAdminReview && !isAdminList && !isAdminContent && !isParentList && !isParentContent)
        {
            return;
        }

        if (isUpload)
        {
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content =
                {
                    ["multipart/form-data"] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = "object",
                            Properties = new Dictionary<string, OpenApiSchema>
                            {
                                ["file"] = new() { Type = "string", Format = "binary", Description = "JPEG hoặc PNG tối đa 10 MiB." },
                                ["metadata"] = new() { Type = "string", Description = "JSON string chứa clientPhotoId, servingVersionId, capturedAt, sha256, contentType." }
                            },
                            Required = new HashSet<string> { "file", "metadata" }
                        }
                    }
                }
            };
        }

        if ((isParentContent || isAdminContent) && operation.Responses.TryGetValue("200", out var contentResponse))
        {
            var binarySchema = new OpenApiSchema { Type = "string", Format = "binary" };
            contentResponse.Content = new Dictionary<string, OpenApiMediaType>
            {
                ["image/jpeg"] = new() { Schema = binarySchema },
                ["image/png"] = new() { Schema = binarySchema }
            };
            contentResponse.Headers["Cache-Control"] = new OpenApiHeader
            {
                Schema = new OpenApiSchema { Type = "string", Example = new OpenApiString("no-store, private") }
            };
            if (isParentContent)
            {
                contentResponse.Headers["Pragma"] = new OpenApiHeader
                {
                    Schema = new OpenApiSchema { Type = "string", Example = new OpenApiString("no-cache") }
                };
            }
            contentResponse.Headers["X-Content-Type-Options"] = new OpenApiHeader
            {
                Schema = new OpenApiSchema { Type = "string", Example = new OpenApiString("nosniff") }
            };
        }

        if ((isParentList || isAdminList) && operation.Responses.TryGetValue("200", out var listResponse))
        {
            listResponse.Headers["Cache-Control"] = new OpenApiHeader
            {
                Schema = new OpenApiSchema { Type = "string", Example = new OpenApiString("no-store, private") }
            };
        }

        foreach (var response in operation.Responses)
        {
            if (!response.Key.StartsWith('2') && response.Value.Content.TryGetValue("application/problem+json", out var problemContent))
            {
                problemContent.Schema = new OpenApiSchema
                {
                    AllOf = [problemContent.Schema],
                    Properties = new Dictionary<string, OpenApiSchema> { ["code"] = new() { Type = "string" } },
                    Required = new HashSet<string> { "code" }
                };
            }
        }
    }
}
