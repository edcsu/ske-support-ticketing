using System.Net;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Documents;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Api.Tests;

[Collection(nameof(App))]
public class FileTests(App app)
{
    [Fact]
    public async Task A_download_matches_the_upload_and_delete_removes_the_bytes()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var other = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        byte[] bytes = [.. "%PDF-1.7\n"u8, .. Enumerable.Range(0, 5000).Select(x => (byte)(x * 7))];
        var id = (await (await agent.UploadAsync(ticket, "Résumé.pdf", bytes)).ReadAsync()).GetProperty("id").GetGuid();

        var download = await agent.Client.GetAsync($"/api/v1/documents/{id}/download");
        (await download.Content.ReadAsByteArrayAsync()).ShouldBe(bytes);
        download.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        download.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        download.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("sandbox");

        (await other.Client.DeleteAsync($"/api/v1/documents/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await agent.Client.DeleteAsync($"/api/v1/documents/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await app.UseAsync<DocumentsDbContext, bool>(db => db.Contents.AnyAsync(x => x.DocumentId == id))).ShouldBeFalse();
        (await agent.StatusOfAsync($"/api/v1/documents/{id}/download")).ShouldBe(404);
    }

    [Fact]
    public async Task Disguised_and_oversized_files_are_refused()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        (await agent.UploadAsync(ticket, "invoice.pdf", "MZ a program"u8.ToArray())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await agent.UploadAsync(ticket, "page.html", "<script>alert(1)</script>"u8.ToArray())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await agent.UploadAsync(ticket, "big.txt", [.. Enumerable.Repeat((byte)'a', 10 * 1024 * 1024 + 1)])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Exports_hold_the_right_rows_and_awkward_text()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        await app.TicketAsync(agent, company.MemberId, "Comma, \"quote\" and café");
        await app.TicketAsync(agent, company.MemberId, "=HYPERLINK(\"http://bad\")");
        var url = $"/api/v1/tickets/export?customerId={company.MemberId}&sort=number&format=";

        var csv = await agent.Client.GetByteArrayAsync(url + "csv");
        csv.Take(3).ShouldBe([0xEF, 0xBB, 0xBF]);
        var rows = ReadCsv(csv);
        rows.Count.ShouldBe(3);
        rows[1][1].ShouldBe("Comma, \"quote\" and café");
        rows[2][1].ShouldBe("'=HYPERLINK(\"http://bad\")");

        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await agent.Client.GetByteArrayAsync(url + "xlsx")));
        var sheet = await new StreamReader(zip.Entries.Single(x => x.FullName.EndsWith("sheet1.xml")).Open()).ReadToEndAsync();
        sheet.ShouldContain("café");
        sheet.Split("<row").Length.ShouldBe(4);
        sheet.ShouldNotContain("<f>");

        using var pdf = NetPdf.PdfFile.Open(await agent.Client.GetByteArrayAsync(url + "pdf"));
        pdf.ExtractText(0).ShouldContain("HYPERLINK");
        (await agent.StatusOfAsync(url + "exe")).ShouldBe(400);
    }

    [Theory]
    [InlineData("agents")]
    [InlineData("categories")]
    [InlineData("sla")]
    [InlineData("volume")]
    public async Task Every_report_exports_in_every_format(string name)
    {
        var manager = await app.SignInAsync(UserRole.Manager);
        foreach (var format in new[] { "csv", "xlsx", "pdf" })
            (await manager.Client.GetByteArrayAsync($"/api/v1/reports/{name}/export?format={format}")).Length.ShouldBeGreaterThan(20);
    }

    /// <summary>A small, plain CSV reader, so the test doesn't trust the same library that wrote the file.</summary>
    private static List<List<string>> ReadCsv(byte[] bytes)
    {
        var text = new StreamReader(new MemoryStream(bytes)).ReadToEnd();
        var rows = new List<List<string>> { new() { "" } };
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted && c == '"' && i + 1 < text.Length && text[i + 1] == '"') { rows[^1][^1] += '"'; i++; }
            else if (c == '"') quoted = !quoted;
            else if (!quoted && c == ',') rows[^1].Add("");
            else if (!quoted && c == '\n') rows.Add([""]);
            else if (c != '\r' || quoted) rows[^1][^1] += c;
        }
        if (rows[^1] is [""]) rows.RemoveAt(rows.Count - 1);
        return rows;
    }
}
