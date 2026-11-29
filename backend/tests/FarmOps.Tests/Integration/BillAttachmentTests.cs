using System.Net;
using System.Net.Http.Headers;
using FarmOps.Application.Common;
using FarmOps.Application.Features.Expenses;
using FarmOps.Domain.Enums;

namespace FarmOps.Tests.Integration;

public sealed class BillAttachmentTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(6));

    private static readonly byte[] Png =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 73, 72, 68, 82];

    private static MultipartFormDataContent Upload(byte[] bytes, string name = "bill.png", string type = "image/png")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        return new MultipartFormDataContent { { file, "file", name } };
    }

    private async Task<(HttpClient Client, ExpenseDto Expense)> SetupAsync()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        return (owner, await AddExpenseAsync(owner, Expense(farm.Id, 500, Day)));
    }

    [Fact]
    public async Task A_bill_image_is_stored_with_the_expense_and_can_be_downloaded()
    {
        var (owner, expense) = await SetupAsync();

        var created = await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dto = await ReadAsync<AttachmentDto>(created);
        Assert.Equal("image/png", dto.ContentType);
        Assert.Equal(Png.Length, dto.SizeBytes);

        var list = await ReadAsync<List<AttachmentDto>>(await owner.GetAsync($"/api/v1/expenses/{expense.Id}/attachments"));
        Assert.Single(list);

        var page = await ReadAsync<PagedResult<ExpenseDto>>(await owner.GetAsync("/api/v1/expenses"));
        Assert.Equal(1, page.Items.Single(e => e.Id == expense.Id).AttachmentCount);

        var file = await owner.GetAsync($"/api/v1/expense-attachments/{dto.Id}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/png", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await file.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/expense-attachments/{dto.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/expense-attachments/{dto.Id}")).StatusCode);
    }

    [Fact]
    public async Task Files_that_are_not_images_or_pdfs_are_rejected_even_if_renamed()
    {
        var (owner, expense) = await SetupAsync();
        var script = "<script>alert(1)</script>"u8.ToArray();

        var response = await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(script, "bill.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Oversized_files_and_a_sixth_file_are_rejected()
    {
        var (owner, expense) = await SetupAsync();

        var big = new byte[5 * 1024 * 1024 + 1];
        Png.CopyTo(big, 0);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(big))).StatusCode);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Created, (await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png))).StatusCode);
    }

    [Fact]
    public async Task Workers_cannot_reach_bills_and_other_businesses_cannot_see_them()
    {
        var (owner, expense) = await SetupAsync();
        var attachment = await ReadAsync<AttachmentDto>(await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png)));

        var worker = await MemberAsync(owner, UserRole.Worker);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync($"/api/v1/expense-attachments/{attachment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await worker.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png))).StatusCode);

        var stranger = await OwnerAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/expense-attachments/{attachment.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", Upload(Png))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/v1/expense-attachments/{attachment.Id}")).StatusCode);
    }
}

public sealed class DiskStorageFactory : ApiFactory
{
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), $"farmops-bills-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Storage:Provider", "Disk");
        builder.UseSetting("Storage:Path", Folder);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
    }
}

public sealed class DiskBillStorageTests(DiskStorageFactory factory) : ApiTestBase(factory), IClassFixture<DiskStorageFactory>
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    [Fact]
    public async Task Bills_can_be_kept_on_disk_instead_of_the_database()
    {
        var owner = await OwnerAsync();
        var farm = await CreateFarmAsync(owner);
        var expense = await AddExpenseAsync(owner, Expense(farm.Id, 90, DateOnly.FromDateTime(DateTime.UtcNow)));

        var content = new MultipartFormDataContent { { new ByteArrayContent(Png) { Headers = { ContentType = new MediaTypeHeaderValue("image/png") } }, "file", "b.png" } };
        var created = await ReadAsync<AttachmentDto>(await owner.PostAsync($"/api/v1/expenses/{expense.Id}/attachments", content));

        Assert.Single(Directory.GetFiles(factory.Folder, "*", SearchOption.AllDirectories));
        var file = await owner.GetAsync($"/api/v1/expense-attachments/{created.Id}");
        Assert.Equal(Png, await file.Content.ReadAsByteArrayAsync());

        await owner.DeleteAsync($"/api/v1/expense-attachments/{created.Id}");
        Assert.Empty(Directory.GetFiles(factory.Folder, "*", SearchOption.AllDirectories));
    }
}
