using System.Net;
using alealamia.API.Middleware;
using alealamia.Domain.Constants;
using alealamia.Integration.Tests.Support;

namespace alealamia.Integration.Tests.Api;

/// <summary>Input limits: bad input is a 400 that names the field, never a 500 from the database.</summary>
[Collection(ApiCollection.Name)]
public class ValidationEndToEndTests
{
    private readonly ApiFixture _api;

    public ValidationEndToEndTests(ApiFixture api)
    {
        _api = api;
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATooLongName_IsRejectedWith400_AndTheFieldIsNamed()
    {
        var response = await _api.Admin.PostJsonAsync("api/admin/services", new
        {
            name = new string('x', 151),
            description = "Valid description."
        });

        await response.ExpectAsync(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("name", body, StringComparison.OrdinalIgnoreCase);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ATooLongDescription_IsRejectedWith400()
    {
        var response = await _api.Admin.PostJsonAsync("api/admin/services", new
        {
            name = "Valid name " + Guid.NewGuid().ToString("N")[..8],
            description = new string('d', 2001)
        });

        await response.ExpectAsync(HttpStatusCode.BadRequest);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task AValueAtTheLimit_IsStillAccepted()
    {
        var response = await _api.Admin.PostJsonAsync("api/admin/services", new
        {
            name = new string('n', 150),
            description = new string('d', 2000)
        });

        await response.ExpectAsync(HttpStatusCode.Created);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task AProject_WithATooLongTitle_IsRejectedWith400()
    {
        var (client, _, _) = await _api.RegisterAsync(AppRoles.Client);
        using var http = client;

        var response = await client.PostJsonAsync("api/projects", new
        {
            title = new string('t', 201),
            description = "x",
            currency = "EGP",
            services = new[] { new { serviceId = 1 } }
        });

        await response.ExpectAsync(HttpStatusCode.BadRequest);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ARegistration_WithAnInvalidEmailOrAnOversizedName_IsRejectedWith400()
    {
        using var anonymous = _api.CreateAnonymousClient();

        var badEmail = await anonymous.PostJsonAsync("api/Auth/register", new
        {
            firstName = "A", lastName = "B", email = "not-an-email", password = ApiFixture.UserPassword, role = AppRoles.Client
        });
        var longName = await anonymous.PostJsonAsync("api/Auth/register", new
        {
            firstName = new string('a', 101), lastName = "B", email = $"long.{Guid.NewGuid():N}@e2e.test", password = ApiFixture.UserPassword, role = AppRoles.Client
        });

        await badEmail.ExpectAsync(HttpStatusCode.BadRequest);
        await longName.ExpectAsync(HttpStatusCode.BadRequest);
    }

    [SqlServerFact]
    public async System.Threading.Tasks.Task ASkill_WithATooLongName_IsRejectedWith400()
    {
        var response = await _api.Admin.PostJsonAsync("api/Skill", new { name = new string('s', 201), description = "x" });

        await response.ExpectAsync(HttpStatusCode.BadRequest);
    }

    // ---------------------------------------------------------------- database error mapping

    [Theory]
    [InlineData(2601, 409)]
    [InlineData(2627, 409)]
    [InlineData(547, 409)]
    [InlineData(2628, 400)]
    [InlineData(8152, 400)]
    public void DatabaseConstraintErrors_MapToTheirStatus(int sqlNumber, int expectedStatus)
    {
        var mapped = DatabaseErrorMap.Classify(sqlNumber);

        Assert.NotNull(mapped);
        Assert.Equal(expectedStatus, mapped!.Value.Status);
        Assert.False(string.IsNullOrWhiteSpace(mapped.Value.Detail));
    }

    [Theory]
    [InlineData(1205)] // deadlock victim
    [InlineData(-2)]   // timeout
    [InlineData(18456)] // login failed
    public void OtherDatabaseErrors_AreNotMapped_SoTheyStayServerErrors(int sqlNumber)
        => Assert.Null(DatabaseErrorMap.Classify(sqlNumber));

    [Fact]
    public void ANonDatabaseException_IsNotMapped()
        => Assert.Null(DatabaseErrorMap.Classify(new InvalidOperationException("x")));
}
