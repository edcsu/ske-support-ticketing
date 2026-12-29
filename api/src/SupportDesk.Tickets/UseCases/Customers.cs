using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Tickets.UseCases;

internal enum PortalAccess { None, Active, Off }
internal record CustomerRow(
    Guid Id, string Name, string Email, string? Phone, Guid? CompanyId, string? Company, bool IsCompanyLead, int Tickets, PortalAccess Portal);
internal record CompanyInfo(Guid Id, string Name);

internal record ListCustomersQuery(string? Q, int? Page, int? PageSize) : IRequest<Paged<CustomerRow>>;

internal class ListCustomersHandler(TicketsDbContext db, ISender sender) : IRequestHandler<ListCustomersQuery, Paged<CustomerRow>>
{
    public async Task<Paged<CustomerRow>> Handle(ListCustomersQuery r, CancellationToken ct)
    {
        var customers = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var pattern = $"%{r.Q.Trim()}%";
            customers = customers.Where(x => EF.Functions.ILike(x.Name, pattern) || EF.Functions.ILike(x.Email, pattern)
                || (x.Company != null && EF.Functions.ILike(x.Company.Name, pattern)));
        }
        var (page, size) = (Math.Max(1, r.Page ?? 1), Math.Clamp(r.PageSize ?? 20, 1, 100));
        var rows = await customers.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new CustomerRow(x.Id, x.Name, x.Email, x.Phone, x.CompanyId, x.Company!.Name, x.IsCompanyLead,
                db.Tickets.Count(t => t.CustomerId == x.Id), PortalAccess.None)).ToListAsync(ct);
        var portal = (await sender.Send(new GetPortalUsersQuery([.. rows.Select(x => x.Id)]), ct)).ToDictionary(x => x.CustomerId, x => x.IsActive);
        return new([.. rows.Select(x => portal.TryGetValue(x.Id, out var on) ? x with { Portal = on ? PortalAccess.Active : PortalAccess.Off } : x)],
            await customers.CountAsync(ct), page, size);
    }
}

internal record SaveCustomerCommand(Guid? Id, string Name, string Email, string? Phone, Guid? CompanyId, bool IsCompanyLead) : IRequest<Result<Guid>>;

internal class SaveCustomerValidator : AbstractValidator<SaveCustomerCommand>
{
    public SaveCustomerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Phone).MaximumLength(40);
        RuleFor(x => x.IsCompanyLead).Must((x, lead) => !lead || x.CompanyId is not null).WithMessage("Pick a company first.");
    }
}

internal class SaveCustomerHandler(TicketsDbContext db, ICurrentUser user, ISender sender) : IRequestHandler<SaveCustomerCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SaveCustomerCommand r, CancellationToken ct)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        if (await db.Customers.AnyAsync(x => x.Email == email && x.Id != r.Id, ct))
            return Result.Invalid(TicketTools.Problem("email", "There's already a customer with this email."));
        if (r.CompanyId is { } company && !await db.Companies.AnyAsync(x => x.Id == company, ct))
            return Result.Invalid(TicketTools.Problem("companyId", "Pick a company from the list."));

        var customer = r.Id is null ? new Customer { Name = "", Email = "" } : await db.Customers.FindAsync([r.Id], ct);
        if (customer is null) return Result.NotFound();

        // Being a lead opens up a whole company's tickets, so agents can't hand it out. That includes
        // moving an existing lead to a different company.
        var givesMoreAccess = r.IsCompanyLead && (!customer.IsCompanyLead || customer.CompanyId != r.CompanyId);
        if (givesMoreAccess && !user.IsManager) return Result.Forbidden("Only managers can choose a company lead.");

        // Update the sign-in first. If the new email is taken there, nothing here changes.
        if (r.Id is not null && (customer.Email != email || customer.Name != r.Name.Trim()))
        {
            var login = await sender.Send(new UpdatePortalUserCommand(customer.Id, r.Name.Trim(), email), ct);
            if (!login.IsSuccess) return Result.Invalid(login.ValidationErrors);
        }
        customer.Name = r.Name.Trim();
        customer.Email = email;
        customer.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim();
        customer.CompanyId = r.CompanyId;
        customer.IsCompanyLead = r.IsCompanyLead;
        if (r.Id is null) db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return customer.Id;
    }
}

internal record SaveCompanyCommand(string Name) : IRequest<Result<CompanyInfo>>;

internal class SaveCompanyValidator : AbstractValidator<SaveCompanyCommand>
{
    public SaveCompanyValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
}

internal class SaveCompanyHandler(TicketsDbContext db) : IRequestHandler<SaveCompanyCommand, Result<CompanyInfo>>
{
    public async Task<Result<CompanyInfo>> Handle(SaveCompanyCommand r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await db.Companies.AnyAsync(x => x.Name == name, ct)) return Result.Invalid(TicketTools.Problem("name", "That company is already on the list."));
        var company = db.Companies.Add(new Company { Name = name }).Entity;
        await db.SaveChangesAsync(ct);
        return new CompanyInfo(company.Id, company.Name);
    }
}

internal record GivePortalAccessCommand(Guid CustomerId) : IRequest<Result<SetupLink>>;

internal class GivePortalAccessHandler(TicketsDbContext db, ISender sender) : IRequestHandler<GivePortalAccessCommand, Result<SetupLink>>
{
    public async Task<Result<SetupLink>> Handle(GivePortalAccessCommand r, CancellationToken ct) =>
        await db.Customers.FindAsync([r.CustomerId], ct) is { } c
            ? await sender.Send(new GrantPortalAccessCommand(c.Id, c.Name, c.Email), ct)
            : Result.NotFound();
}
