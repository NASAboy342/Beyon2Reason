namespace Beyon2Reason.Helper;

public static class EndpointHelpers
{
    /// <summary>
    /// Runs an endpoint body and maps expected failures to HTTP codes:
    /// ArgumentException becomes 400, InvalidOperationException becomes 409, anything else becomes 500 (logged with its stack trace).
    /// </summary>
    public static async Task<IResult> Try(Func<Task<IResult>> endpointBody, ILogger? logger = null)
    {
        try
        {
            return await endpointBody();
        }
        catch (ArgumentException exception)
        {
            return JsonHelper.Ok(new { error = exception.Message }, 400);
        }
        catch (InvalidOperationException exception)
        {
            return JsonHelper.Ok(new { error = exception.Message }, 409);
        }
        catch (Exception exception)
        {
            logger?.LogError(exception, "Unhandled error in endpoint");
            return JsonHelper.Ok(new { error = "Unexpected server error." }, 500);
        }
    }
}
