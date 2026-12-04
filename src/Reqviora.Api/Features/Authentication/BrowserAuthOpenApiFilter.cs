using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Reqviora.Api.Features.Authentication;

internal sealed class BrowserAuthOpenApiFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.RelativePath is not { } path ||
            !path.StartsWith("api/auth/browser/", StringComparison.Ordinal))
            return;

        // Override the document-wide bearer requirement. Browser credentials are
        // transported by the browser cookie jar and the double-submit header.
        operation.Security = [new OpenApiSecurityRequirement()];
        operation.Description = path switch
        {
            "api/auth/browser/login" => "Send credentials with the request. On second_factor_required, retry with otpCode and the same deviceId. Success sets both HttpOnly cookies.",
            "api/auth/browser/csrf" => "Recover the CSRF proof using both browser cookies. This does not authenticate the session.",
            "api/auth/browser/refresh" => "Send both browser cookies and the matching CSRF header. Success replaces both cookies.",
            "api/auth/browser/logout" => "Send the CSRF cookie and matching header, plus the refresh cookie when present. Success clears both cookies.",
            _ => operation.Description
        };
        if (path is not ("api/auth/browser/refresh" or "api/auth/browser/logout"))
            return;

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-CSRF-Token",
            In = ParameterLocation.Header,
            Required = true,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[0-9a-f]{64}$" }
        });
    }
}
