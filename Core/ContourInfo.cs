using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    public class ContourInfo
    {
        public ObjectId EntityId { get; set; }
        public string LayerName { get; set; }
        public double? Elevation { get; set; }
        public int ElevationSource { get; set; }
        public int ContourIndex { get; set; }
        public Extents3d Bounds { get; set; }
        // 不要在这里缓存 Curve/Entity：它是事务内打开的 DBObject，
        // 事务结束后引用即失效（访问已释放对象会让 AutoCAD 崩溃）。
        // 需要几何时请用 EntityId 在有效事务内重新 GetObject。
        public int ColorIndex { get; set; }
        public PointClassType PointClass { get; set; }

        public bool IsValid
        {
            get { return EntityId.IsValid && !EntityId.IsErased && Elevation.HasValue; }
        }
    }
}