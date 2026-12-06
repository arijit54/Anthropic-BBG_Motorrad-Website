using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.Contracts.Registrations;
using BBG.Registrations.Application.Abstractions;
using BBG.Registrations.Domain;

namespace BBG.Registrations.Application.UseCases;

public sealed record SubmitRegistrationCommand(Guid RideId, Guid MemberId) : ICommand<RegistrationDto>;

/// <summary>
/// Step 1 of the registration saga. Synchronous REST checks give the rider immediate feedback
/// (no profile, unknown or closed ride). The authoritative seat decision is made asynchronously by the
/// Rides service, so the result is "Pending" (HTTP 202) and later becomes Confirmed, Waitlisted or Rejected.
/// </summary>
internal sealed class SubmitRegistrationHandler(
    IRegistrationRepository registrations,
    IRideCatalog rides,
    IMemberDirectory members,
    IIntegrationEventOutbox outbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SubmitRegistrationCommand, RegistrationDto>
{
    public async Task<Result<RegistrationDto>> HandleAsync(SubmitRegistrationCommand command, CancellationToken cancellationToken)
    {
        if (await registrations.HasActiveRegistrationAsync(command.RideId, command.MemberId, cancellationToken))
        {
            return RegistrationErrors.AlreadyRegistered;
        }

        var hasProfile = await members.HasProfileAsync(command.MemberId, cancellationToken);
        if (hasProfile.IsFailure) return hasProfile.Error;
        if (!hasProfile.Value) return RegistrationErrors.ProfileRequired;

        var ride = await rides.FindRideAsync(command.RideId, cancellationToken);
        if (ride.IsFailure) return ride.Error;
        if (ride.Value is not { } snapshot) return RegistrationErrors.RideNotFound;

        var now = clock.GetUtcNow();
        if (!snapshot.IsScheduled || snapshot.StartsAt <= now) return RegistrationErrors.RideNotOpen;
        // A full ride still takes the request: the Rides service puts the rider on its waitlist.

        var registration = RideRegistration.Submit(snapshot.Id, command.MemberId, snapshot.Title, snapshot.StartsAt, now);
        registrations.Add(registration);
        outbox.Enqueue(new RideRegistrationSubmitted(registration.Id, registration.RideId, registration.MemberId));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return registration.ToDto();
    }
}

internal static class RegistrationMapping
{
    public static RegistrationDto ToDto(this RideRegistration r) =>
        new(r.Id, r.RideId, r.RideTitle, r.RideStartsAt, r.Status.ToString(), r.StatusReason, r.SubmittedAt, r.WaitlistPosition);
}
