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
                PositionX = shape.PositionX,
                PositionY = shape.PositionY,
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
