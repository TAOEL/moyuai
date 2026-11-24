using System;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;

namespace DesignStudio.Cdr2024.Host
{
    internal sealed class HostException : Exception
    {
        internal HostException(string code, string message)
            : base(message)
        {
            Code = code;
        }

        internal HostException(string code, string message, Exception innerException)
            : base(message, innerException)
        {
            Code = code;
        }

        internal string Code { get; private set; }
    }

    internal sealed class ShapeSnapshot
    {
        public int StaticId { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public double PositionX { get; set; }
        public double PositionY { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        internal static ShapeSnapshot FromShape(Shape shape)
        {
            return new ShapeSnapshot
            {
                StaticId = shape.StaticID,
                Name = shape.Name,
                Type = shape.Type.ToString(),
                // C4-14 方案 A：快照对外报“中心点、y 向上、文档单位”。
                // CDR 的 PositionX/Y 是左上角（探测证实），中心必须取 CenterX/CenterY，
                // 否则面板显示与跨宿主语义对不上。
                PositionX = shape.CenterX,
                PositionY = shape.CenterY,
                Width = shape.SizeWidth,
                Height = shape.SizeHeight
            };
        }
    }

    internal sealed class HostSnapshot
    {
        public string Host { get; set; }
        public string HostVersion { get; set; }
        public int ProcessId { get; set; }
        public bool HasDocument { get; set; }
        public string DocumentName { get; set; }
        public string FileName { get; set; }
        public int PageCount { get; set; }
        public string ActivePage { get; set; }
        public int ActivePageIndex { get; set; }
        public string ActiveLayer { get; set; }
        public string DocumentUnit { get; set; }
        public int SelectionCount { get; set; }
        public ShapeSnapshot SelectedShape { get; set; }
        public string ReadError { get; set; }
    }
}
