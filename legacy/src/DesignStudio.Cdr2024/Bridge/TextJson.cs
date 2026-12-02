using System.Collections.Generic;
using DesignStudio.Cdr2024.Host;

namespace DesignStudio.Cdr2024.Bridge
{
    internal static class TextJson
    {
        internal static Dictionary<string, object> ListResult(TextListResult result)
        {
            return new Dictionary<string, object>
            {
                ["scope"] = result.Scope,
                ["documentUnit"] = result.DocumentUnit,
                ["pageIndex"] = result.PageIndex,
                ["total"] = result.Total,
                ["returned"] = result.Returned,
                ["truncated"] = result.Truncated,
                ["items"] = MapItems(result.Items)
            };
        }

        internal static Dictionary<string, object> FontListResult(FontListResult result)
        {
            var items = new List<object>();
            if (result.Items != null)
            {
                foreach (var item in result.Items)
                {
                    items.Add(new Dictionary<string, object>
                    {
                        ["family"] = item.Family,
                        ["style"] = item.Style,
                        ["fullName"] = item.FullName,
                        ["postScriptName"] = item.PostScriptName,
                        ["isInstalled"] = item.IsInstalled
                    });
                }
            }

            return new Dictionary<string, object>
            {
                ["total"] = result.Total,
                ["returned"] = result.Returned,
                ["truncated"] = result.Truncated,
                ["items"] = items
            };
        }

        internal static Dictionary<string, object> MutationResult(TextMutationResult result)
        {
            var items = new List<object>();
            if (result.Items != null)
            {
                foreach (var item in result.Items)
                {
                    var map = new Dictionary<string, object>
                    {
                        ["staticId"] = item.StaticId,
                        ["status"] = item.Status
                    };
                    AddIfNotNull(map, "reason", item.Reason);
                    AddIfNotNull(map, "fromFont", item.FromFont);
                    AddIfNotNull(map, "toFont", item.ToFont);
                    AddIfNotNull(map, "beforeFontSize", item.BeforeFontSize);
                    AddIfNotNull(map, "afterFontSize", item.AfterFontSize);
                    AddIfNotNull(map, "beforeBounds", MapBounds(item.BeforeBounds));
                    AddIfNotNull(map, "afterBounds", MapBounds(item.AfterBounds));
                    AddIfNotNull(map, "fits", item.Fits);
                    items.Add(map);
                }
            }

            return new Dictionary<string, object>
            {
                ["operationId"] = result.OperationId,
                ["total"] = result.Total,
                ["changed"] = result.Changed,
                ["skipped"] = result.Skipped,
                ["failed"] = result.Failed,
                ["colorShift"] = result.ColorShift,
                ["items"] = items
            };
        }

        private static List<object> MapItems(List<TextItemSnapshot> source)
        {
            var items = new List<object>();
            if (source == null)
            {
                return items;
            }

            foreach (var item in source)
            {
                var map = new Dictionary<string, object>
                {
                    ["staticId"] = item.StaticId,
                    ["pageIndex"] = item.PageIndex,
                    ["name"] = item.Name,
                    ["kind"] = item.Kind,
                    ["fontFamily"] = item.FontFamily,
                    ["fontStyle"] = item.FontStyle,
                    ["fontSize"] = item.FontSize,
                    ["textPreview"] = item.TextPreview,
                    ["charCount"] = item.CharCount,
                    ["fill"] = item.Fill == null
                        ? null
                        : new Dictionary<string, object>
                        {
                            ["kind"] = item.Fill.Kind,
                            ["hex"] = item.Fill.Hex
                        },
                    ["bounds"] = MapBounds(item.Bounds),
                    ["rotation"] = item.Rotation,
                    ["locked"] = item.Locked,
                    ["skipReason"] = item.SkipReason
                };
                items.Add(map);
            }
            return items;
        }

        private static Dictionary<string, object> MapBounds(TextBounds bounds)
        {
            if (bounds == null)
            {
                return null;
            }
            return new Dictionary<string, object>
            {
                ["x"] = bounds.X,
                ["y"] = bounds.Y,
                ["width"] = bounds.Width,
                ["height"] = bounds.Height
            };
        }

        private static void AddIfNotNull(IDictionary<string, object> map, string key, object value)
        {
            if (value != null)
            {
                map[key] = value;
            }
        }
    }
}
