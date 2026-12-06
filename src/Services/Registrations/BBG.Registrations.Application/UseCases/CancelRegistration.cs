using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;

namespace BBG.Registrations.Application.UseCases;

public sealed record CancelRegistrationCommand(Guid RegistrationId, Guid MemberId) : ICommand;

internal sealed class CancelRegistrationHandler(
    IRegistrationRepository registrations,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CancelRegistrationCommand>
{
    public async Task<Result> HandleAsync(CancelRegistrationCommand command, CancellationToken cancellationToken)
    {
        var registration = await registrations.GetAsync(command.RegistrationId, cancellationToken);
        // Someone else's registration is reported as not found, so ids cannot be probed.
        if (registration is null || registration.MemberId != command.MemberId) return RegistrationErrors.NotFound;
        if (registration.Status == RegistrationStatus.Cancelled) return Result.Success();

        var result = registration.Cancel("Cancelled by rider", clock.GetUtcNow());
        if (result.IsFailure) return result;

        outbox.Enqueue(new RideRegistrationCancelled(registration.Id, registration.RideId, registration.MemberId));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
