using System.Net;
using System.Net.Http.Headers;
using alealamia.Application.DTOs.Files;
using alealamia.Application.DTOs.Support;
using alealamia.Domain.Constants;
using alealamia.Domain.Enums;
using alealamia.Integration.Tests.Support;

namespace alealamia.Integration.Tests.Api;

[Collection(ApiCollection.Name)]
public class SupportEndToEndTests
{
    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"u8.ToArray();

    private readonly ApiFixture _api;

    public SupportEndToEndTests(ApiFixture api)
    {
        _api = api;
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATicketLivesThroughItsWholeLife()
    {
        var (client, _, _) = await _api.RegisterAsync(AppRoles.Client);

        var created = await client.PostJsonAsync("api/support/tickets", new { subject = "My project", priority = 2, initialMessage = "When does it start?" });
        await created.ExpectAsync(HttpStatusCode.Created);
        var ticket = await created.ReadAsync<SupportTicketDto>();
        Assert.Equal(SupportTicketStatus.Open, ticket.Status);

        var mine = await client.GetAsAsync<List<SupportTicketDto>>("api/support/tickets");
        Assert.Contains(mine, t => t.Id == ticket.Id);

        // the team sees it, answers, and the ticket moves to InProgress
        var asAdmin = await _api.Admin.GetAsAsync<SupportTicketDetailsDto>($"api/support/tickets/{ticket.Id}");
        Assert.Single(asAdmin.Messages);

        await (await _api.Admin.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "Next week." }))
            .ExpectAsync(HttpStatusCode.Created);
        var afterReply = await client.GetAsAsync<SupportTicketDetailsDto>($"api/support/tickets/{ticket.Id}");
        Assert.Equal(SupportTicketStatus.InProgress, afterReply.Status);
        Assert.Equal(2, afterReply.Messages.Count);

        await (await client.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "Thanks!" }))
            .ExpectAsync(HttpStatusCode.Created);

        var queue = await _api.Admin.GetAsAsync<List<SupportTicketDto>>("api/admin/support/tickets?status=1");
        Assert.Contains(queue, t => t.Id == ticket.Id);

        var closed = await client.PostAsync($"api/support/tickets/{ticket.Id}/close", null);
        await closed.ExpectAsync(HttpStatusCode.OK);
        Assert.NotNull((await closed.ReadAsync<SupportTicketDto>()).ClosedAt);

        await (await client.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "One more thing" }))
            .ExpectAsync(HttpStatusCode.Conflict);
        await (await client.PostAsync($"api/support/tickets/{ticket.Id}/close", null)).ExpectAsync(HttpStatusCode.Conflict);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATicket_IsPrivateToItsOwner_AndTheTeam()
    {
        var (owner, _, _) = await _api.RegisterAsync(AppRoles.Client);
        var (stranger, _, _) = await _api.RegisterAsync(AppRoles.Client);
        var ticket = await OpenAsync(owner);

        await (await stranger.GetAsync($"api/support/tickets/{ticket.Id}")).ExpectAsync(HttpStatusCode.NotFound);
        await (await stranger.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "Let me in" })).ExpectAsync(HttpStatusCode.NotFound);
        await (await stranger.PostAsync($"api/support/tickets/{ticket.Id}/close", null)).ExpectAsync(HttpStatusCode.NotFound);

        var strangerList = await stranger.GetAsAsync<List<SupportTicketDto>>("api/support/tickets");
        Assert.DoesNotContain(strangerList, t => t.Id == ticket.Id);

        await (await owner.GetAsync("api/admin/support/tickets")).ExpectAsync(HttpStatusCode.Forbidden);
        await (await owner.PatchJsonAsync($"api/admin/support/tickets/{ticket.Id}/status", new { status = 2 })).ExpectAsync(HttpStatusCode.Forbidden);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task TheTeamCanChangeStatusAndPriority_ButNotReopenAClosedTicket()
    {
        var (owner, _, _) = await _api.RegisterAsync(AppRoles.Client);
        var ticket = await OpenAsync(owner);

        var updated = await _api.Admin.PatchJsonAsync($"api/admin/support/tickets/{ticket.Id}/status", new { status = 1, priority = 3 });
        await updated.ExpectAsync(HttpStatusCode.OK);
        var dto = await updated.ReadAsync<SupportTicketDto>();
        Assert.Equal(SupportTicketStatus.InProgress, dto.Status);
        Assert.Equal(SupportPriority.Urgent, dto.Priority);

        await (await _api.Admin.PatchJsonAsync($"api/admin/support/tickets/{ticket.Id}/status", new { status = 2 })).ExpectAsync(HttpStatusCode.OK);
        await (await _api.Admin.PatchJsonAsync($"api/admin/support/tickets/{ticket.Id}/status", new { status = 0 })).ExpectAsync(HttpStatusCode.Conflict);
        await (await _api.Admin.PatchJsonAsync("api/admin/support/tickets/999999/status", new { status = 1 })).ExpectAsync(HttpStatusCode.NotFound);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task InvalidInput_IsA400_AndRolesAreChecked()
    {
        var (client, _, _) = await _api.RegisterAsync(AppRoles.Client);

        await (await client.PostJsonAsync("api/support/tickets", new { subject = "", initialMessage = "x" })).ExpectAsync(HttpStatusCode.BadRequest);
        await (await client.PostJsonAsync("api/support/tickets", new { subject = new string('s', 201), initialMessage = "x" })).ExpectAsync(HttpStatusCode.BadRequest);
        await (await client.PostJsonAsync("api/support/tickets", new { subject = "ok", initialMessage = " " })).ExpectAsync(HttpStatusCode.BadRequest);

        var ticket = await OpenAsync(client);
        await (await client.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "" })).ExpectAsync(HttpStatusCode.BadRequest);
        await (await client.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "x", fileIds = new[] { 1, 2, 3, 4, 5, 6 } })).ExpectAsync(HttpStatusCode.BadRequest);

        await (await _api.Admin.PostJsonAsync("api/support/tickets", new { subject = "Admin", initialMessage = "x" })).ExpectAsync(HttpStatusCode.Forbidden);
        using var anonymous = _api.CreateAnonymousClient();
        await (await anonymous.GetAsync("api/support/tickets")).ExpectAsync(HttpStatusCode.Unauthorized);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task AnAttachment_MustBeTheSendersOwnUpload_AndIsDownloadableByTheParticipantsOnly()
    {
        var world = await _api.CreateWorldAsync();
        var freelancer = await _api.CreateFreelancerAsync(world);
        var stranger = await _api.CreateFreelancerAsync(await _api.CreateWorldAsync());
        var ticket = await OpenAsync(freelancer.Http);

        var strangerFile = await UploadAsync(stranger.Http);
        await (await freelancer.Http.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "See file", fileIds = new[] { strangerFile.Id } }))
            .ExpectAsync(HttpStatusCode.BadRequest);

        var file = await UploadAsync(freelancer.Http);
        await (await freelancer.Http.PostJsonAsync($"api/support/tickets/{ticket.Id}/messages", new { messageText = "Screenshot", fileIds = new[] { file.Id } }))
            .ExpectAsync(HttpStatusCode.Created);

        var download = await freelancer.Http.GetAsync($"api/support/tickets/{ticket.Id}/files/{file.Id}/download");
        await download.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        await (await _api.Admin.GetAsync($"api/support/tickets/{ticket.Id}/files/{file.Id}/download")).ExpectAsync(HttpStatusCode.OK);

        await (await stranger.Http.GetAsync($"api/support/tickets/{ticket.Id}/files/{file.Id}/download")).ExpectAsync(HttpStatusCode.NotFound);
        await (await freelancer.Http.GetAsync($"api/support/tickets/{ticket.Id}/files/{strangerFile.Id}/download")).ExpectAsync(HttpStatusCode.NotFound);
    }

    private static async System.Threading.Tasks.Task<SupportTicketDto> OpenAsync(HttpClient client)
    {
        var response = await client.PostJsonAsync("api/support/tickets", new { subject = "E2E ticket", initialMessage = "Created by the support tests." });
        await response.ExpectAsync(HttpStatusCode.Created);
        return await response.ReadAsync<SupportTicketDto>();
    }

    private static async System.Threading.Tasks.Task<FileDto> UploadAsync(HttpClient client)
    {
        var part = new ByteArrayContent(Pdf);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var form = new MultipartFormDataContent { { part, "File", "support.pdf" } };

        var response = await client.PostAsync("api/files", form);
        await response.ExpectAsync(HttpStatusCode.OK);
        return await response.ReadAsync<FileDto>();
    }
}
