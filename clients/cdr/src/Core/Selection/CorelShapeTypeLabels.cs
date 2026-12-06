using System;

namespace Moyu.Cdr.Core.Selection
{
    /// <summary>
    /// 把 CorelDRAW 的 cdrShapeType 映射成面板可读的类型名。
    /// 只映射已确认的常用类型；未知类型保留宿主原始枚举名或类型编号，避免猜错。
    /// </summary>
    public static class CorelShapeTypeLabels
    {
        public static string Resolve(int shapeType, string? rawTypeName)
        {
            switch (shapeType)
            {
                case 1: return "矩形";
                case 2: return "椭圆";
                case 3: return "曲线";
                case 4: return "多边形";
                case 5: return "位图";
                case 6: return "文本";
                case 7: return "群组";
                case 9: return "混合组";
                case 10: return "立体化组";
                case 12: return "轮廓图组";
                case 16: return "阴影组";
                case 21: return "自定义形状";
                case 26: return "完美形状";
            }

            var cleaned = Clean(rawTypeName);
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                return cleaned;
            }

            return shapeType > 0 ? "类型 " + shapeType : "未知类型";
        }

        private static string Clean(string? rawTypeName)
        {
            var value = (rawTypeName ?? string.Empty).Trim();
            if (value.Length == 0)
            {
                return string.Empty;
            }

            if (value.StartsWith("cdr", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(3);
            }

            if (value.EndsWith("Shape", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(0, value.Length - "Shape".Length);
            }

            return value;
        }
    }
}
