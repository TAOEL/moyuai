using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Moyu.Cdr.Host.NativePanels
{
    internal static class NativeIconPark
    {
        public static Viewbox Create(string iconName, double size, string brushResourceKey, Thickness? margin = null, double opacity = 1)
        {
            var icon = CreateIcon(iconName, size, margin, opacity);
            icon.IsHitTestVisible = false;
            foreach (Path path in ((Canvas)icon.Child).Children)
            {
                if (IsFillPath(path))
                {
                    path.SetResourceReference(Shape.FillProperty, brushResourceKey);
                }
                else
                {
                    path.SetResourceReference(Shape.StrokeProperty, brushResourceKey);
                }
            }

            return icon;
        }

        public static Viewbox CreateBound(string iconName, double size, Thickness? margin = null, double opacity = 1)
        {
            var icon = CreateIcon(iconName, size, margin, opacity);
            icon.IsHitTestVisible = false;
            foreach (Path path in ((Canvas)icon.Child).Children)
            {
                var binding = new Binding("Foreground")
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
                };
                if (IsFillPath(path))
                {
                    path.SetBinding(Shape.FillProperty, binding);
                }
                else
                {
                    path.SetBinding(Shape.StrokeProperty, binding);
                }
            }

            return icon;
        }

        private static Viewbox CreateIcon(string iconName, double size, Thickness? margin, double opacity)
        {
            var canvas = new Canvas
            {
                Width = 48,
                Height = 48
            };
            AddPaths(canvas, iconName);

            return new Viewbox
            {
                Width = size,
                Height = size,
                Margin = margin ?? new Thickness(0),
                Opacity = opacity,
                Child = canvas
            };
        }

        private static void AddPath(Canvas canvas, string data)
        {
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(data),
                Stroke = Brushes.Black,
                StrokeThickness = 4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent
            });
        }

        private static void AddTablerPath(Canvas canvas, string data)
        {
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(data),
                Stroke = Brushes.Black,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent,
                RenderTransform = new ScaleTransform(2, 2)
            });
        }

        private static void AddFilledPath(Canvas canvas, string data)
        {
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(data),
                Stroke = Brushes.Transparent,
                StrokeThickness = 0,
                Fill = Brushes.Black,
                Tag = "fill"
            });
        }

        private static bool IsFillPath(Path path)
        {
            return string.Equals(path.Tag as string, "fill", StringComparison.Ordinal);
        }

        private static void AddPaths(Canvas canvas, string iconName)
        {
            switch (iconName)
            {
                case "AllApplication":
                    AddPath(canvas, "M18 6H8C6.89543 6 6 6.89543 6 8V18C6 19.1046 6.89543 20 8 20H18C19.1046 20 20 19.1046 20 18V8C20 6.89543 19.1046 6 18 6Z");
                    AddPath(canvas, "M18 28H8C6.89543 28 6 28.8954 6 30V40C6 41.1046 6.89543 42 8 42H18C19.1046 42 20 41.1046 20 40V30C20 28.8954 19.1046 28 18 28Z");
                    AddPath(canvas, "M40 6H30C28.8954 6 28 6.89543 28 8V18C28 19.1046 28.8954 20 30 20H40C41.1046 20 42 19.1046 42 18V8C42 6.89543 41.1046 6 40 6Z");
                    AddPath(canvas, "M40 28H30C28.8954 28 28 28.8954 28 30V40C28 41.1046 28.8954 42 30 42H40C41.1046 42 42 41.1046 42 40V30C42 28.8954 41.1046 28 40 28Z");
                    break;
                case "Attention":
                    AddPath(canvas, "M24 44C29.5228 44 34.5228 41.7614 38.1421 38.1421C41.7614 34.5228 44 29.5228 44 24C44 18.4772 41.7614 13.4772 38.1421 9.85786C34.5228 6.23858 29.5228 4 24 4C18.4772 4 13.4772 6.23858 9.85786 9.85786C6.23858 13.4772 4 18.4772 4 24C4 29.5228 6.23858 34.5228 9.85786 38.1421C13.4772 41.7614 18.4772 44 24 44Z");
                    AddFilledPath(canvas, "M24 37C25.3807 37 26.5 35.8807 26.5 34.5C26.5 33.1193 25.3807 32 24 32C22.6193 32 21.5 33.1193 21.5 34.5C21.5 35.8807 22.6193 37 24 37Z");
                    AddPath(canvas, "M24 12V28");
                    break;
                case "TablerArrowsMove":
                    AddTablerPath(canvas, "M18 9l3 3l-3 3");
                    AddTablerPath(canvas, "M15 12h6");
                    AddTablerPath(canvas, "M6 9l-3 3l3 3");
                    AddTablerPath(canvas, "M3 12h6");
                    AddTablerPath(canvas, "M9 18l3 3l3 -3");
                    AddTablerPath(canvas, "M12 15v6");
                    AddTablerPath(canvas, "M15 6l-3 -3l-3 3");
                    AddTablerPath(canvas, "M12 3v6");
                    break;
                case "TablerBookmarkMinus":
                    AddTablerPath(canvas, "M12 17l-6 4v-14a4 4 0 0 1 4 -4h4a4 4 0 0 1 4 4v8");
                    AddTablerPath(canvas, "M16 19h6");
                    break;
                case "TablerBookmarkPlus":
                    AddTablerPath(canvas, "M12 17l-6 4v-14a4 4 0 0 1 4 -4h4a4 4 0 0 1 4 4v5");
                    AddTablerPath(canvas, "M16 19h6");
                    AddTablerPath(canvas, "M19 16v6");
                    break;
                case "CenterAlignment":
                    AddPath(canvas, "M6 14L42 14");
                    AddPath(canvas, "M12 24L36 24");
                    AddPath(canvas, "M20 34H28");
                    break;
                case "Check":
                    AddPath(canvas, "M43 11L16.875 37L5 25.1818");
                    break;
                case "Clipboard":
                    AddPath(canvas, "M17 7H16H10C8.89543 7 8 7.89543 8 9L8 42C8 43.1046 8.89543 44 10 44H38C39.1046 44 40 43.1046 40 42V9C40 7.89543 39.1046 7 38 7H33.0499H31");
                    AddPath(canvas, "M17 4H31V10H17Z");
                    break;
                case "Cloud":
                    AddPath(canvas, "M16 38H36C41.5228 38 46 33.5228 46 28C46 22.4772 41.5228 18 36 18C35.187 18 34.3966 18.097 33.6397 18.2801C31.5617 13.4041 26.7245 10 21.1 10C13.5889 10 7.5 16.0889 7.5 23.6C7.5 24.2342 7.54341 24.8583 7.62744 25.4695C4.30956 26.6601 2 29.8354 2 33.5C2 38.1944 5.80558 42 10.5 42H16");
                    AddPath(canvas, "M18 30L24 24L30 30");
                    AddPath(canvas, "M24 24V42");
                    break;
                case "Close":
                    AddPath(canvas, "M8 8L40 40");
                    AddPath(canvas, "M8 40L40 8");
                    break;
                case "Copy":
                    AddPath(canvas, "M13 12.4316V7.8125C13 6.2592 14.2592 5 15.8125 5H40.1875C41.7408 5 43 6.2592 43 7.8125V32.1875C43 33.7408 41.7408 35 40.1875 35H35.5163");
                    AddPath(canvas, "M32.1875 13H7.8125C6.2592 13 5 14.2592 5 15.8125V40.1875C5 41.7408 6.2592 43 7.8125 43H32.1875C33.7408 43 35 41.7408 35 40.1875V15.8125C35 14.2592 33.7408 13 32.1875 13Z");
                    break;
                case "Data":
                    AddPath(canvas, "M44.0001 11C44.0001 11 44 36.0623 44 38C44 41.3137 35.0457 44 24 44C12.9543 44 4.00003 41.3137 4.00003 38C4.00003 36.1423 4 11 4 11");
                    AddPath(canvas, "M44 29C44 32.3137 35.0457 35 24 35C12.9543 35 4 32.3137 4 29");
                    AddPath(canvas, "M44 20C44 23.3137 35.0457 26 24 26C12.9543 26 4 23.3137 4 20");
                    break;
                case "Delete":
                    AddPath(canvas, "M9 10V44H39V10H9Z");
                    AddPath(canvas, "M20 20V33");
                    AddPath(canvas, "M28 20V33");
                    AddPath(canvas, "M4 10H44");
                    AddPath(canvas, "M16 10L19.289 4H28.7771L32 10H16Z");
                    break;
                case "Down":
                    AddPath(canvas, "M36 18L24 30L12 18");
                    break;
                case "Export":
                    AddPath(canvas, "M42 27C42 33 38 43 24 43C10 43 6 33 6 27");
                    AddPath(canvas, "M24.0078 5.10059V33.0001");
                    AddPath(canvas, "M12 17L24 5L36 17");
                    break;
                case "Group":
                    AddPath(canvas, "M12 4H4V12H12V4Z");
                    AddPath(canvas, "M44 36H36V44H44V36Z");
                    AddPath(canvas, "M12 36H4V44H12V36Z");
                    AddPath(canvas, "M44 4H36V12H44V4Z");
                    AddPath(canvas, "M8 36V12");
                    AddPath(canvas, "M40 36V12");
                    AddPath(canvas, "M12 8H36");
                    AddPath(canvas, "M12 40H36");
                    AddPath(canvas, "M16 16H25.6V22.4H32V32H22.4V25.6H16V16Z");
                    break;
                case "ImageFiles":
                    AddPath(canvas, "M10 44H38C39.1046 44 40 43.1046 40 42V14H30V4H10C8.89543 4 8 4.89543 8 6V42C8 43.1046 8.89543 44 10 44Z");
                    AddPath(canvas, "M30 4L40 14");
                    AddPath(canvas, "M14 17A4 4 0 1 0 22 17A4 4 0 1 0 14 17Z");
                    AddPath(canvas, "M15 28V37H33V21L23.4894 31.5L15 28Z");
                    break;
                case "Info":
                    AddPath(canvas, "M24 44C29.5228 44 34.5228 41.7614 38.1421 38.1421C41.7614 34.5228 44 29.5228 44 24C44 18.4772 41.7614 13.4772 38.1421 9.85786C34.5228 6.23858 29.5228 4 24 4C18.4772 4 13.4772 6.23858 9.85786 9.85786C6.23858 13.4772 4 18.4772 4 24C4 29.5228 6.23858 34.5228 9.85786 38.1421C13.4772 41.7614 18.4772 44 24 44Z");
                    AddPath(canvas, "M24 11C25.3807 11 26.5 12.1193 26.5 13.5C26.5 14.8807 25.3807 16 24 16C22.6193 16 21.5 14.8807 21.5 13.5C21.5 12.1193 22.6193 11 24 11Z");
                    AddPath(canvas, "M24.5 34V20H23.5H22.5");
                    AddPath(canvas, "M21 34H28");
                    break;
                case "LayoutFour":
                    AddPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z");
                    AddPath(canvas, "M6 28L24 28");
                    AddPath(canvas, "M24 20H42");
                    AddPath(canvas, "M6 25V31");
                    AddPath(canvas, "M42 17V23");
                    AddPath(canvas, "M24 42V6");
                    AddPath(canvas, "M21 6H27");
                    AddPath(canvas, "M21 42H27");
                    break;
                case "Magic":
                    AddPath(canvas, "M20.1005 8.1005L24.3431 12.3431M30 4V10V4ZM39.8995 8.1005L35.6569 12.3431L39.8995 8.1005ZM44 18H38H44ZM39.8995 27.8995L35.6569 23.6569L39.8995 27.8995ZM30 32V26V32ZM20.1005 27.8995L24.3431 23.6569L20.1005 27.8995ZM16 18H22H16Z");
                    AddPath(canvas, "M29.5856 18.4143L5.54395 42.4559");
                    break;
                case "Page":
                    AddPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z");
                    AddPath(canvas, "M6 17H42");
                    AddPath(canvas, "M17 42V17");
                    break;
                case "Pin":
                    AddPath(canvas, "M10.6963 17.5042C13.3347 14.8657 16.4701 14.9387 19.8781 16.8076L32.62 9.74509L31.8989 4.78683L43.2126 16.1005L38.2656 15.3907L31.1918 28.1214C32.9752 31.7589 33.1337 34.6647 30.4953 37.3032C30.4953 37.3032 26.235 33.0429 22.7171 29.525L6.44305 41.5564L18.4382 25.2461C14.9202 21.7281 10.6963 17.5042 10.6963 17.5042Z");
                    break;
                case "Plus":
                    AddPath(canvas, "M24 5V43");
                    AddPath(canvas, "M5 24H43");
                    break;
                case "PreviewOpen":
                    AddPath(canvas, "M4 24C9.5 14.5 16.2 10 24 10C31.8 10 38.5 14.5 44 24C38.5 33.5 31.8 38 24 38C16.2 38 9.5 33.5 4 24Z");
                    AddPath(canvas, "M18 24A6 6 0 1 0 30 24A6 6 0 1 0 18 24Z");
                    break;
                case "PreviewClose":
                    AddPath(canvas, "M4 24C9.5 14.5 16.2 10 24 10C31.8 10 38.5 14.5 44 24C42.1 27.3 39.9 30.1 37.4 32.3");
                    AddPath(canvas, "M18.8 18.8C17.7 19.9 17 21.8 17 24A7 7 0 0 0 24 31C26.2 31 28.1 30.3 29.2 29.2");
                    AddPath(canvas, "M8 8L40 40");
                    break;
                case "Refresh":
                    AddPath(canvas, "M42 8V24");
                    AddPath(canvas, "M6 24L6 40");
                    AddPath(canvas, "M42 24C42 14.0589 33.9411 6 24 6C18.9145 6 14.3216 8.10896 11.0481 11.5M6 24C6 33.9411 14.0589 42 24 42C28.8556 42 33.2622 40.0774 36.5 36.9519");
                    break;
                case "Right":
                    AddPath(canvas, "M18 8L34 24L18 40");
                    break;
                case "Repair":
                    AddPath(canvas, "M17 14L29 14");
                    AddPath(canvas, "M23 28L23 15");
                    AddPath(canvas, "M20.1429 42H8C6.89543 42 6 41.1046 6 40V7C6 5.89543 6.89543 5 8 5H40C41.1046 5 42 5.89543 42 7V16.7167");
                    AddPath(canvas, "M27 38L37.5 23.5L42 27L31 42H27V38Z");
                    break;
                case "Favorite":
                    AddPath(canvas, "M24 5L30.18 17.53L44 19.54L34 29.29L36.36 43.05L24 36.55L11.64 43.05L14 29.29L4 19.54L17.82 17.53L24 5Z");
                    break;
                case "Ruler":
                    AddPath(canvas, "M44 14L34 4L30.25 7.75L26.5 11.5L19 19L11.5 26.5L7.75 30.25L4 34L14 44L44 14Z");
                    AddPath(canvas, "M30.25 7.75L7.75 30.25");
                    AddPath(canvas, "M9 29L13 33");
                    AddPath(canvas, "M14 24L20 30");
                    AddPath(canvas, "M19 19L23 23");
                    AddPath(canvas, "M24 14L30 20");
                    AddPath(canvas, "M29 9L33 13");
                    break;
                case "Setting":
                case "SettingConfig":
                    AddPath(canvas, "M41.5 10H35.5");
                    AddPath(canvas, "M27.5 6V14");
                    AddPath(canvas, "M27.5 10L5.5 10");
                    AddPath(canvas, "M13.5 24H5.5");
                    AddPath(canvas, "M21.5 20V28");
                    AddPath(canvas, "M43.5 24H21.5");
                    AddPath(canvas, "M41.5 38H35.5");
                    AddPath(canvas, "M27.5 34V42");
                    AddPath(canvas, "M27.5 38H5.5");
                    break;
                case "Search":
                    AddPath(canvas, "M21 38C30.3888 38 38 30.3888 38 21C38 11.6112 30.3888 4 21 4C11.6112 4 4 11.6112 4 21C4 30.3888 11.6112 38 21 38Z");
                    AddPath(canvas, "M33 33L44 44");
                    break;
                case "Table":
                    AddPath(canvas, "M10 4H38A2 2 0 0 1 40 6V42A2 2 0 0 1 38 44H10A2 2 0 0 1 8 42V6A2 2 0 0 1 10 4Z");
                    AddPath(canvas, "M14 16H34");
                    AddPath(canvas, "M14 24H34");
                    AddPath(canvas, "M14 32H34");
                    AddPath(canvas, "M18 12V36");
                    break;
                case "TitleLevel":
                    AddPath(canvas, "M6 8.00049V40.0005");
                    AddPath(canvas, "M24 8.00049V40.0005");
                    AddPath(canvas, "M7 24.0005H23");
                    AddPath(canvas, "M32 24V40");
                    AddPath(canvas, "M32 31.0239C32 28.4599 34 26.0005 37 26.0005C40 26.0005 42 28.3585 42 31.0239C42 32.8009 42 36.4642 42 40.0139");
                    break;
                case "Text":
                    AddPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z");
                    AddPath(canvas, "M16 19V16H32V19");
                    AddPath(canvas, "M22 34H26");
                    AddPath(canvas, "M24 18L24 34");
                    break;
                case "TextStyleOne":
                    AddPath(canvas, "M4 42L8.94118 30M32 42L27.0588 30M27.0588 30L25 25L18 8L11 25L8.94118 30M27.0588 30H8.94118");
                    AddPath(canvas, "M28 10L44 10");
                    AddPath(canvas, "M32 20L44 20");
                    AddPath(canvas, "M36 30L44 30");
                    AddPath(canvas, "M40 40H44");
                    break;
                case "Up":
                    AddPath(canvas, "M13 30L25 18L37 30");
                    break;
                default:
                    AddPaths(canvas, "LayoutFour");
                    break;
            }
        }
    }
}
