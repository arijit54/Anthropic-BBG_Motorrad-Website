using System.Reflection;

namespace BBG.ArchitectureTests;

/// <summary>
/// Guards the microservice boundaries at build time. If any of these fail, someone has started
/// turning the system back into a (distributed) monolith.
/// </summary>
public class ServiceBoundaryTests
{
    private static readonly string[] Services = ["Identity", "Members", "Rides", "Registrations", "Notifications", "Tracking", "Community", "Gear"];
    private static readonly string[] Layers = ["Domain", "Application", "Infrastructure", "Api"];

    public static TheoryData<string> AllServices() => new(Services);

    private static Assembly Load(string service, string layer) => Assembly.Load($"BBG.{service}.{layer}");

    private static IEnumerable<string> ReferencesOf(string service, string layer) =>
        Load(service, layer).GetReferencedAssemblies().Select(a => a.Name!);

    [Theory]
    [MemberData(nameof(AllServices))]
    public void A_service_never_references_another_service(string service)
    {
        var others = Services.Where(s => s != service).Select(s => $"BBG.{s}.").ToArray();

        foreach (var layer in Layers)
        {
            var violations = ReferencesOf(service, layer).Where(r => others.Any(r.StartsWith)).ToList();
            Assert.True(violations.Count == 0, $"BBG.{service}.{layer} references {string.Join(", ", violations)}. Services may only talk via REST or the broker.");
        }
    }

    [Theory]
    [MemberData(nameof(AllServices))]
    public void Domain_is_free_of_infrastructure_and_frameworks(string service)
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "RabbitMQ", "BBG.BuildingBlocks.Messaging", "BBG.Contracts"];
        var violations = ReferencesOf(service, "Domain").Where(r => forbidden.Any(r.StartsWith)).ToList();
        Assert.True(violations.Count == 0, $"BBG.{service}.Domain references {string.Join(", ", violations)}.");
    }

    [Theory]
    [MemberData(nameof(AllServices))]
    public void Application_depends_on_abstractions_not_implementations(string service)
    {
        string[] forbidden =
        [
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "RabbitMQ", "Azure.",
            "BBG.BuildingBlocks.Messaging.RabbitMQ", "BBG.BuildingBlocks.Messaging.AzureServiceBus", "BBG.BuildingBlocks.Messaging.Hosting",
            "BBG.BuildingBlocks.Messaging.Outbox", "BBG.BuildingBlocks.Http",
            $"BBG.{service}.Infrastructure", $"BBG.{service}.Api"
        ];
        var violations = ReferencesOf(service, "Application").Where(r => forbidden.Any(r.StartsWith)).ToList();
        Assert.True(violations.Count == 0, $"BBG.{service}.Application references {string.Join(", ", violations)}.");
    }

    [Theory]
    [MemberData(nameof(AllServices))]
    public void Each_service_owns_its_own_database_schema(string service)
    {
        var infrastructure = Load(service, "Infrastructure");
        var dbContexts = infrastructure.GetTypes().Where(t => t.BaseType?.FullName == "Microsoft.EntityFrameworkCore.DbContext").ToList();
        Assert.Single(dbContexts);
        Assert.Equal($"{service}DbContext", dbContexts[0].Name);
    }
}
