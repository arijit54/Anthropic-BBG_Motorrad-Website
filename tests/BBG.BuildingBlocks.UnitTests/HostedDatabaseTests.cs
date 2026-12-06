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

    [Theory]
    // The whole .env snippet from Neon's Connect dialog, pasted into DATABASE_URL.
    [InlineData("DATABASE_URL=\"postgresql://u:p@ep-x.neon.tech/neondb?sslmode=require&channel_binding=require\"\nDATABASE_URL_POOLED=\"postgresql://u:p@ep-x-pooler.neon.tech/neondb?sslmode=require\"")]
    // Only the start of it: the first URL followed by the next line.
    [InlineData("postgresql://u:p@ep-x.neon.tech/neondb?sslmode=require&channel_binding=require\"\ndatabase_url_pooled=\"postgresql://u:p@ep-x-pooler.neon.tech/neondb?sslmode=require")]
    // Quoted, with stray spaces.
    [InlineData("  'postgresql://u:p@ep-x.neon.tech/neondb?sslmode=require&channel_binding=require'  ")]
    public void A_pasted_snippet_uses_the_first_url_only(string pasted) =>
        Assert.Equal("Host=ep-x.neon.tech;Database=neondb;Username=u;Password=p;SSL Mode=Require;Channel Binding=Require",
            PostgresUrl.ToConnectionString(pasted));

    [Fact]
    public void The_driver_accepts_the_converted_settings()
    {
        var cs = PostgresUrl.ToConnectionString(
            "DATABASE_URL=\"postgresql://neondb_owner:p%40ss@ep-late-art-123.c-5.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require\"\nDATABASE_URL_POOLED=\"postgresql://x\"");

        var b = new Npgsql.NpgsqlConnectionStringBuilder(cs);

        Assert.Equal("ep-late-art-123.c-5.ap-southeast-1.aws.neon.tech", b.Host);
        Assert.Equal("neondb", b.Database);
        Assert.Equal("neondb_owner", b.Username);
        Assert.Equal("p@ss", b.Password);
        Assert.Equal(Npgsql.SslMode.Require, b.SslMode);
        Assert.Equal(Npgsql.ChannelBinding.Require, b.ChannelBinding);
    }

    [Fact]
    public void A_url_copied_with_the_password_still_hidden_is_reported_clearly()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PostgresUrl.ToConnectionString("postgresql://neondb_owner:********@ep-x.neon.tech/neondb?sslmode=require"));
        Assert.Contains("hidden password", ex.Message);
    }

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
