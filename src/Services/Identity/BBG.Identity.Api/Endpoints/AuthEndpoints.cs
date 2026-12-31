using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Web.Endpoints;
using System.Security.Claims;
using BBG.BuildingBlocks.Web.Errors;
using BBG.BuildingBlocks.Web.Security;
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

        // E-mail verification and passwords. The links in the e-mails open website pages, which call these.
        group.MapPost("/verify-email", async (VerifyEmailCommand command, ICommandHandler<VerifyEmailCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(command, ct)).ToHttpResult(() => Results.NoContent()));

        group.MapPost("/password/forgot", async (RequestPasswordResetCommand command, ICommandHandler<RequestPasswordResetCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(command, ct)).ToHttpResult(() => Results.Accepted()));

        group.MapPost("/password/reset", async (ResetPasswordCommand command, ICommandHandler<ResetPasswordCommand, AuthResult> handler, CancellationToken ct) =>
            (await handler.HandleAsync(command, ct)).ToHttpResult(r => Results.Ok(r)));

        var account = app.MapGroup("/api/identity").WithTags("Identity").RequireAuthorization();

        account.MapGet("/me", async (ClaimsPrincipal user, IQueryHandler<GetMyAccountQuery, AccountDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new GetMyAccountQuery(user.GetUserId()), ct)).ToHttpResult(r => Results.Ok(r)));

        // While riding: a fresh token before the current one runs out (see RenewSessionCommand for how long that may go on).
        account.MapPost("/session/renew", async (ClaimsPrincipal user, ICommandHandler<RenewSessionCommand, AuthResult> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new RenewSessionCommand(user.GetUserId(), user.SignedInAt()), ct)).ToHttpResult(r => Results.Ok(r)));

        account.MapPost("/verify-email/resend", async (ClaimsPrincipal user, ICommandHandler<ResendVerificationCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ResendVerificationCommand(user.GetUserId()), ct)).ToHttpResult(() => Results.Accepted()));

        account.MapPost("/password/change", async (ChangePasswordRequest body, ClaimsPrincipal user, ICommandHandler<ChangePasswordCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ChangePasswordCommand(user.GetUserId(), body.CurrentPassword, body.NewPassword), ct)).ToHttpResult(() => Results.NoContent()));

        // Account deletion: the password again, then everything the club holds about the rider is erased.
        account.MapPost("/me/delete", async (DeleteAccountRequest body, ClaimsPrincipal user, ICommandHandler<DeleteAccountCommand> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new DeleteAccountCommand(user.GetUserId(), body.Password), ct)).ToHttpResult(() => Results.NoContent()));

        // Captains only: every account, removing a rider for good and who is captain (the captain's password is asked again).
        var riders = app.MapGroup("/api/identity/accounts").WithTags("Manage riders").RequireAuthorization(Policies.Admin);

        riders.MapGet("/", async (string? q, int? page, int? pageSize, IQueryHandler<ListAccountsQuery, AccountPageDto> handler, CancellationToken ct) =>
            (await handler.HandleAsync(new ListAccountsQuery(q, page ?? 1, pageSize ?? 50), ct)).ToHttpResult(r => Results.Ok(r)));

        riders.MapPost("/{riderId:guid}/remove", async (Guid riderId, RemoveRiderRequest body, ClaimsPrincipal user,
            ICommandHandler<RemoveRiderCommand> handler, ILogger<AuthEndpoints> logger, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new RemoveRiderCommand(user.GetUserId(), riderId, body.Password), ct);
            if (result.IsSuccess) logger.LogInformation("Captain {CaptainId} removed rider {RiderId}", user.GetUserId(), riderId);
            return result.ToHttpResult(() => Results.NoContent());
        });

        riders.MapPost("/{riderId:guid}/captain", async (Guid riderId, SetCaptainRequest body, ClaimsPrincipal user,
            ICommandHandler<SetCaptainCommand> handler, ILogger<AuthEndpoints> logger, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(new SetCaptainCommand(user.GetUserId(), riderId, body.IsCaptain, body.Password), ct);
            if (result.IsSuccess) logger.LogInformation("Captain {CaptainId} set captain = {IsCaptain} for {RiderId}", user.GetUserId(), body.IsCaptain, riderId);
            return result.ToHttpResult(() => Results.NoContent());
        });

        // Service-to-service only: never exposed by the API gateway.
        app.MapPost("/internal/identity/token", async (IssueServiceTokenCommand command, ICommandHandler<IssueServiceTokenCommand, AccessToken> handler, CancellationToken ct) =>
                (await handler.HandleAsync(command, ct)).ToHttpResult(t => Results.Ok(new { accessToken = t.Token, expiresAt = t.ExpiresAt })))
            .WithTags("Internal")
            .AllowAnonymous();
    }
}

internal static class SessionClaims
{
    /// <summary>When the password was given. Tokens from before that was recorded: when they were issued.</summary>
    public static DateTimeOffset SignedInAt(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirst("auth_time")?.Value ?? user.FindFirst("iat")?.Value, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : DateTimeOffset.MinValue;
}

internal sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
internal sealed record RemoveRiderRequest(string Password);
internal sealed record SetCaptainRequest(bool IsCaptain, string Password);
internal sealed record DeleteAccountRequest(string Password);
