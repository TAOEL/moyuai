using System.Collections.Generic;
using System.Linq;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BannerBatchMakeOptions
    {
        public IReadOnlyList<BannerBatchMakeRow> Rows { get; set; } = new List<BannerBatchMakeRow>();
        public bool ConvertToCurves { get; set; } = true;

        /// <summary>
        /// 是否在成品页左上角打印规格备注。量产成品默认关闭，避免备注文字污染交付稿。
        /// </summary>
        public bool ShowNote { get; set; }

        /// <summary>
        /// 备注位置：左上/右上/左下/右下/居中/头部/尾部。
        /// </summary>
        public string NotePosition { get; set; } = "topLeft";

        /// <summary>
        /// 备注字号（pt），范围 3-200。
        /// </summary>
        public double NoteSizePt { get; set; } = 5;

        /// <summary>
        /// 备注模板，支持 [长]/[宽]/[数量]/[内容] 变量。
        /// </summary>
        public string NoteTemplate { get; set; } = "[长]x[宽]mm  [方向]  #[序号]";

        /// <summary>
        /// 拼版：每页条数。为 1 时保持「每份一页」。
        /// </summary>
        public int ItemsPerPage { get; set; } = 1;

        /// <summary>
        /// 裁切线长度（毫米）。设为 0 表示不绘制裁切线。
        /// </summary>
        public double CutMarkMm { get; set; } = 10;

        /// <summary>
        /// 制作完成后是否把新增页直接导出为图片/PDF。
        /// </summary>
        public bool ExportAfterMake { get; set; }

        /// <summary>
        /// 导出目录；为空时使用当前文档所在目录。
        /// </summary>
        public string ExportFolder { get; set; } = string.Empty;

        /// <summary>
        /// 导出格式，首版支持 PNG / JPG / PDF。
        /// </summary>
        public string ExportFormat { get; set; } = "PNG";

        /// <summary>
        /// 导出分辨率，留空使用导出模块默认值。
        /// </summary>
        public int? ExportDpi { get; set; }

        public int TotalQuantity => Rows.Sum(row => row.Quantity);
    }

    public sealed class BannerBatchMakeRow
    {
        public string Content { get; set; } = string.Empty;
        public string Direction { get; set; } = "horizontal";
        public string ClothColor { get; set; } = "#FF0000";
        public string TextColor { get; set; } = "#FFFFFF";
        public double LengthMm { get; set; }
        public double WidthMm { get; set; }
        public double RibbonWidthMm { get; set; }
        public int Quantity { get; set; } = 1;
        public string Signature { get; set; } = string.Empty;
        public string SignaturePosition { get; set; } = "right";
        public string Style { get; set; } = "default";

        /// <summary>
        /// 文字区左右边距（毫米）。
        /// </summary>
        public double MarginHorizontalMm { get; set; } = 100;

        /// <summary>
        /// 文字区上下边距（毫米）。
        /// </summary>
        public double MarginVerticalMm { get; set; } = 40;

        /// <summary>
        /// 主文字字号（pt）。为 0 时按可用区域自动拟合。
        /// </summary>
        public double TextSizePt { get; set; }

        /// <summary>
        /// 落款字号（pt）。为 0 时按页高自动拟合。
        /// </summary>
        public double SignatureSizePt { get; set; }

        /// <summary>
        /// 行距倍数，仅在双行时生效。
        /// </summary>
        public double LineSpacing { get; set; } = 1;

        /// <summary>
        /// 内边框距页面边缘的毫米数。为 0 时不绘制。
        /// </summary>
        public double InnerBorderMm { get; set; }
    }

    public sealed class BannerBatchMakeProgress
    {
        public BannerBatchMakeProgress(int generated, int total, int page)
        {
            Generated = generated;
            Total = total;
            Page = page;
        }

        public int Generated { get; }
        public int Total { get; }
        public int Page { get; }
    }

    public sealed class BannerBatchMakeResult
    {
        public BannerBatchMakeResult(int generated, int rows, int pages)
        {
            Generated = generated;
            Rows = rows;
            Pages = pages;
        }

        public int Generated { get; }
        public int Rows { get; }
        public int Pages { get; }
    }
}
