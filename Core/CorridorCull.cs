using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// N10 · 超大图纸分块裁剪：纯 2D XY 包围盒裁剪（必要不充分条件预筛）。
    ///
    /// 设计要点：只依赖 double 与平面几何，不引用 AutoCAD / WinForms，可 headless 单测。
    /// 被 <see cref="QpCollectionScanner"/>（块/外部参照展开裁剪）与
    /// <see cref="VbaInterpreter.ProcessNested"/>（曲线求交裁剪）消费。
    ///
    /// 裁剪是「必要不充分条件」预筛：包围盒不重叠则几何上必不相交，可安全跳过；
    /// 包围盒重叠仍可能不相交，但那部分交给下游 IntersectWith 处理，结果零改变。
    /// </summary>
    internal static class CorridorCull
    {
        /// <summary>数值容差：临界/相切情况下仍判定为重叠，避免误删恰好贴边可能相交的实体。</summary>
        public const double Tolerance = 1e-6;

        /// <summary>2D XY 包围盒（世界坐标）。</summary>
        internal struct Box2
        {
            public double MinX, MinY, MaxX, MaxY;
            public Box2(double minX, double minY, double maxX, double maxY)
            {
                MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
            }

            /// <summary>包围盒是否与另一包围盒重叠（含 tol 容差）。</summary>
            public bool Overlaps(Box2 o, double tol)
            {
                return (MinX - tol <= o.MaxX) && (o.MinX - tol <= MaxX)
                    && (MinY - tol <= o.MaxY) && (o.MinY - tol <= MaxY);
            }
        }

        /// <summary>
        /// 从剖面折线坐标（x0,y0,x1,y1,...）求 2D XY 包围盒。
        /// 无坐标时返回 <see cref="double.MaxValue"/> 填充的「空盒」（调用方应据此放弃裁剪）。
        /// </summary>
        public static Box2 ProfileBBox(double[] coords)
        {
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            if (coords != null)
            {
                for (int i = 0; i + 1 < coords.Length; i += 2)
                {
                    double x = coords[i], y = coords[i + 1];
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
            }
            return new Box2(minX, minY, maxX, maxY);
        }

        /// <summary>
        /// V3.33.0 · 把包围盒四向外扩 distance，使缓冲带内的块内实体也进入预筛范围。
        /// 空盒（minX&gt;maxX）与非正 / 非有限距离原样返回，避免溢出成反向盒。
        /// </summary>
        public static Box2 Expand(Box2 box, double distance)
        {
            if (box.MinX > box.MaxX || box.MinY > box.MaxY) return box;
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance <= 0) return box;
            return new Box2(box.MinX - distance, box.MinY - distance,
                box.MaxX + distance, box.MaxY + distance);
        }

        /// <summary>把 [minX,minY,maxX,maxY] 数组转成 Box2；长度不足或含非有限值返回 null（放弃裁剪）。</summary>
        public static Box2? ToBox(double[] raw)
        {
            if (raw == null || raw.Length != 4) return null;
            for (int i = 0; i < 4; i++)
                if (double.IsNaN(raw[i]) || double.IsInfinity(raw[i])) return null;
            // minX>maxX 表示 ProfileBBox 未写入（无坐标），也放弃裁剪。
            if (raw[0] > raw[2] || raw[1] > raw[3]) return null;
            return new Box2(raw[0], raw[1], raw[2], raw[3]);
        }

        /// <summary>
        /// 给定一组实体 2D XY 包围盒，返回与走廊包围盒重叠的索引（预筛，绝不误删可能相交者）。
        /// boxes 为 null 时返回空列表；corridor 为 null 时返回全部索引（不裁剪）。
        /// </summary>
        public static List<int> Cull(List<Box2> boxes, Box2? corridor, double tol)
        {
            var outIdx = new List<int>();
            if (boxes == null) return outIdx;
            if (corridor == null) { for (int i = 0; i < boxes.Count; i++) outIdx.Add(i); return outIdx; }
            Box2 c = corridor.Value;
            for (int i = 0; i < boxes.Count; i++)
                if (boxes[i].Overlaps(c, tol)) outIdx.Add(i);
            return outIdx;
        }
    }
}
