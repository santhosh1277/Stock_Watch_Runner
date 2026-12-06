using Microsoft.Net.Http.Headers;
using StockWatch.Api.Services;

namespace StockWatch.Api.Screening;

public static class ScreeningEndpoints
{
    public static IResult GetLatest(
        HttpContext context, ScreeningSnapshotStore store, IndianMarketCalendar calendar,
        ScreeningSettings settings, TimeProvider clock)
    {
        var expectedSession = calendar.ExpectedSession(clock.GetUtcNow(), settings.PublishAfter);
        var snapshot = store.Latest;
        context.Response.Headers.CacheControl = "private, no-cache";
        if (snapshot is null)
        {
            if (settings.Enabled)
                context.Response.Headers.RetryAfter = (settings.RetryMinutes * 60).ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
            return Results.Json(new
            {
                status = settings.Enabled ? "awaiting_snapshot" : "disabled",
                settings.DataMode,
                expectedSession
            }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var etag = new EntityTagHeaderValue(
            FormattableString.Invariant($"\"{snapshot.Id:N}-{expectedSession:yyyyMMdd}\""));
        context.Response.GetTypedHeaders().ETag = etag;
        if (context.Request.GetTypedHeaders().IfNoneMatch.Any(tag =>
            tag == EntityTagHeaderValue.Any || tag.Compare(etag, useStrongComparison: false)))
            return Results.StatusCode(StatusCodes.Status304NotModified);

        return Results.Ok(new
        {
            snapshot,
            expectedSession,
            isStale = snapshot.SessionDate < expectedSession,
            scoreDisclaimer = "Research scores are screening heuristics. They do not predict or guarantee returns."
        });
    }
}
