using Cloud.Core.Devices;
using Cloud.Core.Texts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cloud.Server.Web;

public sealed record TextCommand(string? Content);

/// <summary>Texts and links from approved phones. A phone can remove only what it added itself.</summary>
public static class TextEndpoints
{
    public static void Map(IEndpointRouteBuilder app, DeviceManager devices, TextStorage texts)
    {
        var api = app.MapGroup("/api/texts");
        api.AddEndpointFilter(async (context, next) =>
        {
            if (DeviceAuth.Current(context.HttpContext, devices) is not { Approved: true, Disconnected: false })
                return Results.Unauthorized();
            try
            {
                return await next(context);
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

        api.MapGet("", (HttpContext context) =>
        {
            var self = DeviceAuth.Current(context, devices)!.Id;
            return Results.Ok(texts.List().Select(i => new
            {
                id = i.Id,
                kind = i.Kind.ToString(),
                content = i.Content,
                added = i.Added,
                from = i.From,
                mine = i.DeviceId == self,
            }));
        });

        api.MapPost("", (TextCommand body, HttpContext context) =>
        {
            var device = DeviceAuth.Current(context, devices)!;
            var item = texts.Add(body.Content, device.DisplayName, device.Id);
            return Results.Ok(new { id = item.Id });
        });

        api.MapDelete("/{id:guid}", (Guid id, HttpContext context) =>
        {
            var device = DeviceAuth.Current(context, devices)!;
            return texts.Delete(id, onlyDevice: device.Id) ? Results.NoContent() : Results.NotFound();
        });
    }
}
