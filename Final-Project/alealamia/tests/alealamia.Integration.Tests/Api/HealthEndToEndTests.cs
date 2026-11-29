using System.Net;
using alealamia.Integration.Tests.Support;

namespace alealamia.Integration.Tests.Api;

/// <summary>Health endpoints: anonymous, a bare status, and still protected by the security headers.</summary>
[Collection(ApiCollection.Name)]
public class HealthEndToEndTests
{
    private readonly ApiFixture _api;

    public HealthEndToEndTests(ApiFixture api)
    {
        _api = api;
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task Live_AndReady_AreHealthy_WithoutSigningIn()
    {
        using var client = _api.CreateAnonymousClient();

        var live = await client.GetAsync("health/live");
        var ready = await client.GetAsync("health/ready");

        await live.ExpectAsync(HttpStatusCode.OK);
        await ready.ExpectAsync(HttpStatusCode.OK);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync());
        Assert.Equal("nosniff", live.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
