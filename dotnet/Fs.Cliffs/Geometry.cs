// Points, directions and the pinhole camera. Local metres: x east, y north, z height above sea level.
namespace Fs.Cliffs;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => Math.Sqrt(Dot(this));
    public Vec3 Unit() { double l = Length; return l > 0 ? this * (1 / l) : this; }
}

public readonly record struct GeoPoint(double Lat, double Lon);

/// <summary>The application's local frame (src/core/geo.ts): metres east and north of an origin.</summary>
public sealed class LocalFrame(GeoPoint origin)
{
    const double EarthRadius = 6371008.8, Deg = Math.PI / 180;
    readonly double _ky = EarthRadius * Deg, _kx = EarthRadius * Deg * Math.Cos(origin.Lat * Deg);
    public GeoPoint Origin { get; } = origin;
    public (double X, double Y) ToLocal(GeoPoint p) => ((p.Lon - Origin.Lon) * _kx, (p.Lat - Origin.Lat) * _ky);
    public GeoPoint ToGeo(double x, double y) => new(Origin.Lat + y / _ky, Origin.Lon + x / _kx);
}

/// <summary>
/// A pinhole camera with its axis through the middle of the picture. Yaw: compass direction, clockwise from north. Pitch: up is positive.
/// Roll: positive turns the camera clockwise seen from behind it. Pixels: (0, 0) is the top left corner of the picture.
/// </summary>
public sealed record Camera(Vec3 Position, double YawDeg, double PitchDeg, double RollDeg, double FocalPx, int Width, int Height)
{
    const double Deg = Math.PI / 180;
    readonly (Vec3 Right, Vec3 Down, Vec3 Forward) _axes = Axes(YawDeg, PitchDeg, RollDeg);

    public Vec3 Right => _axes.Right;
    public Vec3 Down => _axes.Down;
    public Vec3 Forward => _axes.Forward;

    static (Vec3, Vec3, Vec3) Axes(double yaw, double pitch, double roll)
    {
        double sy = Math.Sin(yaw * Deg), cy = Math.Cos(yaw * Deg), sp = Math.Sin(pitch * Deg), cp = Math.Cos(pitch * Deg);
        double sr = Math.Sin(roll * Deg), cr = Math.Cos(roll * Deg);
        Vec3 f = new(sy * cp, cy * cp, sp), r0 = new(cy, -sy, 0), d0 = f.Cross(r0);
        return (r0 * cr + d0 * sr, d0 * cr - r0 * sr, f);
    }

    /// <summary>Pixel and distance along the camera's axis. Behind the camera the distance is negative and the pixel has no meaning.</summary>
    public (double U, double V, double Depth) Project(Vec3 p)
    {
        Vec3 q = p - Position;
        double z = q.Dot(Forward);
        return (Width / 2.0 + FocalPx * q.Dot(Right) / z, Height / 2.0 + FocalPx * q.Dot(Down) / z, z);
    }

    /// <summary>A point of the ground as this camera sees it: lowered by the curve of the earth. All projections of ground points use it.</summary>
    public Vec3 Sighted(Vec3 p)
    {
        double dx = p.X - Position.X, dy = p.Y - Position.Y;
        return p with { Z = p.Z - SiteTerrain.CurveDrop(Math.Sqrt(dx * dx + dy * dy)) };
    }

    /// <summary>Direction of a pixel, of length 1 along the camera's axis: position + ray * depth is the point.</summary>
    public Vec3 Ray(double u, double v) => Forward + Right * ((u - Width / 2.0) / FocalPx) + Down * ((v - Height / 2.0) / FocalPx);

    public double HorizontalFieldDeg => 2 * Math.Atan(Width / 2.0 / FocalPx) / Deg;

    public Camera Scaled(int width, int height) => this with { Width = width, Height = height, FocalPx = FocalPx * width / Width };

    /// <summary>A camera at a place that looks at a point.</summary>
    public static Camera LookAt(Vec3 from, Vec3 at, double focalPx, int width, int height)
    {
        Vec3 d = at - from;
        return new(from, Angle360(Math.Atan2(d.X, d.Y) / Deg), Math.Atan2(d.Z, Math.Sqrt(d.X * d.X + d.Y * d.Y)) / Deg, 0, focalPx, width, height);
    }

    public static double Angle360(double deg) => ((deg % 360) + 360) % 360;
    public static double AngleDiff(double a, double b) { double d = Angle360(a - b); return d > 180 ? d - 360 : d; }
}
