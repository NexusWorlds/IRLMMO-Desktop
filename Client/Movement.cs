namespace IRLMMO.Desktop;

internal readonly record struct GeoPoint(double Latitude, double Longitude)
{
    public bool Valid => double.IsFinite(Latitude) && double.IsFinite(Longitude) && Math.Abs(Latitude) <= 85 && Math.Abs(Longitude) <= 180;
    public GeoPoint Offset(double north, double east) => new(
        Math.Clamp(Latitude + north / 111_320, -85, 85),
        ((Longitude + east / (111_320 * Math.Cos(Latitude * Math.PI / 180)) + 540) % 360) - 180);
    public double Distance(GeoPoint other)
    {
        var lat = (other.Latitude - Latitude) * 111_320;
        var lon = Math.IEEERemainder(other.Longitude - Longitude, 360) * 111_320 * Math.Cos((Latitude + other.Latitude) * Math.PI / 360);
        return Math.Sqrt(lat * lat + lon * lon);
    }
}

internal sealed class Movement(GeoPoint origin, double radiusMeters)
{
    // Android WorldHudSetupController: 2.4 m steps, repeated every 180 ms.
    // WorldMapZoomPolicy halves the geographic step per +1 zoom.
    public static double SpeedForZoom(int zoom) => 2.4/.180*Math.Pow(2,18-Math.Clamp(zoom,18,20));
    public GeoPoint Origin { get; } = origin;
    public GeoPoint Position { get; private set; } = origin;
    public double RadiusMeters { get; } = radiusMeters;
    public double Heading { get; private set; }
    public bool Advance(double north, double east, double elapsedSeconds, double speed = 3)
    {
        var length = Math.Sqrt(north * north + east * east);
        if (length <= 0 || elapsedSeconds <= 0) return false;
        north /= Math.Max(1, length); east /= Math.Max(1, length);
        var next = Position.Offset(north * Math.Min(elapsedSeconds, .15) * speed, east * Math.Min(elapsedSeconds, .15) * speed);
        if (next.Distance(Origin) > RadiusMeters) return false;
        Heading = (Math.Atan2(east, north) * 180 / Math.PI + 360) % 360;
        Position = next; return true;
    }
    public void Restore(GeoPoint accepted) { if (accepted.Valid) Position = accepted; }
}
