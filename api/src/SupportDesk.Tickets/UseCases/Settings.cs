using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets.UseCases;

internal record CategoryInfo(Guid Id, string Name, bool IsActive);
internal record SavedReplyInfo(Guid Id, string Title, string Body);
internal record SlaInfo(TicketPriority Priority, int TargetMinutes);
internal record SavedViewInfo(Guid Id, string Name, string Query, bool IsShared, bool IsMine);

/// <summary>The short lists that forms and filters need, in one call.</summary>
internal record Lookups(
    IReadOnlyList<CategoryInfo> Categories, IReadOnlyList<CompanyInfo> Companies, IReadOnlyList<string> Tags,
    IReadOnlyList<SavedReplyInfo> SavedReplies, IReadOnlyList<SavedViewInfo> SavedViews, IReadOnlyList<SlaInfo> Sla);

internal record GetLookupsQuery : IRequest<Lookups>;

internal class GetLookupsHandler(TicketsDbContext db, ICurrentUser user) : IRequestHandler<GetLookupsQuery, Lookups>
{
    public async Task<Lookups> Handle(GetLookupsQuery request, CancellationToken ct) => new(
        await db.Categories.OrderBy(x => x.Name).Select(x => new CategoryInfo(x.Id, x.Name, x.IsActive)).ToListAsync(ct),
        await db.Companies.OrderBy(x => x.Name).Select(x => new CompanyInfo(x.Id, x.Name)).ToListAsync(ct),
        await db.Tags.OrderBy(x => x.Name).Select(x => x.Name).ToListAsync(ct),
        await db.SavedReplies.OrderBy(x => x.Title).Select(x => new SavedReplyInfo(x.Id, x.Title, x.Body)).ToListAsync(ct),
        await db.SavedViews.Where(x => x.IsShared || x.OwnerId == user.Id).OrderBy(x => x.Name)
            .Select(x => new SavedViewInfo(x.Id, x.Name, x.Query, x.IsShared, x.OwnerId == user.Id)).ToListAsync(ct),
        [.. (await db.SlaPolicies.Select(x => new SlaInfo(x.Priority, x.TargetMinutes)).ToListAsync(ct)).OrderByDescending(x => x.Priority)]);
}

internal record SaveCategoryCommand(Guid? Id, string Name, bool IsActive) : IRequest<Result<CategoryInfo>>;

internal class SaveCategoryValidator : AbstractValidator<SaveCategoryCommand>
{
    public SaveCategoryValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
}

internal class SaveCategoryHandler(TicketsDbContext db) : IRequestHandler<SaveCategoryCommand, Result<CategoryInfo>>
{
    public async Task<Result<CategoryInfo>> Handle(SaveCategoryCommand r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await db.Categories.AnyAsync(x => x.Name == name && x.Id != r.Id, ct))
            return Result.Invalid(TicketTools.Problem("name", "There's already a category with this name."));
        var category = r.Id is null ? db.Categories.Add(new Category { Name = name }).Entity : await db.Categories.FindAsync([r.Id], ct);
        if (category is null) return Result.NotFound();
        category.Name = name;
        category.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
        return new CategoryInfo(category.Id, category.Name, category.IsActive);
    }
}

/// <summary>New targets apply to new tickets, and to old ones when their priority changes.</summary>
internal record SaveSlaCommand(List<SlaInfo> Targets) : IRequest<Result>;

internal class SaveSlaValidator : AbstractValidator<SaveSlaCommand>
{
    public SaveSlaValidator() => RuleForEach(x => x.Targets).Must(x => x.TargetMinutes is >= 15 and <= 60 * 24 * 60)
        .WithMessage("Use a time between 15 minutes and 60 days.");
}

internal class SaveSlaHandler(TicketsDbContext db) : IRequestHandler<SaveSlaCommand, Result>
{
    public async Task<Result> Handle(SaveSlaCommand r, CancellationToken ct)
    {
        foreach (var policy in await db.SlaPolicies.ToListAsync(ct))
            if (r.Targets.Find(x => x.Priority == policy.Priority) is { } target) policy.TargetMinutes = target.TargetMinutes;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record DeleteTagCommand(string Name) : IRequest<Result>;

internal class DeleteTagHandler(TicketsDbContext db) : IRequestHandler<DeleteTagCommand, Result>
{
    // Only stops it being suggested. Tickets that already have the tag keep it.
    public async Task<Result> Handle(DeleteTagCommand r, CancellationToken ct)
    {
        if (await db.Tags.FirstOrDefaultAsync(x => x.Name == r.Name, ct) is not { } tag) return Result.NotFound();
        db.Tags.Remove(tag);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record SaveSavedReplyCommand(Guid? Id, string Title, string Body) : IRequest<Result<SavedReplyInfo>>;

internal class SaveSavedReplyValidator : AbstractValidator<SaveSavedReplyCommand>
{
    public SaveSavedReplyValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Body).NotEmpty().MaximumLength(5000);
    }
}

internal class SaveSavedReplyHandler(TicketsDbContext db) : IRequestHandler<SaveSavedReplyCommand, Result<SavedReplyInfo>>
{
    public async Task<Result<SavedReplyInfo>> Handle(SaveSavedReplyCommand r, CancellationToken ct)
    {
        var reply = r.Id is null ? db.SavedReplies.Add(new SavedReply { Title = r.Title, Body = r.Body }).Entity : await db.SavedReplies.FindAsync([r.Id], ct);
        if (reply is null) return Result.NotFound();
        (reply.Title, reply.Body) = (r.Title.Trim(), r.Body.Trim());
        await db.SaveChangesAsync(ct);
        return new SavedReplyInfo(reply.Id, reply.Title, reply.Body);
    }
}

internal record DeleteSavedReplyCommand(Guid Id) : IRequest<Result>;

internal class DeleteSavedReplyHandler(TicketsDbContext db) : IRequestHandler<DeleteSavedReplyCommand, Result>
{
    public async Task<Result> Handle(DeleteSavedReplyCommand r, CancellationToken ct)
    {
        if (await db.SavedReplies.FindAsync([r.Id], ct) is not { } reply) return Result.NotFound();
        db.SavedReplies.Remove(reply);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record AddSavedViewCommand(string Name, string Query, bool IsShared) : IRequest<Result<SavedViewInfo>>;

internal class AddSavedViewValidator : AbstractValidator<AddSavedViewCommand>
{
    public AddSavedViewValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Query).NotNull().MaximumLength(2000);
    }
}

internal class AddSavedViewHandler(TicketsDbContext db, ICurrentUser user) : IRequestHandler<AddSavedViewCommand, Result<SavedViewInfo>>
{
    public async Task<Result<SavedViewInfo>> Handle(AddSavedViewCommand r, CancellationToken ct)
    {
        var view = db.SavedViews.Add(new SavedView { Name = r.Name.Trim(), Query = r.Query.TrimStart('?'), OwnerId = user.Id!.Value, IsShared = r.IsShared }).Entity;
        await db.SaveChangesAsync(ct);
        return new SavedViewInfo(view.Id, view.Name, view.Query, view.IsShared, true);
    }
}

internal record DeleteSavedViewCommand(Guid Id) : IRequest<Result>;

internal class DeleteSavedViewHandler(TicketsDbContext db, ICurrentUser user) : IRequestHandler<DeleteSavedViewCommand, Result>
{
    public async Task<Result> Handle(DeleteSavedViewCommand r, CancellationToken ct)
    {
        var view = await db.SavedViews.FindAsync([r.Id], ct);
        if (view is null || (view.OwnerId != user.Id && !view.IsShared)) return Result.NotFound();
        if (view.OwnerId != user.Id && !user.IsManager) return Result.Forbidden("Only its owner or a manager can delete a shared view.");
        db.SavedViews.Remove(view);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
