using System.Security.Cryptography;
using Ardalis.Result;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEscapades.AspNetCore.SecurityHeaders;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Documents;

internal class Document : AuditableEntity
{
    public Guid TicketId { get; set; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public int Size { get; init; }
    public required string Sha256 { get; init; }

    /// <summary>Staff only. Customers never see it.</summary>
    public bool IsInternal { get; init; }
    public Guid? UploadedById { get; init; }
    public required string UploadedBy { get; init; }
}

/// <summary>The file itself. Kept apart, so listing documents never loads any bytes.</summary>
internal class DocumentContent
{
    public Guid DocumentId { get; init; }
    public required byte[] Bytes { get; init; }
}

internal class DocumentsDbContext(DbContextOptions<DocumentsDbContext> options) : ModuleDbContext(options, "documents")
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentContent> Contents => Set<DocumentContent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Document>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.FileName).HasMaxLength(200);
            b.Property(x => x.ContentType).HasMaxLength(100);
            b.Property(x => x.Sha256).HasMaxLength(64);
            b.Property(x => x.UploadedBy).HasMaxLength(120);
            b.HasIndex(x => x.TicketId);
        });
        model.Entity<DocumentContent>(b =>
        {
            b.ToTable("document_contents");
            b.HasKey(x => x.DocumentId);
            // Deleting the document takes its bytes along, in the same transaction.
            b.HasOne<Document>().WithOne().HasForeignKey<DocumentContent>(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

internal record DocumentInfo(Guid Id, string FileName, string ContentType, int Size, bool IsInternal, string UploadedBy, DateTime CreatedAtUtc, bool CanDelete);

internal record ListDocumentsQuery(Guid TicketId) : IRequest<Result<IReadOnlyList<DocumentInfo>>>;
internal record UploadDocumentCommand(Guid TicketId, string FileName, byte[] Bytes, bool IsInternal) : IRequest<Result<DocumentInfo>>;
internal record DownloadDocumentQuery(Guid Id) : IRequest<Result<DownloadedFile>>;
internal record DownloadedFile(string FileName, string ContentType, byte[] Bytes);
internal record DeleteDocumentCommand(Guid Id) : IRequest<Result>;

internal class ListDocumentsHandler(DocumentsDbContext db, ISender sender, ICurrentUser user) : IRequestHandler<ListDocumentsQuery, Result<IReadOnlyList<DocumentInfo>>>
{
    public async Task<Result<IReadOnlyList<DocumentInfo>>> Handle(ListDocumentsQuery r, CancellationToken ct)
    {
        var access = await sender.Send(new GetTicketAccessQuery(r.TicketId), ct);
        if (!access.IsSuccess) return Result.NotFound();
        return await db.Documents.AsNoTracking()
            .Where(x => x.TicketId == r.TicketId && (!x.IsInternal || !access.Value.IsCustomer)).OrderBy(x => x.CreatedAtUtc)
            .Select(x => new DocumentInfo(x.Id, x.FileName, x.ContentType, x.Size, x.IsInternal, x.UploadedBy, x.CreatedAtUtc,
                user.IsManager || x.UploadedById == user.Id)).ToListAsync(ct);
    }
}

internal class UploadDocumentHandler(DocumentsDbContext db, ISender sender, ICurrentUser user) : IRequestHandler<UploadDocumentCommand, Result<DocumentInfo>>
{
    public async Task<Result<DocumentInfo>> Handle(UploadDocumentCommand r, CancellationToken ct)
    {
        var access = await sender.Send(new GetTicketAccessQuery(r.TicketId), ct);
        if (!access.IsSuccess) return Result.NotFound();
        if (access.Value.IsCustomer && access.Value.Ticket.Status == TicketStatus.Closed) return Result.Error("This ticket is closed.");

        var name = FileRules.CleanName(r.FileName);
        var (contentType, problem) = FileRules.Check(name, r.Bytes);
        if (problem is not null) return Result.Invalid(new ValidationError("file", problem, "file", ValidationSeverity.Error));
        if (await db.Documents.CountAsync(x => x.TicketId == r.TicketId, ct) >= FileRules.MaxPerTicket)
            return Result.Error($"A ticket can hold up to {FileRules.MaxPerTicket} files.");

        var document = new Document
        {
            TicketId = r.TicketId, FileName = name, ContentType = contentType!, Size = r.Bytes.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(r.Bytes)), IsInternal = r.IsInternal && !access.Value.IsCustomer,
            UploadedById = user.Id, UploadedBy = user.Name ?? "Someone"
        };
        db.Documents.Add(document);
        db.Contents.Add(new DocumentContent { DocumentId = document.Id, Bytes = r.Bytes });
        await db.SaveChangesAsync(ct);
        return new DocumentInfo(document.Id, name, document.ContentType, document.Size, document.IsInternal, document.UploadedBy, document.CreatedAtUtc, true);
    }
}

internal class DownloadDocumentHandler(DocumentsDbContext db, ISender sender) : IRequestHandler<DownloadDocumentQuery, Result<DownloadedFile>>
{
    public async Task<Result<DownloadedFile>> Handle(DownloadDocumentQuery r, CancellationToken ct)
    {
        var document = await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id, ct);
        if (document is null) return Result.NotFound();
        var access = await sender.Send(new GetTicketAccessQuery(document.TicketId), ct);
        // Same answer whether it's missing or hidden, so nobody can go fishing for IDs.
        if (!access.IsSuccess || (document.IsInternal && access.Value.IsCustomer)) return Result.NotFound();
        var bytes = await db.Contents.Where(x => x.DocumentId == r.Id).Select(x => x.Bytes).FirstAsync(ct);
        return new DownloadedFile(document.FileName, document.ContentType, bytes);
    }
}

internal class DeleteDocumentHandler(DocumentsDbContext db, ISender sender, ICurrentUser user) : IRequestHandler<DeleteDocumentCommand, Result>
{
    public async Task<Result> Handle(DeleteDocumentCommand r, CancellationToken ct)
    {
        var document = await db.Documents.FirstOrDefaultAsync(x => x.Id == r.Id, ct);
        if (document is null) return Result.NotFound();
        var access = await sender.Send(new GetTicketAccessQuery(document.TicketId), ct);
        if (!access.IsSuccess || (document.IsInternal && access.Value.IsCustomer)) return Result.NotFound();
        if (!user.IsManager && document.UploadedById != user.Id) return Result.Forbidden("Only the person who added this file, or a manager, can delete it.");
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>When tickets are merged, their files move along.</summary>
internal class MoveFilesOnMerge(DocumentsDbContext db) : INotificationHandler<TicketMerged>
{
    public async Task Handle(TicketMerged e, CancellationToken ct)
    {
        if (await db.AlreadyHandledAsync(e, nameof(MoveFilesOnMerge), ct)) return;
        foreach (var document in await db.Documents.Where(x => x.TicketId == e.Ticket.Id).ToListAsync(ct)) document.TicketId = e.IntoTicketId;
        db.MarkHandled(e, nameof(MoveFilesOnMerge));
        await db.SaveChangesAsync(ct);
    }
}

public sealed class DocumentsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddModuleDbContext<DocumentsDbContext>(config, "documents");

    // Staff and customers share these. The handlers check who may see which ticket.
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").WithTags("Documents");
        g.MapGet("/tickets/{ticketId:guid}/documents", async (Guid ticketId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListDocumentsQuery(ticketId), ct)).ToApi()).Produces<IReadOnlyList<DocumentInfo>>();

        g.MapPost("/tickets/{ticketId:guid}/documents", async (Guid ticketId, IFormFile file, [FromForm] bool? isInternal, ISender sender, CancellationToken ct) =>
            {
                if (file.Length > FileRules.MaxBytes)
                    return Result<DocumentInfo>.Invalid(new ValidationError("file", "That file is too big. The limit is 10 MB.", "file", ValidationSeverity.Error)).ToApi();
                var bytes = new byte[file.Length];
                await using var stream = file.OpenReadStream();
                await stream.ReadExactlyAsync(bytes, ct);
                return (await sender.Send(new UploadDocumentCommand(ticketId, file.FileName, bytes, isInternal ?? false), ct)).ToApi();
            })
            .DisableAntiforgery() // Every change already needs our own header. See RequireAppHeader in the web project.
            .WithMetadata(new RequestSizeLimitAttribute(FileRules.MaxBytes + 1024 * 1024))
            .RequireRateLimiting(RateLimits.Uploads).Produces<DocumentInfo>();

        g.MapGet("/documents/{id:guid}/download", async (Guid id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new DownloadDocumentQuery(id), ct)).ToApi(x => Results.File(x.Bytes, x.ContentType, x.FileName)))
            .WithSecurityHeadersPolicy(HeaderPolicies.Download);
        g.MapDelete("/documents/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeleteDocumentCommand(id), ct)).ToApi()).Produces(204);
    }
}
