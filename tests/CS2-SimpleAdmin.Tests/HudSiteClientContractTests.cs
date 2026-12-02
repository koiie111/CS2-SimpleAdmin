using System.Net;
using System.Text;
using System.Text.Json;
using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteClientContractTests
{
    [Fact]
    public void FileCredentialsRequireOptInAndPreferTheEnvironment()
    {
        var directory = Directory.CreateTempSubdirectory();
        var variable = "HUD_TEST_" + Guid.NewGuid().ToString("N");
        var options = new HudSiteOptions { ApiKeyEnvironment = variable };
        try
        {
            var path = Path.Combine(directory.FullName, "hud-site.key");
            File.WriteAllText(path, "synthetic-file-key\n");
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            Assert.Null(HudSiteClient.ReadApiKey(options, directory.FullName));
            options.UseApiKeyFile = true;
            Assert.Equal("synthetic-file-key", HudSiteClient.ReadApiKey(options, directory.FullName));

            Environment.SetEnvironmentVariable(variable, "synthetic-env-key");
            Assert.Equal("synthetic-env-key", HudSiteClient.ReadApiKey(options, directory.FullName));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            directory.Delete(recursive: true);
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken token
        ) => send(request);
    }

    [Fact]
    public async Task MutationsCarryBoundIdentityAndOneRequestIdWithoutAutomaticRetry()
    {
        var calls = 0;
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "synthetic-test",
            new Handler(async request =>
            {
                calls++;
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var body = json.RootElement;
                Assert.Equal(1, body.GetProperty("schema").GetInt32());
                Assert.Equal(13, body.GetProperty("server_id").GetInt32());
                Assert.Equal("76561198000000000", body.GetProperty("steam_id").GetString());
                Assert.True(Guid.TryParse(body.GetProperty("request_id").GetString(), out _));
                return new(HttpStatusCode.ServiceUnavailable);
            })
        );
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call(
                "reports.resolve",
                "76561198000000000",
                new() { ["report_id"] = 42 },
                default
            )
        );
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task BatchDoesNotRequireMainPlayerAndPreservesCursor()
    {
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "synthetic-test",
            new Handler(async request =>
            {
                using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                Assert.False(json.RootElement.TryGetProperty("steam_id", out _));
                Assert.False(json.RootElement.TryGetProperty("request_id", out _));
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"ok\":true,\"data\":{\"players\":[{\"steam_id\":\"1\",\"next_cursor\":55,\"notifications\":[]}]}}",
                        Encoding.UTF8,
                        "application/json"
                    ),
                };
            })
        );
        var data = await client.Call(
            "notifications.batch",
            null,
            new() { ["players"] = new[] { new { steam_id = "1", after_id = 54 } } },
            default
        );
        Assert.Equal(55, data.GetProperty("players")[0].GetProperty("next_cursor").GetInt32());
    }

    [Fact]
    public void InsecureEndpointIsRejected() =>
        Assert.Throws<ArgumentException>(() =>
            new HudSiteClient(
                new() { Endpoint = "http://example.test" },
                "synthetic-test",
                new Handler(_ => throw new Exception())
            )
        );

    [Fact]
    public async Task EmptySuccessBodyFailsWithoutInventingDataOrRetry()
    {
        var calls = 0;
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "synthetic-test",
            new Handler(_ =>
            {
                calls++;
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") }
                );
            })
        );
        await Assert.ThrowsAnyAsync<JsonException>(() =>
            client.Call("notifications.batch", null, null, default)
        );
        Assert.Equal(1, calls);
    }
}
