using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Registrations.Application.Abstractions;

namespace BBG.Registrations.Application.UseCases;

/// <summary>
/// A rider deleted their account: give up their seats and waitlist places the usual way, so each ride
/// frees the seat and moves its waitlist up. The cancelled rows keep only ids, which point at no one
/// once the account is gone; they keep the rides' seat history consistent.
/// </summary>
public sealed record EraseMemberDataCommand(Guid MemberId) : ICommand;

internal sealed class EraseMemberDataHandler(
    IRegistrationRepository registrations,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<EraseMemberDataCommand>
{
    public async Task<Result> HandleAsync(EraseMemberDataCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        foreach (var registration in await registrations.ListActiveForMemberAsync(command.MemberId, cancellationToken))
        {
            if (registration.Cancel("Rider deleted their account", now).IsSuccess)
            {
                outbox.Enqueue(new RideRegistrationCancelled(registration.Id, registration.RideId, registration.MemberId));
            }
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
