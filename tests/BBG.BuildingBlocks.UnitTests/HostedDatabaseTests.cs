using BBG.BuildingBlocks.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace BBG.BuildingBlocks.UnitTests;

public class HostedDatabaseTests
{
    [Fact]
    public void Neon_style_url_becomes_npgsql_keywords()
    {
        var cs = PostgresUrl.ToConnectionString(
            "postgresql://bbg_owner:p%40ss%3Bword@ep-cool-1234.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require");

        Assert.Equal(
            "Host=ep-cool-1234.ap-southeast-1.aws.neon.tech;Database=neondb;Username=bbg_owner;Password=\"p@ss;word\";SSL Mode=Require;Channel Binding=Require",
            cs);
    }

    [Fact]
    public void Port_and_postgres_scheme_are_kept()
    {
        Assert.Equal("Host=db.example;Port=6543;Database=app;Username=u;Password=p",
            PostgresUrl.ToConnectionString("postgres://u:p@db.example:6543/app"));
    }

    [Theory]
    [InlineData("verify-full", "VerifyFull")]
    [InlineData("disable", "Disable")]
    [InlineData("prefer", "Prefer")]
    public void Ssl_modes_are_translated(string libpq, string npgsql) =>
        Assert.EndsWith($"SSL Mode={npgsql}", PostgresUrl.ToConnectionString($"postgresql://u:p@h/d?sslmode={libpq}"));

    [Fact]
    public void Keyword_form_is_left_alone()
    {
        const string cs = "Host=rides-db;Database=rides;Username=bbg;Password=x";
        Assert.Equal(cs, PostgresUrl.ToConnectionString(cs));
    }

    [Fact]
    public void DATABASE_URL_replaces_the_service_connection_string()
    {
        var config = new ConfigurationManager();
        config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RidesDb"] = "",
            ["DATABASE_URL"] = "postgresql://u:p@neon.example/neondb?sslmode=require"
        });

        config.AddHostedDatabaseUrl();

        Assert.Equal("Host=neon.example;Database=neondb;Username=u;Password=p;SSL Mode=Require", config.GetConnectionString("RidesDb"));
    }

    [Fact]
    public void Without_DATABASE_URL_a_keyword_connection_string_is_untouched()
    {
        var config = new ConfigurationManager();
        config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:RidesDb"] = "Host=rides-db;Database=rides" });

        config.AddHostedDatabaseUrl();

        Assert.Equal("Host=rides-db;Database=rides", config.GetConnectionString("RidesDb"));
    }
}
