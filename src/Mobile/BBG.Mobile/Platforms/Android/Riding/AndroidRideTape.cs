using BBG.Web.UI.Riding;
using AndroidApp = Android.App.Application;

namespace BBG.Mobile.Platforms.Android.Riding;

/// <summary><see cref="IRideTape"/> over <see cref="RideRecordingService"/>: goes on with the screen off.</summary>
internal sealed class AndroidRideTape : IRideTape
{
    public bool WorksInBackground => true;

    public Task<TapeState?> GetAsync() => Task.Run(() => RideTapeFile.Ride is { } r
        ? new TapeState(r.Ride, r.Member, RideRecordingService.IsRunning, RideRecordingService.Problem) : null);

    public Task<string?> StartAsync(Guid rideId, Guid memberId) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (await AllowedAsync<Permissions.LocationWhenInUse>() is false)
            return "Location is not allowed for BBG Motorrad. Allow it in your phone's settings to record.";
        // Without it the ride is recorded all the same, only without its notification.
        await AllowedAsync<Permissions.PostNotifications>();
        try
        {
            RideTapeFile.Begin(rideId, memberId);
            if (!RideRecordingService.IsRunning) RideRecordingService.Start(AndroidApp.Context);
            return (string?)null;
        }
        catch (Exception)
        {
            return "This phone didn't let the recording start. Open the app and try again.";
        }
    });

    public Task<IReadOnlyList<RideFix>> ReadAsync(int skip) => Task.Run(() => RideTapeFile.Read(skip, IRideTape.Batch));

    public Task StopAsync() { RideRecordingService.Stop(AndroidApp.Context); return Task.CompletedTask; }

    public Task ClearAsync() => Task.Run(() =>
    {
        if (RideRecordingService.IsRunning) RideRecordingService.Stop(AndroidApp.Context);
        RideTapeFile.Clear();
    });

    private static async Task<bool> AllowedAsync<T>() where T : Permissions.BasePermission, new() =>
        await Permissions.CheckStatusAsync<T>() == PermissionStatus.Granted || await Permissions.RequestAsync<T>() == PermissionStatus.Granted;
}
