using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.Application;

internal static class Mapping
{
    public static RideSessionDto ToDto(this RideSession s) => new(s.RideId, s.Status.ToString(), s.StartedBy, s.StartedAt, s.EndedAt);

    public static RiderPositionDto ToDto(this RiderPosition p, RideRoster roster) => new(
        p.MemberId, p.DisplayName, p.MemberId == roster.LeaderId, p.Latitude, p.Longitude,
        p.SpeedKmh, p.HeadingDegrees, p.AccuracyMetres, p.RecordedAt, p.SharingStoppedAt is not null);

    public static SosAlertDto ToDto(this SosAlert a) => new(
        a.Id, a.RideId, a.MemberId, a.MemberName, a.Latitude, a.Longitude, a.Message,
        a.Status.ToString(), a.RaisedAt, a.UpdatedAt, a.AcknowledgedByName, a.ResolvedByName, a.PressedAt);
}
