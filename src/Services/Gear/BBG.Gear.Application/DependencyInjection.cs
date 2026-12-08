using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Gear.Application.Abstractions;
using BBG.Gear.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;

namespace BBG.Gear.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddGearApplication(this IServiceCollection services)
    {
        services.AddScoped<ICommandHandler<EraseMemberDataCommand>, EraseMemberDataHandler>();
        services.AddScoped<ICommandHandler<CreateListingCommand, Guid>, CreateListingHandler>();
        services.AddScoped<ICommandHandler<EditListingCommand>, EditListingHandler>();
        services.AddScoped<ICommandHandler<AddPhotoCommand, GearPhotoDto>, AddPhotoHandler>();
        services.AddScoped<ICommandHandler<RemovePhotoCommand>, RemovePhotoHandler>();
        services.AddScoped<ICommandHandler<CloseListingCommand>, CloseListingHandler>();
        services.AddScoped<ICommandHandler<ApproveListingCommand>, ApproveListingHandler>();
        services.AddScoped<ICommandHandler<RejectListingCommand>, RejectListingHandler>();
        services.AddScoped<ICommandHandler<ShowInterestCommand>, ShowInterestHandler>();
        services.AddScoped<ICommandHandler<WithdrawInterestCommand>, WithdrawInterestHandler>();

        services.AddScoped<IQueryHandler<BrowseGearQuery, IReadOnlyList<GearListingSummaryDto>>, ListingQueries>();
        services.AddScoped<IQueryHandler<ListPendingQuery, IReadOnlyList<GearListingSummaryDto>>, ListingQueries>();
        services.AddScoped<IQueryHandler<ListMyListingsQuery, IReadOnlyList<GearListingSummaryDto>>, ListingQueries>();
        services.AddScoped<IQueryHandler<ListMyInterestsQuery, IReadOnlyList<GearListingSummaryDto>>, ListingQueries>();
        services.AddScoped<IQueryHandler<GetListingQuery, GearListingDto>, GetListingHandler>();
        services.AddScoped<IQueryHandler<ListInterestsQuery, IReadOnlyList<GearInterestDto>>, ListInterestsHandler>();
        services.AddScoped<IQueryHandler<GetPhotoImageQuery, ImageDto>, GetPhotoImageHandler>();
        return services;
    }
}
