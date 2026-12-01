using System.Net;
using System.Text;
using System.Text.Json;
using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteOperationReplayTests
{
    private sealed class Transport(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage r,
            CancellationToken t
        ) => send(r);
    }

    [Theory]
    [InlineData("messages.send")]
    [InlineData("reports.resolve")]
    [InlineData("reports.take")]
    public async Task AppliedButLostResponseReconcilesExactPayloadOnceAcrossNavigationAndReconnect(
        string action
    )
    {
        var requests = new List<string>();
        var effects = 0;
        string? saved = null;
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "test",
            new Transport(async request =>
            {
                var body = await request.Content!.ReadAsStringAsync();
                requests.Add(body);
                if (saved == null)
                {
                    saved = body;
                    effects++;
                    throw new HttpRequestException("response lost after apply");
                }
                Assert.Equal(saved, body);
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"ok\":true,\"data\":{\"saved\":true,\"entity_id\":42}}",
                        Encoding.UTF8,
                        "application/json"
                    ),
                };
            })
        );
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call(
                action,
                "76561198000000000",
                new() { ["message"] = "one", ["report_id"] = 42 },
                default
            )
        );
        Assert.True(client.HasPending("76561198000000000"));
        // A new screen/connection supplies the same SteamID but cannot submit another mutation.
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call(action, "76561198000000000", new() { ["message"] = "changed" }, default)
        );
        Assert.Single(requests);
        var result = await client.Call("pending.reconcile", "76561198000000000", null, default);
        Assert.Equal(42, result.GetProperty("entity_id").GetInt32());
        Assert.Equal(1, effects);
        Assert.Equal(2, requests.Count);
        Assert.False(client.HasPending("76561198000000000"));
    }

    [Theory]
    [InlineData(403)]
    [InlineData(409)]
    [InlineData(503)]
    public async Task PendingLedgerResponseKeepsOriginalIdAndBlocksReplacement(int status)
    {
        var bodies = new List<string>();
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "test",
            new Transport(async request =>
            {
                bodies.Add(await request.Content!.ReadAsStringAsync());
                return new((HttpStatusCode)status)
                {
                    Content = new StringContent(
                        "{\"ok\":false,\"error\":\"request_outcome_unknown\"}"
                    ),
                };
            })
        );
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call(
                "messages.send",
                "76561198000000000",
                new() { ["message"] = "one" },
                default
            )
        );
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call("pending.reconcile", "76561198000000000", null, default)
        );
        await Assert.ThrowsAsync<HudSitePendingException>(() =>
            client.Call(
                "messages.send",
                "76561198000000000",
                new() { ["message"] = "two" },
                default
            )
        );
        Assert.Equal(2, bodies.Count);
        Assert.Equal(bodies[0], bodies[1]);
        Assert.True(client.HasPending("76561198000000000"));
    }

    [Fact]
    public async Task DisconnectCancellationRetainsOperationForReconnectedActor()
    {
        using var stop = new CancellationTokenSource();
        var calls = 0;
        string? original = null;
        using var client = new HudSiteClient(
            new() { ServerId = 13 },
            "test",
            new Transport(async request =>
            {
                var bytes = await request.Content!.ReadAsStringAsync();
                calls++;
                if (calls == 1)
                {
                    original = bytes;
                    stop.Cancel();
                    throw new OperationCanceledException(stop.Token);
                }
                Assert.Equal(original, bytes);
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"ok\":true,\"data\":{\"message_id\":18}}"),
                };
            })
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.Call(
                "messages.send",
                "76561198000000000",
                new() { ["message"] = "one" },
                stop.Token
            )
        );
        Assert.True(client.HasPending("76561198000000000"));
        var result = await client.Call("pending.reconcile", "76561198000000000", null, default);
        Assert.Equal(18, result.GetProperty("message_id").GetInt32());
    }

    [Fact]
    public async Task ReloadRestoresDurableIntentBeforeReconciliationWithoutStoringKey()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hud-intent-" + Guid.NewGuid());
        var file = Path.Combine(folder, "pending.json");
        string? original = null;
        var calls = 0;
        HttpMessageHandler TransportFor() =>
            new Transport(async request =>
            {
                var bytes = await request.Content!.ReadAsStringAsync();
                calls++;
                if (calls == 1)
                {
                    original = bytes;
                    throw new HttpRequestException("lost");
                }
                Assert.Equal(original, bytes);
                return new(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"ok\":true,\"data\":{\"saved\":true}}"),
                };
            });
        try
        {
            using (
                var first = new HudSiteClient(
                    new() { ServerId = 13 },
                    "synthetic-private-key",
                    TransportFor(),
                    file
                )
            )
                await Assert.ThrowsAsync<HudSitePendingException>(() =>
                    first.Call(
                        "messages.send",
                        "76561198000000000",
                        new() { ["message"] = "one" },
                        default
                    )
                );
            Assert.DoesNotContain("synthetic-private-key", await File.ReadAllTextAsync(file));
            using (
                var reloaded = new HudSiteClient(
                    new() { ServerId = 13 },
                    "synthetic-private-key",
                    TransportFor(),
                    file
                )
            )
            {
                Assert.True(reloaded.HasPending("76561198000000000"));
                await reloaded.Call("pending.reconcile", "76561198000000000", null, default);
                Assert.False(reloaded.HasPending("76561198000000000"));
            }
            using var final = new HudSiteClient(
                new() { ServerId = 13 },
                "synthetic-private-key",
                TransportFor(),
                file
            );
            Assert.False(final.HasPending("76561198000000000"));
        }
        finally
        {
            if (File.Exists(file))
                File.Delete(file);
            if (Directory.Exists(folder))
                Directory.Delete(folder);
        }
    }
}
