using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;

namespace BBG.Notifications.Application.UseCases;

/// <param name="Platform">"fcm" (the app) or "webpush" (the website).</param>
public sealed record RegisterPushDeviceCommand(Guid MemberId, string Platform, string Token, string? P256dh, string? Auth) : ICommand;

/// <summary>Registers or refreshes a device. Idempotent; a member keeps at most <see cref="PushDevice.MaxDevicesPerMember"/> (the least recently seen go first).</summary>
internal sealed class RegisterPushDeviceHandler(IPushDeviceRepository devices, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RegisterPushDeviceCommand>
{
    public async Task<Result> HandleAsync(RegisterPushDeviceCommand command, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PushPlatform>(command.Platform, ignoreCase: true, out var platform) || !Enum.IsDefined(platform))
        {
            return PushErrors.UnknownPlatform;
        }

        var now = clock.GetUtcNow();
        var token = command.Token?.Trim() ?? string.Empty;
        var existing = token.Length == 0 ? null : await devices.FindByTokenAsync(token, cancellationToken);
        if (existing is not null && existing.Platform == platform)
        {
            var refreshed = existing.Refresh(command.MemberId, command.P256dh, command.Auth, now);
            if (refreshed.IsFailure) return refreshed;
        }
        else
        {
            var device = PushDevice.Register(command.MemberId, platform, token, command.P256dh, command.Auth, now);
            if (device.IsFailure) return device.Error;
            if (existing is not null) devices.Remove(existing);

            var mine = await devices.ListForMemberAsync(command.MemberId, cancellationToken);
            foreach (var old in mine.OrderByDescending(d => d.LastSeenAt).Skip(PushDevice.MaxDevicesPerMember - 1)) devices.Remove(old);
            devices.Add(device.Value);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Turns push off for a device (sign-out, or the member switched it off). Idempotent.</summary>
public sealed record UnregisterPushDeviceCommand(Guid MemberId, string Token) : ICommand;

internal sealed class UnregisterPushDeviceHandler(IPushDeviceRepository devices, IUnitOfWork unitOfWork) : ICommandHandler<UnregisterPushDeviceCommand>
{
    public async Task<Result> HandleAsync(UnregisterPushDeviceCommand command, CancellationToken cancellationToken)
    {
        var device = string.IsNullOrWhiteSpace(command.Token) ? null : await devices.FindByTokenAsync(command.Token.Trim(), cancellationToken);
        if (device is not null && device.MemberId == command.MemberId)
        {
            devices.Remove(device);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return Result.Success();
    }
}

public sealed record GetPushConfigQuery : IQuery<PushConfigDto>;

internal sealed class GetPushConfigHandler(IPushConfiguration configuration) : IQueryHandler<GetPushConfigQuery, PushConfigDto>
{
    public Task<Result<PushConfigDto>> HandleAsync(GetPushConfigQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result<PushConfigDto>.Success(configuration.Describe()));
}
