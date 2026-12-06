using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using BBG.BuildingBlocks.Web.Errors;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Application.UseCases;

namespace BBG.Identity.Api.Endpoints;

internal sealed class AuthEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity").WithTags("Identity").AllowAnonymous();

        group.MapPost("/register", async (RegisterUserCommand command, ICommandHandler<RegisterUserCommand, AuthResult> handler, CancellationToken ct) =>
            (await handler.HandleAsync(command, ct)).ToHttpResult(r => Results.Ok(r)));

        group.MapPost("/login", async (LoginCommand command, ICommandHandler<LoginCommand, AuthResult> handler, CancellationToken ct) =>
            (await handler.HandleAsync(command, ct)).ToHttpResult(r => Results.Ok(r)));

        // Service-to-service only: never exposed by the API gateway.
        app.MapPost("/internal/identity/token", async (IssueServiceTokenCommand command, ICommandHandler<IssueServiceTokenCommand, AccessToken> handler, CancellationToken ct) =>
                (await handler.HandleAsync(command, ct)).ToHttpResult(t => Results.Ok(new { accessToken = t.Token, expiresAt = t.ExpiresAt })))
            .WithTags("Internal")
            .AllowAnonymous();
    }
}
