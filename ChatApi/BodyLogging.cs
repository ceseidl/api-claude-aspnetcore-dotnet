namespace ChatApi;

// Logs the size of every response body. To know it, the body is captured.
public static class BodyLogging
{
    public static void UseBodyLogging(this WebApplication app)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>()
            .CreateLogger("Bodies");

        app.Use(async (ctx, next) =>
        {
            // A stream must reach the client while it is being written.
            if (ctx.Request.Path.Value!.EndsWith("/stream"))
            {
                await next();
                return;
            }

            var original = ctx.Response.Body;
            await using var buffer = new MemoryStream();
            ctx.Response.Body = buffer;
            await next();

            log.LogInformation("{Path}: {Bytes} bytes",
                ctx.Request.Path, buffer.Length);
            buffer.Position = 0;
            await buffer.CopyToAsync(original);
            ctx.Response.Body = original;
        });
    }
}
