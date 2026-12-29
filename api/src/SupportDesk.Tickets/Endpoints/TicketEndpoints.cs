using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.UseCases;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Tickets.Endpoints;

internal static class TicketEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapTickets(app.MapGroup("/api/tickets").WithTags("Tickets").RequireAuthorization(Policies.Staff));
        MapCustomers(app.MapGroup("/api/customers").WithTags("Customers").RequireAuthorization(Policies.Staff));
        MapPortal(app.MapGroup("/api/portal").WithTags("Portal").RequireAuthorization(Policies.Customer).RequireFeature(Feature.Portal));
        MapAdmin(app.MapGroup("/api/admin").WithTags("Admin: tickets").RequireAuthorization(Policies.Admin));
    }

    private static void MapTickets(RouteGroupBuilder g)
    {
        g.MapGet("", ([AsParameters] TicketFilter filter, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
            sender.Send(new ListTicketsQuery(filter, page ?? 1, pageSize ?? 10), ct));
        g.MapGet("/lookups", (ISender sender, CancellationToken ct) => sender.Send(new GetLookupsQuery(), ct));
        g.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetTicketQuery(id), ct)).ToApi()).Produces<TicketDetails>();

        g.MapPost("", async (CreateTicketCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi(x => Results.Created($"/api/tickets/{x.Id}", x))).Produces<NewTicket>(201);
        g.MapPut("/{id:guid}", async (Guid id, EditTicketCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces(204);
        g.MapPatch("", async (UpdateTicketsCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi()).Produces<UpdatedTickets>();

        g.MapPost("/{id:guid}/replies", async (Guid id, ReplyCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { TicketId = id }, ct)).ToApi()).Produces<CommentView>();
        g.MapPut("/{id:guid}/watch", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new WatchCommand(id, true), ct)).ToApi()).Produces(204);
        g.MapDelete("/{id:guid}/watch", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new WatchCommand(id, false), ct)).ToApi()).Produces(204);
        g.MapPost("/{id:guid}/links", async (Guid id, LinkTicketsCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { TicketId = id }, ct)).ToApi()).Produces(204);
        g.MapDelete("/{id:guid}/links/{otherId:guid}", async (Guid id, Guid otherId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UnlinkTicketsCommand(id, otherId), ct)).ToApi()).Produces(204);
        g.MapPost("/{id:guid}/merge", async (Guid id, MergeTicketCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { TicketId = id }, ct)).ToApi()).Produces<NewTicket>();

        g.MapPost("/views", async (AddSavedViewCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi()).Produces<SavedViewInfo>();
        g.MapDelete("/views/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeleteSavedViewCommand(id), ct)).ToApi()).Produces(204);
    }

    private static void MapCustomers(RouteGroupBuilder g)
    {
        g.MapGet("", ([AsParameters] ListCustomersQuery query, ISender sender, CancellationToken ct) => sender.Send(query, ct));
        g.MapPost("", async (SaveCustomerCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<Guid>();
        g.MapPut("/{id:guid}", async (Guid id, SaveCustomerCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<Guid>();
        g.MapPost("/companies", async (SaveCompanyCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi()).Produces<CompanyInfo>();
        g.MapPost("/{id:guid}/portal-access", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GivePortalAccessCommand(id), ct)).ToApi()).RequireAuthorization(Policies.Manager).Produces<SetupLink>();
        g.MapDelete("/{id:guid}/portal-access", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SetPortalAccessCommand(id, false), ct)).ToApi()).RequireAuthorization(Policies.Manager).Produces(204);
    }

    private static void MapPortal(RouteGroupBuilder g)
    {
        g.MapGet("/me", async (ISender sender, CancellationToken ct) => (await sender.Send(new GetPortalProfileQuery(), ct)).ToApi()).Produces<PortalProfile>();
        g.MapGet("/categories", async Task<IReadOnlyList<PortalCategory>> (ISender sender, CancellationToken ct) =>
            [.. (await sender.Send(new GetLookupsQuery(), ct)).Categories.Where(x => x.IsActive).Select(x => new PortalCategory(x.Id, x.Name))]);
        g.MapGet("/tickets", (bool? wholeCompany, bool? openOnly, string? q, int? page, ISender sender, CancellationToken ct) =>
            sender.Send(new ListPortalTicketsQuery(wholeCompany ?? false, openOnly ?? false, q, page ?? 1), ct));
        g.MapGet("/tickets/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetPortalTicketQuery(id), ct)).ToApi()).Produces<PortalTicket>();
        g.MapPost("/tickets", async (CreatePortalTicketCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi()).Produces<NewTicket>();
        g.MapPost("/tickets/{id:guid}/replies", async (Guid id, PortalReplyBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ReplyCommand(id, body.Body, false, null), ct)).ToApi(_ => Results.NoContent())).Produces(204);
    }

    private static void MapAdmin(RouteGroupBuilder g)
    {
        g.MapPost("/categories", async (SaveCategoryCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<CategoryInfo>();
        g.MapPut("/categories/{id:guid}", async (Guid id, SaveCategoryCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<CategoryInfo>();
        g.MapPut("/sla", async (SaveSlaCommand body, ISender sender, CancellationToken ct) => (await sender.Send(body, ct)).ToApi()).Produces(204);
        g.MapDelete("/tags/{name}", async (string name, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeleteTagCommand(name), ct)).ToApi()).Produces(204);
        g.MapPost("/saved-replies", async (SaveSavedReplyCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<SavedReplyInfo>();
        g.MapPut("/saved-replies/{id:guid}", async (Guid id, SaveSavedReplyCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<SavedReplyInfo>();
        g.MapDelete("/saved-replies/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeleteSavedReplyCommand(id), ct)).ToApi()).Produces(204);
    }

    internal record PortalReplyBody(string Body);
}
