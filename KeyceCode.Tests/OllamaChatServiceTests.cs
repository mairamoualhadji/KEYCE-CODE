using System.Net;
using System.Net.Http.Json;
using KeyceCode.Services;
using Xunit;

namespace KeyceCode.Tests;

public sealed class OllamaChatServiceTests
{
    [Fact]
    public async Task ChatAsync_ReturnsAssistantContent()
    {
        string? requestBody = null;
        using var client = new HttpClient(new FakeHandler(
            "{\"message\":{\"role\":\"assistant\",\"content\":\"Bonjour\"}}",
            body => requestBody = body));
        var answer = await new OllamaChatService(client).ChatAsync("http://localhost:11434", "qwen2.5:3b", [("user", "Bonjour")]);
        Assert.Equal("Bonjour", answer);
        using var request = System.Text.Json.JsonDocument.Parse(requestBody!);
        Assert.Equal("qwen2.5:3b", request.RootElement.GetProperty("model").GetString());
    }

    private sealed class FakeHandler(string body, Action<string>? onRequest = null) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null) onRequest?.Invoke(await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(System.Text.Json.JsonSerializer.Deserialize<object>(body))
            };
        }
    }
}
