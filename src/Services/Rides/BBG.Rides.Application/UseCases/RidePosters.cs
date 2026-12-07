using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Common.Results;
using BBG.Rides.Application.Abstractions;
using BBG.Rides.Domain;

namespace BBG.Rides.Application.UseCases;

/// <summary>
/// Both sizes of a ride's poster, as the captain's browser prepared them. A poster is how the ride looks, not what it
/// is, so changing it tells riders nothing.
/// </summary>
public sealed record SetRidePosterCommand(Guid RideId, int Width, int Height, ImageFile Thumb, ImageFile Large) : ICommand<PosterDto>;

internal sealed class SetRidePosterHandler(IRideRepository rides, IRidePosterStore posters, IUnitOfWork unitOfWork)
    : ICommandHandler<SetRidePosterCommand, PosterDto>
{
    public async Task<Result<PosterDto>> HandleAsync(SetRidePosterCommand command, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(command.RideId, cancellationToken);
        if (ride is null) return RideErrors.NotFound;

        var files = RidePoster.Create(ride.Id, command.Thumb, command.Large);
        if (files.IsFailure) return files.Error;

        var posterId = files.Value[0].PosterId;
        var previous = ride.SetPoster(posterId, command.Width, command.Height);
        if (previous.IsFailure) return previous.Error;

        posters.Add(files.Value);
        if (previous.Value is { } old) await posters.RemoveAsync(old, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new PosterDto(posterId, ride.PosterWidth, ride.PosterHeight);
    }
}

public sealed record RemoveRidePosterCommand(Guid RideId) : ICommand;

internal sealed class RemoveRidePosterHandler(IRideRepository rides, IRidePosterStore posters, IUnitOfWork unitOfWork)
    : ICommandHandler<RemoveRidePosterCommand>
{
    public async Task<Result> HandleAsync(RemoveRidePosterCommand command, CancellationToken cancellationToken)
    {
        var ride = await rides.GetAsync(command.RideId, cancellationToken);
        if (ride is null) return RideErrors.NotFound;

        if (ride.RemovePoster() is not { } old) return Result.Success();
        await posters.RemoveAsync(old, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record GetRidePosterQuery(Guid PosterId, PosterVariant Variant) : IQuery<PosterFileDto>;

internal sealed class GetRidePosterHandler(IRidePosterStore posters) : IQueryHandler<GetRidePosterQuery, PosterFileDto>
{
    public async Task<Result<PosterFileDto>> HandleAsync(GetRidePosterQuery query, CancellationToken cancellationToken) =>
        await posters.GetAsync(query.PosterId, query.Variant, cancellationToken) is { } file ? file : RideErrors.PosterNotFound;
}
