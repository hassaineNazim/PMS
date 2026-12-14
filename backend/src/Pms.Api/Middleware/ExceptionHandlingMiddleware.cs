using System.Text.Json;
using FluentValidation;
using Pms.Domain.Exceptions;

namespace Pms.Api.Middleware;

/// <summary>Translates exceptions into RFC7807-style JSON problem responses.</summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            await WriteAsync(context, StatusCodes.Status400BadRequest, "Validation failed", new { errors });
        }
        catch (NotFoundException ex)
        {
            await WriteAsync(context, StatusCodes.Status404NotFound, ex.Message);
        }
        catch (ConflictException ex)
        {
            await WriteAsync(context, StatusCodes.Status409Conflict, ex.Message);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            await WriteAsync(context, StatusCodes.Status409Conflict, "The record was modified by another operation. Please reload and retry.");
        }
        catch (TooManyAttemptsException ex)
        {
            await WriteAsync(context, StatusCodes.Status429TooManyRequests, ex.Message,
                retryAfterSeconds: (int)Math.Ceiling(ex.RetryAfter.TotalSeconds));
        }
        catch (LicenseException ex)
        {
            await WriteAsync(context, StatusCodes.Status402PaymentRequired, ex.Message);
        }
        catch (ForbiddenException ex)
        {
            await WriteAsync(context, StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (UnauthorizedException ex)
        {
            await WriteAsync(context, StatusCodes.Status401Unauthorized, ex.Message);
        }
        catch (BusinessRuleException ex)
        {
            await WriteAsync(context, StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception");
            await WriteAsync(context, StatusCodes.Status500InternalServerError, "An unexpected error occurred.");
        }
    }

    private static async Task WriteAsync(HttpContext context, int status, string message, object? extra = null,
        int? retryAfterSeconds = null)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear(); // also clears headers: set new ones after this
        context.Response.StatusCode = status;
        if (retryAfterSeconds is { } seconds)
            context.Response.Headers.RetryAfter = seconds.ToString();
        context.Response.ContentType = "application/json";

        var payload = new Dictionary<string, object?> { ["status"] = status, ["error"] = message };
        if (extra is not null)
            foreach (var prop in extra.GetType().GetProperties())
                payload[prop.Name] = prop.GetValue(extra);

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
