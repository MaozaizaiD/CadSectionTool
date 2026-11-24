// 仅用于单元测试的最小几何替身。行为按 AutoCAD 对应类型的公开语义实现：
// Point3d.DistanceTo 是 3D 距离，Point2d/Extents3d 为其平面/包围盒配套类型。
// 这些类型只提供被测纯逻辑真正用到的成员，不模拟数据库。
using System;
using Autodesk.AutoCAD.Geometry;

namespace Autodesk.AutoCAD.Geometry
{
    public struct Point3d
    {
        public double X;
        public double Y;
        public double Z;

        public Point3d(double x, double y, double z)
        {
            X = x; Y = y; Z = z;
        }

        public static Point3d Origin { get { return new Point3d(0, 0, 0); } }

        public double DistanceTo(Point3d other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            double dz = Z - other.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    public struct Point2d
    {
        public double X;
        public double Y;
        public Point2d(double x, double y) { X = x; Y = y; }
    }

    public struct Extents3d
    {
        public Point3d MinPoint;
        public Point3d MaxPoint;

        public Extents3d(Point3d min, Point3d max)
        {
            MinPoint = min;
            MaxPoint = max;
        }

        public void AddPoint(Point3d p)
        {
            MinPoint = new Point3d(
                Math.Min(MinPoint.X, p.X),
                Math.Min(MinPoint.Y, p.Y),
                Math.Min(MinPoint.Z, p.Z));
            MaxPoint = new Point3d(
                Math.Max(MaxPoint.X, p.X),
                Math.Max(MaxPoint.Y, p.Y),
                Math.Max(MaxPoint.Z, p.Z));
        }
    }
}

namespace Autodesk.AutoCAD.DatabaseServices
{
    public class Polyline : IDisposable
    {
        public int NumberOfVertices { get { return 0; } }
        public double Elevation { get; set; }
        public Point3d GetPoint3dAt(int index) { return Autodesk.AutoCAD.Geometry.Point3d.Origin; }
        public void Dispose() { }
    }
}

namespace CadSectionTool.Utils
{
    // 主工程的 Utils\Logger.cs 依赖 AutoCAD ApplicationServices，测试工程不链接它，
    // 用同名静态类承接日志调用，避免把真实日志文件写进用户目录。
    public static class Logger
    {
        public static void Trace(string message) { }
        public static void Debug(string message) { }
        public static void Info(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) { }
        public static void Error(string message, Exception ex) { }
        public static void Fatal(string message) { }
        public static void Fatal(string message, Exception ex) { }
    }
}
