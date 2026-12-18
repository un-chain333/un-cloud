using Cloud.Core.Devices;
using Cloud.Core.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;

namespace Cloud.Server.Web;

public sealed record FileCommand(string? Path, string? Name, string? Folder);

/// <summary>File access for approved phones. Deleting is deliberately left to the computer.</summary>
public static class FileEndpoints
{
    public static void Map(IEndpointRouteBuilder app, DeviceManager devices, FileStorage files)
    {
        var api = app.MapGroup("/api/files");
        api.AddEndpointFilter(async (context, next) =>
        {
            if (DeviceAuth.Current(context.HttpContext, devices) is not { Approved: true, Disconnected: false })
                return Results.Unauthorized();
            try
            {
                return await next(context);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                return Results.NotFound(new { error = "Not found." });
            }
            catch (ArgumentException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }
            catch (IOException e)
            {
                return Results.Conflict(new { error = e.Message });
            }
        });

        api.MapGet("", (string? path) => Results.Ok(files.List(path ?? "")));
        api.MapGet("/folders", () => Results.Ok(files.Folders()));
        api.MapPost("/folder", (FileCommand c) => Results.Ok(new { path = files.CreateFolder(c.Folder ?? "", c.Name ?? "") }));
        api.MapPost("/rename", (FileCommand c) => Results.Ok(new { path = files.Rename(c.Path ?? "", c.Name ?? "") }));
        api.MapPost("/move", (FileCommand c) => Results.Ok(new { path = files.Move(c.Path ?? "", c.Folder ?? "") }));

        api.MapGet("/content", (string path) =>
        {
            var full = files.FullPath(path);
            if (!File.Exists(full)) return Results.NotFound();
            var types = new FileExtensionContentTypeProvider();
            var type = types.TryGetContentType(full, out var found) ? found : "application/octet-stream";
            // Always a download: an uploaded HTML file must never run as part of this site.
            return Results.File(full, type, System.IO.Path.GetFileName(full), enableRangeProcessing: true);
        });

        api.MapPut("/content", async (string? folder, string name, HttpContext context) =>
        {
            // The body is streamed to disk, so the small limit for API calls does not apply.
            context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = null;
            var path = await files.AddAsync(folder ?? "", name, context.Request.Body, context.RequestAborted,
                context.Request.ContentLength, fromPhone: true);
            return Results.Ok(new { path });
        });
    }
}
