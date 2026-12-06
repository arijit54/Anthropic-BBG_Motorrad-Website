using BBG.Identity.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace BBG.Identity.UnitTests;

public class ServiceClientValidatorTests
{
    private static ConfiguredServiceClientValidator With(string key, string secret) =>
        new(Options.Create(new ServiceClientsOptions { Clients = new() { [key] = secret } }));

    [Fact]
    public void Configured_id_and_secret_are_accepted() =>
        Assert.True(With("registrations-service", "s3cret").IsValid("registrations-service", "s3cret"));

    [Fact]
    public void Id_configured_with_underscores_is_accepted() =>
        Assert.True(With("registrations_service", "s3cret").IsValid("registrations-service", "s3cret"));

    [Theory]
    [InlineData("registrations-service", "wrong")]
    [InlineData("tracking-service", "s3cret")]
    [InlineData("registrations-service", "")]
    public void Wrong_secret_or_unknown_client_is_refused(string id, string secret) =>
        Assert.False(With("registrations_service", "s3cret").IsValid(id, secret));
}
