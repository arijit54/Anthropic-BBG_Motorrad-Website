using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Identity.Application.Abstractions;
using BBG.Identity.Domain;

namespace BBG.Identity.Application.UseCases;

/// <summary>OAuth2-style client-credentials grant for service-to-service REST calls.</summary>
public sealed record IssueServiceTokenCommand(string ClientId, string ClientSecret) : ICommand<AccessToken>;

internal sealed class IssueServiceTokenHandler(IServiceClientValidator clients, ITokenIssuer tokens)
    : ICommandHandler<IssueServiceTokenCommand, AccessToken>
{
    public Task<Result<AccessToken>> HandleAsync(IssueServiceTokenCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(clients.IsValid(command.ClientId, command.ClientSecret)
            ? Result<AccessToken>.Success(tokens.IssueForService(command.ClientId))
            : Result<AccessToken>.Failure(IdentityErrors.InvalidClient));
}
