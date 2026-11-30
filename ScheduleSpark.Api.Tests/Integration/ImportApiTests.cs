using System.Text;
using System.Text.Json;

namespace ScheduleSpark.Api.Tests.Integration;

public sealed class ImportApiTests
{
    [Fact(DisplayName = "IT-09 ImportPreview_UsesConfiguredTestDatabase")]
    public async Task ImportPreview_UsesConfiguredTestDatabase()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var factory = await CustomWebApplicationFactory.CreateAsync();
        using var client = factory.CreateClient();
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent("Fall 2026"), "semester");
        var csv = new StringContent("Code,Title,Semester,Credits,Enrollment\nIMPORT 680,Import Integration,Fall 2026,3,20", Encoding.UTF8, "text/csv");
        content.Add(csv, "files", "Courses.csv");

        using var response = await client.PostAsync("/api/planning/import/preview", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        Assert.True(json.RootElement.GetProperty("canConfirm").GetBoolean());
        Assert.Equal("IMPORT 680", json.RootElement.GetProperty("batch").GetProperty("courses")[0].GetProperty("courseCode").GetString());
    }
}
