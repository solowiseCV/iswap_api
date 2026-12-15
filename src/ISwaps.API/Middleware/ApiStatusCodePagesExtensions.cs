using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ISwaps.API.Middleware;

public static class ApiStatusCodePagesExtensions
{
    public static IApplicationBuilder UseApiStatusCodePages(this IApplicationBuilder app) =>
        app.UseStatusCodePages(async statusCodeContext =>
        {
            var context = statusCodeContext.HttpContext;
            var status = context.Response.StatusCode;
            var (title, detail) = GetProblem(status);

            context.Response.ContentType = "application/problem+json";
            await System.Text.Json.JsonSerializer.SerializeAsync(context.Response.Body, new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            }, cancellationToken: context.RequestAborted);
        });

    private static (string Title, string Detail) GetProblem(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ("Bad request", "The request could not be understood. Check the request and try again."),
        StatusCodes.Status401Unauthorized => ("Unauthorized", "Authentication is required or the supplied credentials are invalid."),
        StatusCodes.Status403Forbidden => ("Forbidden", "You do not have permission to perform this action."),
        StatusCodes.Status404NotFound => ("Not found", "The requested resource was not found."),
        StatusCodes.Status405MethodNotAllowed => ("Method not allowed", "This HTTP method is not supported for the requested resource."),
        StatusCodes.Status409Conflict => ("Conflict", "The request conflicts with the current state of the resource."),
        StatusCodes.Status429TooManyRequests => ("Too many requests", "Too many requests. Try again later."),
        StatusCodes.Status500InternalServerError => ("Internal server error", "An unexpected error occurred. Try again later."),
        _ => ("Request failed", "The request could not be completed.")
    };
}
