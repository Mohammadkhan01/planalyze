using System.Net;
using System.Net.Http.Json;
using TaskFlow.Application.Ai;
using TaskFlow.Application.Common;
using TaskFlow.Application.Tasks;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Tests.Integration;

public sealed class TaskEndpointsTests(ApiFactory factory) : ApiTestBase(factory)
{
    private static CreateTaskRequest NewTask(string title = "Write report") =>
        new(title, "Quarterly numbers", TaskPriority.High, DateTime.UtcNow.AddDays(5));

    [Fact]
    public async Task Create_get_update_delete_roundtrip()
    {
        var client = await AuthenticatedClientAsync();

        var created = await client.PostAsJsonAsync("/api/tasks", NewTask(), Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var task = await ReadAsync<TaskDto>(created);
        Assert.Equal(TaskItemStatus.Todo, task.Status);

        var updated = await client.PutAsJsonAsync($"/api/tasks/{task.Id}",
            new UpdateTaskRequest("Write final report", null, TaskPriority.Urgent, null), Json);
        Assert.Equal("Write final report", (await ReadAsync<TaskDto>(updated)).Title);

        var status = await client.PatchAsJsonAsync($"/api/tasks/{task.Id}/status", new ChangeStatusRequest(TaskItemStatus.Done), Json);
        Assert.Equal(TaskItemStatus.Done, (await ReadAsync<TaskDto>(status)).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/tasks/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/tasks/{task.Id}")).StatusCode);
    }

    [Fact]
    public async Task Users_cannot_access_each_others_tasks()
    {
        var alice = await AuthenticatedClientAsync();
        var bob = await AuthenticatedClientAsync();

        var task = await ReadAsync<TaskDto>(await alice.PostAsJsonAsync("/api/tasks", NewTask("Alice only"), Json));

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/tasks/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/tasks/{task.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await bob.PatchAsJsonAsync($"/api/tasks/{task.Id}/status", new ChangeStatusRequest(TaskItemStatus.Done), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/tasks/{task.Id}/ai/breakdown", null)).StatusCode);

        var bobList = await ReadAsync<PagedResult<TaskDto>>(await bob.GetAsync("/api/tasks"));
        Assert.Empty(bobList.Items);
    }

    [Fact]
    public async Task List_supports_filtering_search_and_paging()
    {
        var client = await AuthenticatedClientAsync();
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest($"Task {i}", null, i % 2 == 0 ? TaskPriority.Low : TaskPriority.High), Json);
        await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest("Unique banana", null), Json);

        var search = await ReadAsync<PagedResult<TaskDto>>(await client.GetAsync("/api/tasks?search=banana"));
        Assert.Single(search.Items);

        var low = await ReadAsync<PagedResult<TaskDto>>(await client.GetAsync("/api/tasks?priority=Low"));
        Assert.Equal(3, low.TotalCount);

        var page = await ReadAsync<PagedResult<TaskDto>>(await client.GetAsync("/api/tasks?page=2&pageSize=4"));
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(6, page.TotalCount);
    }

    [Fact]
    public async Task Validation_errors_return_400_problem_details()
    {
        var client = await AuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/tasks", new { title = "", priority = "Low" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var badEnum = await client.PostAsJsonAsync("/api/tasks", new { title = "x", priority = "Banana" });
        Assert.Equal(HttpStatusCode.BadRequest, badEnum.StatusCode);
    }

    [Fact]
    public async Task Subtasks_can_be_added_toggled_and_removed()
    {
        var client = await AuthenticatedClientAsync();
        var task = await ReadAsync<TaskDto>(await client.PostAsJsonAsync("/api/tasks", NewTask(), Json));

        var withSub = await ReadAsync<TaskDto>(await client.PostAsJsonAsync($"/api/tasks/{task.Id}/subtasks", new AddSubtaskRequest("Draft outline"), Json));
        var sub = Assert.Single(withSub.Subtasks);
        Assert.False(sub.IsDone);

        var toggled = await ReadAsync<TaskDto>(await client.PatchAsJsonAsync($"/api/tasks/{task.Id}/subtasks/{sub.Id}", new ToggleSubtaskRequest(true), Json));
        Assert.True(toggled.Subtasks.Single().IsDone);

        var removed = await ReadAsync<TaskDto>(await client.DeleteAsync($"/api/tasks/{task.Id}/subtasks/{sub.Id}"));
        Assert.Empty(removed.Subtasks);

        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/tasks/{task.Id}/subtasks/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Stats_reflect_task_states()
    {
        var client = await AuthenticatedClientAsync();
        await client.PostAsJsonAsync("/api/tasks", new CreateTaskRequest("Overdue", null, TaskPriority.Medium, DateTime.UtcNow.AddDays(-2)), Json);
        var done = await ReadAsync<TaskDto>(await client.PostAsJsonAsync("/api/tasks", NewTask("Finished"), Json));
        await client.PatchAsJsonAsync($"/api/tasks/{done.Id}/status", new ChangeStatusRequest(TaskItemStatus.Done), Json);

        var stats = await ReadAsync<TaskStatsDto>(await client.GetAsync("/api/tasks/stats"));
        Assert.Equal(new TaskStatsDto(1, 0, 1, 1), stats);
    }

    [Fact]
    public async Task Ai_analyze_returns_suggestion_without_persisting()
    {
        var client = await AuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/ai/analyze", new AnalyzeTaskRequest("Fix urgent production bug", null), Json);
        response.EnsureSuccessStatusCode();
        var suggestion = await ReadAsync<TaskSuggestionDto>(response);

        Assert.Equal(TaskPriority.Urgent, suggestion.SuggestedPriority);
        Assert.NotEmpty(suggestion.Subtasks);
        Assert.Empty((await ReadAsync<PagedResult<TaskDto>>(await client.GetAsync("/api/tasks"))).Items);
    }

    [Fact]
    public async Task Ai_breakdown_persists_subtasks_and_is_idempotent()
    {
        var client = await AuthenticatedClientAsync();
        var task = await ReadAsync<TaskDto>(await client.PostAsJsonAsync("/api/tasks", NewTask("Plan team offsite"), Json));

        var first = await ReadAsync<BreakdownResultDto>(await client.PostAsync($"/api/tasks/{task.Id}/ai/breakdown", null));
        Assert.True(first.AddedSubtasks > 0);
        Assert.Equal(first.AddedSubtasks, first.Task.Subtasks.Count);
        Assert.False(string.IsNullOrWhiteSpace(first.Task.AiSummary));

        var second = await ReadAsync<BreakdownResultDto>(await client.PostAsync($"/api/tasks/{task.Id}/ai/breakdown", null));
        Assert.Equal(0, second.AddedSubtasks);
        Assert.Equal(first.Task.Subtasks.Count, second.Task.Subtasks.Count);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await Anonymous().GetAsync("/health");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}
